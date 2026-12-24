#pragma once

#include <stdbool.h>
#include <stdint.h>
#include "esp_err.h"

#ifdef __cplusplus
extern "C" {
#endif

// Call once. ESP_OK means association was scheduled or SSID is empty (USB only).
esp_err_t pet_wifi_start(void);
// Persist a USB-supplied profile for next boot. Never expose this over Wi-Fi.
esp_err_t pet_wifi_save(const char *ssid, const char *password);
bool pet_wifi_connected(void);
// Zero until DHCP succeeds, otherwise the IPv4 address in network byte order.
uint32_t pet_wifi_ip(void);
// Short ASCII hint for the display while waiting for an address, or NULL.
const char *pet_wifi_hint(void);

#ifdef __cplusplus
}
#endif
