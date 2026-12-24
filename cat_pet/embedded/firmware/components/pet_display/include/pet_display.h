#pragma once

#include <stdint.h>
#include "esp_err.h"

#ifdef __cplusplus
extern "C" {
#endif

#define PET_DISPLAY_WIDTH  480
#define PET_DISPLAY_HEIGHT 640

/** Initialize the WT9932P4C61-TINY board's portrait ST7102 and backlight. */
esp_err_t pet_display_init(void);

// Single rendering task only. The tightly packed RGB565 buffer remains writable
// until a successful present. Acquire it again before touching the next frame.
uint16_t *pet_display_back_buffer(void);
esp_err_t pet_display_present(const uint16_t *pixels);

#ifdef __cplusplus
}
#endif
