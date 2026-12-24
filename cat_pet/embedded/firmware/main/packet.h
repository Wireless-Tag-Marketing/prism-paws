#pragma once
#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>

enum { KC_HELLO, KC_JPEG, KC_PAUSE, KC_PROFILE, KC_PROBE, KC_VIEW_PROBE, KC_VIEW, KC_PRISM_JPEG };
enum { KC_CAPACITY = 128 * 1024, KC_HEADER = 16, KC_PORT = 37421 };
typedef bool (*kc_rx_fn)(void *, uint8_t, const uint8_t *, size_t);
typedef struct {
    uint8_t header[KC_HEADER];
    uint8_t *body;
    size_t pos, need;
} kc_parser_t;

uint32_t kc_crc32(const void *payload, size_t n);
bool kc_feed(kc_parser_t *p, const uint8_t *in, size_t len, kc_rx_fn on_packet, void *ctx);
bool kc_baseline(const uint8_t *jpeg, size_t n);
bool kc_supported_size(unsigned w, unsigned h);
bool kc_profile(const uint8_t *data, size_t n, char ssid[33], char pass[64]);
