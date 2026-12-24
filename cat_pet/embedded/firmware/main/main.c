#include "driver/gpio.h"
#include "esp_log.h"
#include "esp_timer.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "pet_display.h"
#include "pet_render.h"
#include "pet_wifi.h"
#include "link.h"
#include "offline.h"
#include "prism_render.h"
#include <stdio.h>
#include <string.h>

#define BUTTON GPIO_NUM_35
#define INK 0x536F

static const char *address(char buf[16])
{
    const uint32_t ip = pet_wifi_ip();
    if (!ip) return pet_wifi_hint();
    snprintf(buf,16,"%u.%u.%u.%u",(unsigned)(ip&255),(unsigned)((ip>>8)&255),
             (unsigned)((ip>>16)&255),(unsigned)(ip>>24));
    return buf;
}

static void status(uint16_t *fb, const char *mode)
{
    char line[41], buf[16];
    const char *hint = address(buf);
    snprintf(line,sizeof(line),"%s%s%s",mode,hint ? "  |  " : "",hint ? hint : "");
    pet_render_text(fb,14,9,line,INK);
}

static bool demo;

// Sample GPIO35 during streaming too. A 3 s prism hold is consumed once,
// before release, and must never accidentally toggle the demo.
static bool button(uint32_t now, bool offline, bool prism)
{
    static bool held, local_press, consumed, show_ip;
    static uint32_t start, shown;
    static uint8_t cat;
    bool pressed=!gpio_get_level(BUTTON);
    if (pressed && !held) {
        start=now;
        local_press=offline;
        consumed=false;
    }
    if (!offline) local_press=false;
    if (held && !consumed && prism && now-start>=3000) {
        consumed=show_ip=true;
        shown=now;
        ESP_LOGI("pet","Showing prism IP for 8 seconds");
    }
    if (held && !pressed && !consumed && local_press && now-start>=40) {
        if (now-start>=850) {
            demo=!demo;
            ESP_LOGI("pet","Offline demo %s",demo ? "on" : "off");
        } else {
            cat=(cat+1)%PET_CAT_COUNT;
            pet_render_set_cat(cat,now);
            ESP_LOGI("pet","Offline cat %u",(unsigned)cat);
        }
    }
    held=pressed;
    if (!prism || now-shown>=8000) show_ip=false;
    return show_ip;
}

static void offline(uint16_t *fb, uint32_t now, bool paused, display_mode_t view)
{
    if (view.prism) {
        prism_render_offline(fb,view,now);
    } else {
        pet_render_frame(fb,now);
        status(fb,paused ? "PAUSED" : demo ? "DEMO" : "PRISMPAWS");
    }
}

static bool same_view(display_mode_t a, display_mode_t b)
{
    return a.prism==b.prism && a.test==b.test && a.size==b.size &&
           a.dx==b.dx && a.dy==b.dy && a.rotation==b.rotation &&
           a.mirror_x==b.mirror_x && a.mirror_y==b.mirror_y;
}

