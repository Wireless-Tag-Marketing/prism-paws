#pragma once
#include <stdbool.h>
#include <stdint.h>
#include "esp_err.h"
#include "stream_state.h"

typedef struct {
    uint32_t bytes, decode_us, scale_us;
    uint16_t width;
    bool prism;
} pet_frame_stats_t;
esp_err_t pet_link_init(void);
// Display task only. The JPEG engine never writes into an active scanout.
pet_source_t pet_link_poll(uint16_t *pixels, pet_frame_stats_t *frame, bool test_pattern);
void pet_link_wait(uint32_t timeout_ms);
