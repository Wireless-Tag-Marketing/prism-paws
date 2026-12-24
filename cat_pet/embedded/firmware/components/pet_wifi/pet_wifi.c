#include "pet_wifi.h"

#include <stdatomic.h>
#include <string.h>
#include "sdkconfig.h"
#include "esp_check.h"
#include "esp_event.h"
#include "esp_log.h"
#include "esp_netif.h"
#include "esp_wifi.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "nvs.h"
#include "nvs_flash.h"

static const char *TAG = "pet_wifi";
static _Atomic uint32_t ipv4;
static _Atomic(const char *) hint;

typedef struct {
    char ssid[33];
    char password[64];
} station_profile_t;

// Keep SSID and password together so interrupted provisioning cannot pair a
// new SSID with an old password. The version is part of the NVS key.
static const char NVS_NAMESPACE[] = "pet_wifi";
static const char PROFILE_KEY[] = "profile_v1";
static station_profile_t startup;

static bool valid_profile(const char *ssid, const char *password)
{
    if (!ssid || !password) {
        return false;
    }
    const size_t ssid_len = strnlen(ssid, sizeof(startup.ssid));
    const size_t pass_len = strnlen(password, sizeof(startup.password));
    return ssid_len > 0 && ssid_len <= 32 &&
           (pass_len == 0 || (pass_len >= 8 && pass_len <= 63));
}

esp_err_t pet_wifi_save(const char *ssid, const char *password)
{
    if (!valid_profile(ssid, password)) {
        return ESP_ERR_INVALID_ARG;
    }
    ESP_RETURN_ON_ERROR(nvs_flash_init(), TAG, "NVS unavailable");
    nvs_handle_t handle;
    ESP_RETURN_ON_ERROR(nvs_open(NVS_NAMESPACE, NVS_READWRITE, &handle), TAG, "NVS open");
    station_profile_t profile = {0};
    memcpy(profile.ssid, ssid, strlen(ssid));
    memcpy(profile.password, password, strlen(password));
    esp_err_t err = nvs_set_blob(handle, PROFILE_KEY, &profile, sizeof(profile));
    if (err == ESP_OK) {
        err = nvs_commit(handle);
    }
    nvs_close(handle);
    return err;
}

static esp_err_t load_profile(void)
{
    nvs_handle_t handle;
    esp_err_t err = nvs_open(NVS_NAMESPACE, NVS_READONLY, &handle);
    if (err == ESP_OK) {
        size_t length = sizeof(startup);
        err = nvs_get_blob(handle, PROFILE_KEY, &startup, &length);
        nvs_close(handle);
        if (err == ESP_OK && (length != sizeof(startup) ||
                             !valid_profile(startup.ssid, startup.password))) {
            return ESP_ERR_INVALID_ARG;
        }
    }
    if (err == ESP_ERR_NVS_NOT_FOUND) {
        startup = (station_profile_t){
            .ssid = CONFIG_PET_WIFI_SSID,
            .password = CONFIG_PET_WIFI_PASSWORD,
        };
        err = ESP_OK;
    }
    return err;
}

uint32_t pet_wifi_ip(void)
{
    return atomic_load(&ipv4);
}

bool pet_wifi_connected(void)
{
    return pet_wifi_ip() != 0;
}

const char *pet_wifi_hint(void)
{
    return atomic_load(&hint);
}

// Only signal the worker. Hosted RPC calls can block, especially if C61 has
// not yet been provisioned, so never issue them on the shared event loop.
static void on_station_event(void *worker, esp_event_base_t base, int32_t id, void *data)
{
    if (base == IP_EVENT && id == IP_EVENT_STA_GOT_IP) {
        const ip_event_got_ip_t *event = data;
        atomic_store(&ipv4, event->ip_info.ip.addr);
        atomic_store(&hint, NULL);
        ESP_LOGI(TAG, "STA IPv4 " IPSTR, IP2STR(&event->ip_info.ip));
    } else if (base == IP_EVENT && id == IP_EVENT_STA_LOST_IP) {
        if (!atomic_exchange(&ipv4, 0)) {
            return; // A prior disconnect already scheduled the retry.
        }
        atomic_store(&hint, "WI-FI RETRY");
    } else if (base == WIFI_EVENT && id == WIFI_EVENT_STA_DISCONNECTED) {
        const wifi_event_sta_disconnected_t *event = data;
        atomic_store(&ipv4, 0);
        atomic_store(&hint, event->reason == WIFI_REASON_NO_AP_FOUND
                              ? "NO AP 2.4G" : "WI-FI RETRY");
        ESP_LOGW(TAG, "STA disconnected (reason %u)", (unsigned)event->reason);
    } else {
        return;
    }
    xTaskNotifyGive((TaskHandle_t)worker);
}

