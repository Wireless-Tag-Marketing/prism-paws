#pragma once

#include <stdbool.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// Persistent atlas indices in embedded/art/atlas.mjs order. Append new cats.
enum {
    PET_CAT_NANNAN, PET_CAT_ECHO, PET_CAT_RUYI, PET_CAT_JINBAO,
    PET_CAT_BIUBIU, PET_CAT_PAOPAO, PET_CAT_COUNT
};

// Single-owner API. Call from the display task, in increasing uint32_t
// milliseconds (wrap is allowed). The renderer performs no heap allocation.
void pet_render_init(int width, int height, uint8_t cat);
void pet_render_set_cat(uint8_t cat, uint32_t now_ms);
void pet_render_key(uint8_t vk, const char *label, bool down, uint32_t now_ms);
// Normalized pointer coordinates 0..65535. Button bits: left 1, right 2, middle 4.
void pet_render_mouse(uint16_t x, uint16_t y, uint8_t buttons, uint32_t now_ms);
// 0 wake, 1 happy, 2 angry, 3 boop, 4 chin scratch, 5 dizzy, 6 sleep.
void pet_render_emote(uint8_t emotion, uint32_t now_ms);
// The frame buffer holds width * height RGB565 pixels, native byte order.
// The area y=0..31 is kept free for caller-supplied status text.
void pet_render_frame(uint16_t *pixels, uint32_t now_ms);
// ASCII, top left origin, 12 px advance and 16 px line height, clipped.
void pet_render_text(uint16_t *pixels, int x, int y, const char *label, uint16_t color);

// A clipped view directly into an RGB565 frame. Signed strides count pixels
// from the logical top left, so both axes can be reflected or exchanged.
typedef struct {
    uint16_t *origin;
    int w,h,step_x,step_y;
} pet_canvas_t;
// Draw foreground only into a pre-cleared square, with no desk or key labels.
void pet_render_prism(pet_canvas_t target, uint32_t now_ms);
void pet_render_label(pet_canvas_t target, int x, int y, const char *label,
                      int scale, uint16_t color);

#ifdef __cplusplus
}
#endif
