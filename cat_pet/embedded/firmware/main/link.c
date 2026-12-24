#include "link.h"
#include "packet.h"
#include "pet_display.h"
#include "pet_wifi.h"
#include "display_mode.h"
#include "discovery.h"
#include "esp_mac.h"
#include <string.h>
#include "driver/jpeg_decode.h"
#include "driver/ppa.h"
#include "esp_check.h"
#include "esp_heap_caps.h"
#include "esp_system.h"
#include "esp_timer.h"
#include "esp_tls.h"
#include "freertos/FreeRTOS.h"
#include "freertos/semphr.h"
#include "freertos/task.h"
#include "lwip/sockets.h"
#include "tinyusb.h"
#include "tinyusb_default_config.h"
#include "tinyusb_cdc_acm.h"
#include "tusb.h"

extern const uint8_t pem[] asm("_binary_server_pem_start");
extern const uint8_t key[] asm("_binary_server_key_start");
extern const uint8_t token[] asm("_binary_token_bin_start");
static const char *TAG = "pet_link";
enum { BLOCK = 4096, CDC = 0 };
typedef struct {
    kc_parser_t parser;
    uint8_t *io;
    bool usb, ready, probe, view_probe, v3;
    esp_tls_t *tls;
    int64_t last;
} peer_t;

static peer_t usb = {.usb=true}, wifi;
static jpeg_decoder_handle_t engine;
static ppa_client_handle_t scaler;
static uint8_t *small_rgb;
static SemaphoreHandle_t lock, changed;
static uint8_t *pending, *decoding;
static pet_stream_t stream;
static uint8_t device_id[6];

// Readers never touch the display. Swap ownership instead of keeping a
// backlog of video frames when the panel is slower than the producer.
static void publish(peer_t *src, size_t n, bool is_prism)
{
    xSemaphoreTake(lock,portMAX_DELAY);
    if (pet_stream_offer(&stream,src->usb ? PET_USB : PET_WIFI,n,is_prism,esp_timer_get_time())) {
        if (n) {
            uint8_t *old = pending;
            pending = src->parser.body;
            src->parser.body = old;
        }
        xSemaphoreGive(changed);
    }
    xSemaphoreGive(lock);
}

static void release_peer(peer_t *p)
{
    if (!p->ready) return;
    p->ready=false;
    display_mode_release(p);
    xSemaphoreTake(lock,portMAX_DELAY);
    pet_stream_release(&stream,p->usb ? PET_USB : PET_WIFI);
    xSemaphoreGive(lock);
    // The preview and the picture may have different owners.
    xSemaphoreGive(changed);
}

void pet_link_wait(uint32_t timeout_ms)
{
    if (changed) xSemaphoreTake(changed,pdMS_TO_TICKS(timeout_ms));
    else vTaskDelay(pdMS_TO_TICKS(timeout_ms));
}

static bool decode_frame(uint16_t *pixels, size_t n, pet_frame_stats_t *frame)
{
    const int64_t start=esp_timer_get_time();
    jpeg_decode_picture_info_t info = {0};
    if (jpeg_decoder_get_info(decoding,n,&info)!=ESP_OK ||
        !kc_supported_size(info.width,info.height)) return false;
    const jpeg_decode_cfg_t cfg = {
        .output_format = JPEG_DECODE_OUT_FORMAT_RGB565,
        .rgb_order = JPEG_DEC_RGB_ELEMENT_ORDER_BGR, // native little-endian
        .conv_std = JPEG_YUV_RGB_CONV_STD_BT601,
    };
    const bool native=info.width==PET_DISPLAY_WIDTH && info.height==PET_DISPLAY_HEIGHT;
    if (!native && !scaler) return false;
    uint32_t written=0;
    const uint32_t size=info.width*info.height*sizeof(uint16_t);
    uint8_t *dst=native ? (uint8_t*)pixels : small_rgb;
    if (jpeg_decoder_process(engine,&cfg,decoding,n,dst,size,&written)!=ESP_OK ||
        written!=size) return false;
    const int64_t decoded=esp_timer_get_time();
    if (!native) {
        // SRM reads the JPEG output and writes the idle DPI framebuffer.
        // The drivers handle DMA cache sync. Draw the status overlay afterwards.
        const float k=info.width==384 ? 1.25f : 2.0f;
        const ppa_srm_oper_config_t op={
            .in={.buffer=dst,.pic_w=info.width,.pic_h=info.height,
                 .block_w=info.width,.block_h=info.height,.srm_cm=PPA_SRM_COLOR_MODE_RGB565},
            .out={.buffer=pixels,.buffer_size=PET_DISPLAY_WIDTH*PET_DISPLAY_HEIGHT*sizeof(uint16_t),
                  .pic_w=PET_DISPLAY_WIDTH,.pic_h=PET_DISPLAY_HEIGHT,.srm_cm=PPA_SRM_COLOR_MODE_RGB565},
            .rotation_angle=PPA_SRM_ROTATION_ANGLE_0,.scale_x=k,.scale_y=k,
            .mode=PPA_TRANS_MODE_BLOCKING,
        };
        if (ppa_do_scale_rotate_mirror(scaler,&op)!=ESP_OK) return false;
    }
    frame->decode_us=decoded-start;
    frame->scale_us=native ? 0 : esp_timer_get_time()-decoded;
    frame->width=info.width;
    frame->bytes=n;
    return true;
}

