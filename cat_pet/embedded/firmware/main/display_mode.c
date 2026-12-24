#include "display_mode.h"
#include <string.h>
#include "esp_log.h"
#include "esp_timer.h"
#include "freertos/FreeRTOS.h"
#include "freertos/semphr.h"
#include "nvs.h"
#include "nvs_flash.h"

static const char *TAG = "pet_view";
static const char *KEY = "prism_v1";
static uint8_t stored[VIEW_BYTES] = {4, 0, 0xa0, 1, 0, 0, 0, 0}; // normal, 416, mirror Y
static display_mode_t saved, preview;
static const void *preview_owner;
static int64_t preview_until;
static SemaphoreHandle_t mutex;
static nvs_handle_t config;
static bool writable;

void display_mode_init(void)
{
    mutex = xSemaphoreCreateMutex();
    ESP_ERROR_CHECK(mutex ? ESP_OK : ESP_ERR_NO_MEM);
    display_mode_decode(stored, &saved);
    // Never erase the shared NVS partition on a storage failure.
    esp_err_t err = nvs_flash_init();
    if (err == ESP_OK) err = nvs_open("pet_display", NVS_READWRITE, &config);
    if (err != ESP_OK) {
        ESP_LOGW(TAG, "Settings unavailable: %s", esp_err_to_name(err));
        return;
    }
    writable = true;
    uint8_t blob[VIEW_BYTES];
    size_t size = sizeof(blob);
    display_mode_t m;
    err = nvs_get_blob(config, KEY, blob, &size);
    if (err == ESP_OK && size == VIEW_BYTES && display_mode_decode(blob, &m) && !m.test) {
        memcpy(stored, blob, VIEW_BYTES);
        saved = m;
    } else if (err != ESP_ERR_NVS_NOT_FOUND) {
        ESP_LOGW(TAG, "Invalid calibration, using normal mode");
    }
    ESP_LOGI(TAG, "Display %s, size %u, offset %d %d", saved.prism ? "prism" : "normal",
             saved.size, saved.dx, saved.dy);
}

static void expire(void)
{
    if (preview_owner && esp_timer_get_time() >= preview_until) preview_owner = NULL;
}

display_mode_t display_mode_get(void)
{
    xSemaphoreTake(mutex, portMAX_DELAY);
    expire();
    display_mode_t m = preview_owner ? preview : saved;
    xSemaphoreGive(mutex);
    return m;
}

void display_mode_release(const void *owner)
{
    xSemaphoreTake(mutex, portMAX_DELAY);
    if (preview_owner == owner) preview_owner = NULL;
    xSemaphoreGive(mutex);
}

uint8_t display_mode_command(const void *owner, const uint8_t *data, unsigned len,
                             uint8_t out[VIEW_BYTES])
{
    uint8_t result = VIEW_OK;
    display_mode_t next;
    xSemaphoreTake(mutex, portMAX_DELAY);
    expire();
    if (len == 1 && data[0] == VIEW_READ) {
        // PetLink polls every 1.5 s. A dead client cannot leave the pattern on screen.
    } else if (preview_owner && owner != preview_owner) {
        result = VIEW_BUSY;
    } else if (len == 1 && data[0] == VIEW_CANCEL) {
        preview_owner = NULL;
    } else if (len != VIEW_BYTES+1 || !display_mode_decode(data+1, &next)) {
        result = VIEW_INVALID;
    } else if (data[0] == VIEW_PREVIEW) {
        preview = next;
        preview_owner = owner;
    } else if (data[0] == VIEW_SAVE && !next.test) {
        if (memcmp(stored, data+1, VIEW_BYTES) != 0) {
            if (!writable || nvs_set_blob(config, KEY, data+1, VIEW_BYTES) != ESP_OK ||
                nvs_commit(config) != ESP_OK) {
                result = VIEW_STORAGE;
            } else {
                memcpy(stored, data+1, VIEW_BYTES);
                saved = next;
                ESP_LOGI(TAG, "Saved %s, size %u, offset %d %d", saved.prism ? "prism" : "normal",
                         saved.size, saved.dx, saved.dy);
            }
        }
        preview_owner = NULL;
    } else {
        result = VIEW_INVALID;
    }
    if (owner == preview_owner) preview_until = esp_timer_get_time() + 5000000;
    memcpy(out, stored, VIEW_BYTES);
    xSemaphoreGive(mutex);
    return result;
}
