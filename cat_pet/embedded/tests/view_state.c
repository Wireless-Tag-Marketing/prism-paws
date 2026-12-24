// Use the actual P4 state machine with a deterministic clock and NVS double.
// The firmware headers are supplied by check.sh in a private temp directory.
#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "display_mode.h"

typedef int SemaphoreHandle_t;
typedef int nvs_handle_t;
typedef int esp_err_t;
#define ESP_OK 0
#define ESP_ERR_NO_MEM -1
#define ESP_ERR_NVS_NOT_FOUND -2
#define NVS_READWRITE 1
#define ESP_ERROR_CHECK(err) assert((err)==ESP_OK)
#define ESP_LOGW(tag, ...) ((void)tag)
#define ESP_LOGI(tag, ...) ((void)tag)
#define xSemaphoreCreateMutex() 1
#define xSemaphoreTake(m, t) assert(m)
#define xSemaphoreGive(m) assert(m)
#define nvs_flash_init() ESP_OK

static int64_t now;
static int writes;
static bool fail;
static uint8_t persisted[VIEW_BYTES];

static int64_t esp_timer_get_time(void) { return now; }
static int nvs_open(const char *ns, int access, nvs_handle_t *handle)
{
    assert(!strcmp(ns,"pet_display") && access==NVS_READWRITE);
    *handle=1;
    return ESP_OK;
}
static int nvs_get_blob(int h, const char *key, void *value, size_t *len)
{
    assert(h && !strcmp(key,"prism_v1") && *len==VIEW_BYTES);
    if (!writes) return ESP_ERR_NVS_NOT_FOUND;
    memcpy(value,persisted,VIEW_BYTES);
    return ESP_OK;
}
static int nvs_set_blob(int h, const char *key, const void *value, size_t len)
{
    assert(h && !strcmp(key,"prism_v1") && len==VIEW_BYTES);
    if (fail) return ESP_ERR_NO_MEM;
    writes++;
    memcpy(persisted,value,len);
    return ESP_OK;
}
static int nvs_commit(int h) { assert(h); return ESP_OK; }

#include "display_mode.c"

int main(void)
{
    const char usb=1,wifi=2;
    uint8_t reply[8], read=VIEW_READ, cancel=VIEW_CANCEL;
    uint8_t change[9]={VIEW_PREVIEW,13,3,160,1,224,255,112,0};
    display_mode_init();
    display_mode_t m=display_mode_get();
    assert(!m.prism && m.size==416 && m.mirror_y && !m.test);
    assert(!display_mode_command(&usb,change,9,reply));
    assert(reply[0]==4 && display_mode_get().test && !writes);
    assert(display_mode_command(&wifi,change,9,reply)==VIEW_BUSY);
    display_mode_release(&wifi);
    now=4000000;
    assert(!display_mode_command(&usb,&read,1,reply));
    now=8000000;
    assert(display_mode_get().test);
    assert(!display_mode_command(&wifi,&read,1,reply));
    now=9000000;
    assert(!display_mode_get().prism); // another peer cannot renew a preview
    assert(!display_mode_command(&wifi,change,9,reply));
    assert(!display_mode_command(&wifi,&cancel,1,reply));
    assert(!display_mode_get().prism);
    assert(!display_mode_command(&usb,change,9,reply));
    display_mode_release(&usb);
    assert(!display_mode_get().test);
    change[0]=VIEW_SAVE;
    assert(display_mode_command(&usb,change,9,reply)==VIEW_INVALID && !writes);
    change[1]=5;
    assert(!display_mode_command(&usb,change,9,reply));
    assert(!display_mode_command(&usb,change,9,reply) && writes==1);
    memset(stored,0,sizeof(stored));
    saved=(display_mode_t){0};
    display_mode_init();
    m=display_mode_get();
    assert(m.prism && m.mirror_y && m.rotation==3 && m.dx==-32 && m.dy==112 && !m.test);
    change[1]=4;
    fail=true;
    assert(display_mode_command(&wifi,change,9,reply)==VIEW_STORAGE);
    assert(display_mode_get().prism && reply[0]==5 && writes==1);
    puts("Preview lease, ownership, cancellation, NVS reload, wear and failure tests passed.");
}
