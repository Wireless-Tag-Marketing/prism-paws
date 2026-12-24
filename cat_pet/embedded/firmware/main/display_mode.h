#pragma once
#include <stdint.h>
#include <stdbool.h>

// Coordinates are in panel pixels. Rotate clockwise first, then mirror
// on the panel axes. Never persist the test pattern.
typedef struct {
    bool prism, test;
    uint16_t size;
    int16_t dx, dy;
    uint8_t rotation;
    bool mirror_x, mirror_y;
} display_mode_t;

enum { VIEW_READ, VIEW_PREVIEW, VIEW_SAVE, VIEW_CANCEL, VIEW_BYTES = 8 };
enum { VIEW_OK, VIEW_INVALID, VIEW_BUSY, VIEW_STORAGE };
void display_mode_init(void);
display_mode_t display_mode_get(void);
void display_mode_release(const void *owner);
// The response is always the last committed calibration, including during preview.
uint8_t display_mode_command(const void *owner, const uint8_t *data, unsigned len,
                             uint8_t saved[VIEW_BYTES]);

static inline bool display_mode_decode(const uint8_t *v, display_mode_t *out)
{
    display_mode_t m = {
        .prism = (v[0] & 1) != 0, .mirror_x = (v[0] & 2) != 0,
        .mirror_y = (v[0] & 4) != 0, .test = (v[0] & 8) != 0,
        .rotation = v[1], .size = v[2] | (v[3] << 8),
        .dx = (int16_t)(v[4] | (v[5] << 8)), .dy = (int16_t)(v[6] | (v[7] << 8)),
    };
    if ((v[0] & 0xf0) || m.rotation > 3 || (m.test && !m.prism) ||
        m.size < 320 || m.size > 480 || m.size % 8) return false;
    int x = (480 - m.size) / 2;
    int y = (640 - m.size) / 2;
    if (y > 120) y = 120;
    if (m.dx < -x || m.dx > x || m.dy < -y || m.dy > y) return false;
    *out = m;
    return true;
}