static esp_err_t init_station(void)
{
    ESP_RETURN_ON_ERROR(esp_netif_init(), TAG, "Network stack unavailable");
    esp_err_t err = esp_event_loop_create_default();
    if (err != ESP_OK && err != ESP_ERR_INVALID_STATE) {
        return err;
    }
    if (!esp_netif_create_default_wifi_sta()) {
        return ESP_ERR_NO_MEM;
    }

    wifi_init_config_t init = WIFI_INIT_CONFIG_DEFAULT();
    ESP_RETURN_ON_ERROR(esp_wifi_init(&init), TAG, "Check C61 firmware and SDIO");
    ESP_RETURN_ON_ERROR(esp_wifi_set_storage(WIFI_STORAGE_RAM), TAG, "Wi-Fi storage");
    ESP_RETURN_ON_ERROR(esp_wifi_set_mode(WIFI_MODE_STA), TAG, "Station mode");
    wifi_config_t cfg = {0};
    memcpy(cfg.sta.ssid, startup.ssid, strlen(startup.ssid));
    memcpy(cfg.sta.password, startup.password, strlen(startup.password));
    // Choose by signal strength when several APs advertise the same SSID.
    cfg.sta.scan_method = WIFI_ALL_CHANNEL_SCAN;
    cfg.sta.sort_method = WIFI_CONNECT_AP_BY_SIGNAL;
    cfg.sta.threshold.authmode = startup.password[0] ? WIFI_AUTH_WPA2_PSK : WIFI_AUTH_OPEN;
    cfg.sta.sae_pwe_h2e = WPA3_SAE_PWE_BOTH;
    ESP_RETURN_ON_ERROR(esp_wifi_set_config(WIFI_IF_STA, &cfg), TAG, "Station configuration");
    ESP_RETURN_ON_ERROR(esp_wifi_start(), TAG, "Station start");
    // Avoid waiting for a DTIM beacon to deliver the desktop's pending frames.
    if (esp_wifi_set_ps(WIFI_PS_NONE) != ESP_OK) {
        ESP_LOGW(TAG, "Using C61 default power saving");
    }

    TaskHandle_t worker = xTaskGetCurrentTaskHandle();
    ESP_RETURN_ON_ERROR(esp_event_handler_register(WIFI_EVENT, WIFI_EVENT_STA_DISCONNECTED,
                                                  on_station_event, worker), TAG, "STA event");
    err = esp_event_handler_register(IP_EVENT, ESP_EVENT_ANY_ID, on_station_event, worker);
    if (err != ESP_OK) {
        esp_event_handler_unregister(WIFI_EVENT, WIFI_EVENT_STA_DISCONNECTED, on_station_event);
    }
    return err;
}

static void station_worker(void *arg)
{
    (void)arg;
    const esp_err_t err = init_station();
    if (err != ESP_OK) {
        atomic_store(&hint, "WI-FI ERROR");
        ESP_LOGE(TAG, "Wi-Fi unavailable (%s), USB remains available", esp_err_to_name(err));
        vTaskDelete(NULL);
        return;
    }
    unsigned retry_seconds = 1;
    while (true) {
        if (pet_wifi_connected()) {
            retry_seconds = 1;
            wifi_ap_record_t ap;
            if (esp_wifi_sta_get_ap_info(&ap) == ESP_OK) {
                ESP_LOGI(TAG, "STA channel %u, RSSI %d dBm", (unsigned)ap.primary, (int)ap.rssi);
            }
            ulTaskNotifyTake(pdTRUE, portMAX_DELAY);
            continue;
        }
        if (esp_wifi_connect() == ESP_OK) {
            // Normally a CONNECT attempt ends in GOT_IP or DISCONNECTED.
            // Also handle a silent AP or a failed DHCP exchange.
            if (!ulTaskNotifyTake(pdTRUE, pdMS_TO_TICKS(30000)) && !pet_wifi_connected()) {
                esp_wifi_disconnect();
            }
        }
        if (!pet_wifi_connected()) {
            vTaskDelay(pdMS_TO_TICKS(1000 * retry_seconds));
            retry_seconds = retry_seconds < 16 ? 2 * retry_seconds : 30;
            ulTaskNotifyTake(pdTRUE, 0);
        }
    }
}

esp_err_t pet_wifi_start(void)
{
    _Static_assert(sizeof(CONFIG_PET_WIFI_SSID) - 1 <= 32, "Wi-Fi SSID exceeds 32 bytes");
    _Static_assert(sizeof(CONFIG_PET_WIFI_PASSWORD) - 1 <= 63, "Wi-Fi password exceeds 63 bytes");
    // Keep unrelated NVS entries intact, even on a storage error.
    ESP_RETURN_ON_ERROR(nvs_flash_init(), TAG, "NVS unavailable");
    ESP_RETURN_ON_ERROR(load_profile(), TAG, "Cannot load Wi-Fi profile");
    if (startup.ssid[0] == '\0') {
        ESP_LOGI(TAG, "No SSID configured, skipping association");
        return ESP_OK;
    }
    if (!valid_profile(startup.ssid, startup.password)) {
        ESP_LOGE(TAG, "Invalid profile length");
        return ESP_ERR_INVALID_ARG;
    }
    atomic_store(&hint, "WI-FI JOIN");
    if (xTaskCreate(station_worker, "pet_wifi", 6144, NULL, 4, NULL) != pdPASS) {
        atomic_store(&hint, "WI-FI ERROR");
        return ESP_ERR_NO_MEM;
    }
    return ESP_OK;
}