pet_source_t pet_link_poll(uint16_t *pixels, pet_frame_stats_t *frame, bool test_pattern)
{
    static int64_t last_warn;
    *frame=(pet_frame_stats_t){0};
    if (!lock) return PET_OFFLINE;
    xSemaphoreTake(lock,portMAX_DELAY);
    int64_t now=esp_timer_get_time();
    pet_decode_job_t job=pet_stream_take(&stream,test_pattern,now);
    if (job.bytes) {
        uint8_t *tmp = decoding;
        decoding = pending;
        pending = tmp;
        xSemaphoreGive(lock);
        bool decoded=decode_frame(pixels,job.bytes,frame);
        if (!decoded && esp_timer_get_time()-last_warn>2000000) {
            last_warn=esp_timer_get_time();
            ESP_LOGW(TAG,"JPEG decode or PPA scaling failed");
        }
        xSemaphoreTake(lock,portMAX_DELAY);
        now=esp_timer_get_time();
        if (!decoded || !pet_stream_commit(&stream,job,now)) *frame=(pet_frame_stats_t){0};
    }
    pet_source_t mode=pet_stream_mode(&stream,now);
    frame->prism=stream.prism;
    xSemaphoreGive(lock);
    return mode;
}

static bool reply_bytes(peer_t *p, const void *msg, size_t n)
{
    if (!p->usb) return esp_tls_conn_write(p->tls,msg,n) == (ssize_t)n;
    if (tinyusb_cdcacm_write_queue(CDC,(const uint8_t*)msg,n) != n) return false;
    return tinyusb_cdcacm_write_flush(CDC,pdMS_TO_TICKS(200))==ESP_OK;
}

static bool reply(peer_t *p, const char *msg)
{
    return reply_bytes(p, msg, strlen(msg));
}

static bool view_command(peer_t *p, const uint8_t *data, size_t n)
{
    uint8_t response[28] = {'K','V','3'};
    response[3] = display_mode_command(p, data, n, response+4);
    uint32_t ip = pet_wifi_ip();
    memcpy(response+12, &ip, 4);
    memcpy(response+16, device_id, 6);
    response[22] = scaler != NULL;
    uint32_t crc = kc_crc32(response, 24);
    for (unsigned i=0; i<4; ++i) response[24+i] = (uint8_t)(crc >> (8*i));
    if (data[0] != VIEW_READ) xSemaphoreGive(changed);
    return reply_bytes(p, response, sizeof(response));
}

static bool accept_packet(void *ctx, uint8_t kind, const uint8_t *data, size_t n)
{
    peer_t *p = ctx;
    if (kind==KC_VIEW_PROBE) {
        p->view_probe=true;
        return true;
    }
    // Older receivers discard this empty extension header, then parse the
    // ordinary authenticated HELLO. Never send a response before authentication.
    if (kind==KC_PROBE && !p->usb && !p->ready) {
        p->probe=true;
        return true;
    }
    if (kind==KC_HELLO) {
        release_peer(p);
        if (p->usb) {
            if (n!=0) return false;
        } else {
            if (n!=32) return false;
            uint8_t diff=0;
            for (int i=0;i<32;++i) diff |= data[i]^token[i];
            if (diff) return false;
        }
        p->v3 = p->view_probe;
        p->view_probe = false;
        p->ready=reply(p,p->v3 ? "KCAT/3\n" : p->probe && scaler ? "KCAT/2\n" : "KCAT/1\n");
        return p->ready;
    }
    if (!p->ready) return false;
    if (kind==KC_VIEW) return p->v3 && view_command(p,data,n);
    if (kind==KC_PROFILE) {
        if (!p->usb) return false;
        char ssid[33], pass[64];
        bool ok=kc_profile(data,n,ssid,pass) && pet_wifi_save(ssid,pass)==ESP_OK;
        memset(p->parser.body,0,n);
        reply(p,ok ? "SAVED\n" : "ERROR\n");
        if (ok) { vTaskDelay(pdMS_TO_TICKS(500)); esp_restart(); }
        return true;
    }
    if (kind==KC_PAUSE || ((kind==KC_JPEG || (p->v3 && kind==KC_PRISM_JPEG)) && kc_baseline(data,n)))
        publish(p,n,kind==KC_PRISM_JPEG);
    return true;
}

static void usb_reader(void *arg)
{
    peer_t *p=arg;
    for (;;) {
        int64_t now=esp_timer_get_time();
        if (!tud_cdc_n_connected(CDC)) {
            release_peer(p);
            p->v3=p->view_probe=false;
            p->parser.pos=0;
            vTaskDelay(pdMS_TO_TICKS(25));
            continue;
        }
        if (now-p->last > PET_STREAM_TIMEOUT_US) p->parser.pos=0;
        size_t n=0;
        if (tinyusb_cdcacm_read(CDC,p->io,BLOCK,&n)==ESP_OK && n) {
            p->last=now;
            if (!kc_feed(&p->parser,p->io,n,accept_packet,p)) release_peer(p);
        } else vTaskDelay(pdMS_TO_TICKS(2));
    }
}