void app_main(void)
{
    const gpio_config_t btn={.pin_bit_mask=1ULL<<BUTTON,.mode=GPIO_MODE_INPUT,
                             .pull_up_en=GPIO_PULLUP_ENABLE};
    ESP_ERROR_CHECK(gpio_config(&btn));
    display_mode_init();
    ESP_ERROR_CHECK(pet_display_init());
    uint16_t *fb=pet_display_back_buffer();
    pet_render_init(PET_DISPLAY_WIDTH,PET_DISPLAY_HEIGHT,0);
    display_mode_t displayed=display_mode_get();
    offline(fb,esp_timer_get_time()/1000,false,displayed);
    ESP_ERROR_CHECK(pet_display_present(fb));
    ESP_ERROR_CHECK_WITHOUT_ABORT(pet_wifi_start());
    ESP_ERROR_CHECK_WITHOUT_ABORT(pet_link_init());
    pet_source_t previous=PET_OFFLINE;
    pet_demo_t inputs={0};
    unsigned startup_frames=0;
    unsigned wifi_frames=0;
    unsigned bytes=0, decode_us=0, scale_us=0, display_us=0;
    unsigned medium=0, small=0;
    int64_t wifi_start=0;
    for (;;) {
        const int64_t frame_start=esp_timer_get_time();
        fb=pet_display_back_buffer();
        pet_frame_stats_t frame;
        display_mode_t view=display_mode_get();
        pet_source_t mode=pet_link_poll(fb,&frame,view.test);
        bool fresh=frame.bytes!=0;
        // Count only successfully decoded Wi-Fi frames accepted by the display.
        // Report partial intervals too, so pausing or losing a link ends the sample.
        const int64_t now=esp_timer_get_time();
        if (previous==PET_WIFI && (mode!=PET_WIFI || now-wifi_start>=10000000)) {
            ESP_LOGI("pet","Wi-Fi display: %u frames in %u ms",wifi_frames,
                     (unsigned)((now-wifi_start)/1000));
            if (wifi_frames) {
                unsigned scaled=medium+small;
                ESP_LOGI("pet","Mean %u B, JPEG %u us, PPA %u us/scaled, present %u us, widths 480/384/240: %u/%u/%u",
                         bytes/wifi_frames,decode_us/wifi_frames,scaled ? scale_us/scaled : 0,
                         display_us/wifi_frames,wifi_frames-scaled,medium,small);
            }
            bytes=decode_us=scale_us=display_us=medium=small=0;
            wifi_frames=0;
            wifi_start=now;
        }
        if (mode!=previous) {
            if (mode==PET_WIFI) wifi_start=now;
            ESP_LOGI("pet","Source %d",mode);
            previous=mode;
        }
        bool local=mode==PET_OFFLINE || mode==PET_PAUSED;
        bool prism=local ? view.prism : frame.prism;
        bool interactive=mode==PET_OFFLINE && !view.test;
        bool ip=button(now/1000,interactive,prism && !view.test);
        pet_demo_update(&inputs,demo && interactive,now/1000);
        bool changed=!same_view(displayed,view);
        bool present=true;
        if (view.test) {
            // The test plate owns the display even if the host pauses.
            if (changed) prism_render_test(fb,view);
            else present=false;
        } else if (local) {
            offline(fb,now/1000,mode==PET_PAUSED,view);
        } else if (fresh) {
            if (prism) prism_mask_edges(fb,view);
            else status(fb,mode==PET_WIFI ? "WI-FI" : "USB");
        } else if (changed) {
            // The idle DMA buffer can contain a frame from another mode.
            // Never resubmit it while waiting for the next static JPEG.
            memset(fb,0,PET_DISPLAY_WIDTH*PET_DISPLAY_HEIGHT*sizeof(*fb));
        } else {
            present=false;
        }
        if (present) {
            if (ip) {
                char buf[16];
                const char *addr=address(buf);
                prism_render_ip(fb,view,addr ? addr : "NO IP");
            }
            esp_err_t result=pet_display_present(fb);
            ESP_ERROR_CHECK_WITHOUT_ABORT(result);
            if (result==ESP_OK) displayed=view;
            if (result==ESP_OK && mode==PET_WIFI && fresh && !view.test) {
                ++wifi_frames;
                bytes+=frame.bytes;
                decode_us+=frame.decode_us;
                scale_us+=frame.scale_us;
                display_us+=esp_timer_get_time()-now;
                medium+=frame.width==384;
                small+=frame.width==240;
            }
            if (result==ESP_OK && startup_frames<30 && ++startup_frames==30)
                ESP_LOGI("pet","Display running, 30 frames submitted");
        }
        pet_link_wait(local ? pet_offline_wait_ms(esp_timer_get_time()-frame_start,configTICK_RATE_HZ) : 50);
    }
}
