#pragma once

#include "display_mode.h"

// All calls use a full 480 x 640 RGB565 panel and a validated display mode.
void prism_render_offline(uint16_t *fb, display_mode_t mode, uint32_t now_ms);
void prism_render_test(uint16_t *fb, display_mode_t mode);
void prism_render_ip(uint16_t *fb, display_mode_t mode, const char *address);
// The PC has already positioned and transformed the incoming image. Suppress
// any JPEG ringing or PPA interpolation outside the physical aperture.
void prism_mask_edges(uint16_t *fb, display_mode_t mode);