static void serve(peer_t *p, int fd)
{
    struct timeval t = {.tv_sec=4};
    setsockopt(fd,SOL_SOCKET,SO_RCVTIMEO,&t,sizeof(t));
    setsockopt(fd,SOL_SOCKET,SO_SNDTIMEO,&t,sizeof(t));
    p->tls=esp_tls_init();
    if (!p->tls) return;
    esp_tls_cfg_server_t cfg = {
        .servercert_buf=pem, .servercert_bytes=strlen((const char*)pem)+1,
        .serverkey_buf=key, .serverkey_bytes=strlen((const char*)key)+1,
        .tls_handshake_timeout_ms=4000,
    };
    p->parser.pos=0;
    p->ready=false;
    p->probe=p->view_probe=p->v3=false;
    if (esp_tls_server_session_create(&cfg,fd,p->tls)==0) {
        const int64_t start=esp_timer_get_time();
        while (pet_wifi_connected()) {
            int n=esp_tls_conn_read(p->tls,p->io,BLOCK);
            if (n<=0 || (!p->ready && esp_timer_get_time()-start>4000000)) break;
            if (!kc_feed(&p->parser,p->io,n,accept_packet,p)) break;
        }
    }
    release_peer(p);
    esp_tls_server_session_delete(p->tls);
    p->tls=NULL;
}

static void wifi_reader(void *arg)
{
    for (;;) {
        vTaskDelay(pdMS_TO_TICKS(500));
        if (!pet_wifi_connected()) continue;
        int srv=socket(AF_INET,SOCK_STREAM,IPPROTO_TCP);
        if (srv<0) continue;
        struct sockaddr_in addr = {.sin_family=AF_INET,.sin_port=htons(KC_PORT),
                                   .sin_addr.s_addr=htonl(INADDR_ANY)};
        int reuse=1;
        setsockopt(srv,SOL_SOCKET,SO_REUSEADDR,&reuse,sizeof(reuse));
        if (bind(srv,(struct sockaddr*)&addr,sizeof(addr))==0 && listen(srv,1)==0) {
            while (pet_wifi_connected()) {
                int fd=accept(srv,NULL,NULL);
                if (fd<0) break;
                serve(arg,fd);
                close(fd);
                vTaskDelay(pdMS_TO_TICKS(120));
            }
        }
        close(srv);
    }
}

static uint8_t *buffer(size_t n)
{
    return heap_caps_aligned_alloc(128,n,MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
}

esp_err_t pet_link_init(void)
{
    ESP_RETURN_ON_ERROR(esp_efuse_mac_get_default(device_id),TAG,"board identity");
    jpeg_decode_engine_cfg_t cfg={.timeout_ms=100};
    ESP_RETURN_ON_ERROR(jpeg_new_decoder_engine(&cfg,&engine),TAG,"JPEG");
    pending=buffer(KC_CAPACITY);
    decoding=buffer(KC_CAPACITY);
    wifi.parser.body=buffer(KC_CAPACITY);
    usb.parser.body=buffer(KC_CAPACITY);
    usb.io=buffer(BLOCK);
    wifi.io=buffer(BLOCK);
    if (!pending || !decoding || !wifi.parser.body || !usb.parser.body || !usb.io || !wifi.io)
        return ESP_ERR_NO_MEM;
    lock=xSemaphoreCreateMutex();
    changed=xSemaphoreCreateBinary();
    if (!lock || !changed) return ESP_ERR_NO_MEM;
    const ppa_client_config_t srm={.oper_type=PPA_OPERATION_SRM,.max_pending_trans_num=1};
    small_rgb=buffer(384*512*sizeof(uint16_t));
    if (!small_rgb || ppa_register_client(&srm,&scaler)!=ESP_OK) {
        heap_caps_free(small_rgb);
        small_rgb=NULL;
        scaler=NULL;
        ESP_LOGW(TAG,"PPA unavailable, using native JPEG only");
    } else ESP_LOGI(TAG,"PPA ready: 384x512, 240x320; native JPEG direct");
    discovery_start(token, device_id);
    if (xTaskCreate(wifi_reader,"kcat_tls",14336,&wifi,4,NULL)!=pdPASS)
        ESP_LOGE(TAG,"Wi-Fi reader unavailable");
    const tinyusb_config_t conf=TINYUSB_DEFAULT_CONFIG();
    ESP_RETURN_ON_ERROR(tinyusb_driver_install(&conf),TAG,"TinyUSB");
    const tinyusb_config_cdcacm_t cdc={.cdc_port=TINYUSB_CDC_ACM_0};
    ESP_RETURN_ON_ERROR(tinyusb_cdcacm_init(&cdc),TAG,"CDC");
    return xTaskCreate(usb_reader,"kcat_usb",7168,&usb,5,NULL)==pdPASS ? ESP_OK : ESP_ERR_NO_MEM;
}
