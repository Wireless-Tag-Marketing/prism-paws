#include "discovery.h"
#include "pet_wifi.h"
#include "esp_log.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "lwip/sockets.h"
#include "psa/crypto.h"
#include <string.h>

static const char *TAG = "pet_discovery";
static const uint8_t *secret, *identity;
#define MAC_ALG PSA_ALG_HMAC(PSA_ALG_SHA_256)

// Only paired clients can request a response. Bind the reply to a random
// challenge, hardware identity and address; never include the token itself.
static void respond(int fd, psa_key_id_t key)
{
    struct sockaddr_in from = {0};
    socklen_t from_len = sizeof(from);
    uint8_t query[53], answer[62] = "KCR3";
    int n = recvfrom(fd, query, sizeof(query), 0, (struct sockaddr *)&from, &from_len);
    if (n != 52 || memcmp(query,"KCQ3",4) ||
        psa_mac_verify(key, MAC_ALG, query,20, query+20,32) != PSA_SUCCESS) return;
    uint32_t ip = pet_wifi_ip();
    if (!ip) return;
    memcpy(answer+4, query+4, 16);
    memcpy(answer+20, identity, 6);
    memcpy(answer+26, &ip, 4);
    size_t written;
    if (psa_mac_compute(key, MAC_ALG, answer,30, answer+30,32,&written) == PSA_SUCCESS && written == 32)
        sendto(fd, answer, sizeof(answer), 0, (struct sockaddr *)&from, from_len);
}

static void discover(void *arg)
{
    psa_key_attributes_t attrs = PSA_KEY_ATTRIBUTES_INIT;
    psa_set_key_type(&attrs, PSA_KEY_TYPE_HMAC);
    psa_set_key_algorithm(&attrs, MAC_ALG);
    psa_set_key_usage_flags(&attrs, PSA_KEY_USAGE_SIGN_MESSAGE | PSA_KEY_USAGE_VERIFY_MESSAGE);
    psa_key_id_t key;
    if (psa_crypto_init() != PSA_SUCCESS || psa_import_key(&attrs, secret, 32, &key) != PSA_SUCCESS) {
        ESP_LOGW(TAG,"Discovery unavailable");
        vTaskDelete(NULL);
        return;
    }
    psa_reset_key_attributes(&attrs);
    const struct sockaddr_in local = { .sin_family=AF_INET, .sin_port=htons(37422), .sin_addr.s_addr=INADDR_ANY };
    for (;;) {
        vTaskDelay(pdMS_TO_TICKS(700));
        if (!pet_wifi_connected()) continue;
        int fd = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
        if (fd < 0) continue;
        struct timeval tv = {.tv_sec=1};
        if (setsockopt(fd,SOL_SOCKET,SO_RCVTIMEO,&tv,sizeof(tv)) == 0 &&
            bind(fd,(struct sockaddr *)&local,sizeof(local)) == 0) {
            while (pet_wifi_connected()) {
                respond(fd, key);
                vTaskDelay(pdMS_TO_TICKS(20));
            }
        }
        close(fd);
    }
}

void discovery_start(const uint8_t token[32], const uint8_t device_id[6])
{
    secret = token;
    identity = device_id;
    if (xTaskCreate(discover, "kcat_find", 6144, NULL, 3, NULL) != pdPASS)
        ESP_LOGW(TAG,"No memory for discovery");
}
