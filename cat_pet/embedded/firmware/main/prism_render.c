#include "prism_render.h"
#include "pet_render.h"
#include <stdio.h>
#include <string.h>

enum { WIDTH = 480, HEIGHT = 640, WHITE = 0xffff, CYAN = 0x47df, AMBER = 0xfdc7 };
#ifdef ESP_PLATFORM
#include "pet_display.h"
_Static_assert(PET_DISPLAY_WIDTH == WIDTH && PET_DISPLAY_HEIGHT == HEIGHT, "Prism panel geometry");
#endif

static int left(display_mode_t m) { return (WIDTH - m.size) / 2 + m.dx; }
static int top(display_mode_t m)  { return (HEIGHT - m.size) / 2 + m.dy; }

// Start with the panel's mirror axes. Compose a clockwise rotation on the
// input side of that transform, i.e. (x,y) -> (n-1-y,x) before mirroring.
// The same signed strides work for artwork, labels and the calibration target.
static pet_canvas_t square(uint16_t *fb, display_mode_t m)
{
    int last = m.size - 1;
    int x = left(m) + (m.mirror_x ? last : 0);
    int y = top(m) + (m.mirror_y ? last : 0);
    pet_canvas_t c = {fb + y*WIDTH + x, m.size, m.size,
                      m.mirror_x ? -1 : 1, m.mirror_y ? -WIDTH : WIDTH};
    for (int i = 0; i < m.rotation; ++i) {
        c.origin += last*c.step_x;
        int step = c.step_x;
        c.step_x = c.step_y;
        c.step_y = -step;
    }
    return c;
}

void prism_mask_edges(uint16_t *fb, display_mode_t m)
{
    int x = left(m), y = top(m);
    int right = x + m.size, bottom = y + m.size;
    memset(fb, 0, y*WIDTH*sizeof(*fb));
    for (int j = y; j < bottom; ++j) {
        uint16_t *row = fb + j*WIDTH;
        if (x) memset(row, 0, x*sizeof(*fb));
        if (right < WIDTH) memset(row + right, 0, (WIDTH-right)*sizeof(*fb));
    }
    if (bottom < HEIGHT) memset(fb + bottom*WIDTH, 0, (HEIGHT-bottom)*WIDTH*sizeof(*fb));
}

void prism_render_offline(uint16_t *fb, display_mode_t m, uint32_t now_ms)
{
    memset(fb, 0, WIDTH*HEIGHT*sizeof(*fb));
    pet_render_prism(square(fb, m), now_ms);
}

static void rect(pet_canvas_t c, int x, int y, int w, int h, uint16_t color)
{
    for (int j = y; j < y+h; ++j)
        for (int i = x; i < x+w; ++i)
            c.origin[j*c.step_y + i*c.step_x] = color;
}

static void label(pet_canvas_t c, int x, int y, const char *text, int scale, uint16_t color)
{
    int width = ((int)strlen(text)*6 - 1)*scale;
    pet_render_label(c, x-width/2, y-7*scale/2, text, scale, color);
}

void prism_render_ip(uint16_t *fb, display_mode_t m, const char *address)
{
    pet_canvas_t c = square(fb, m);
    int scale = c.w < 384 ? 2 : 3;
    rect(c, 0, 0, c.w, 8*scale, 0);
    label(c, c.w/2, 4*scale, address, scale, WHITE);
}

void prism_render_test(uint16_t *fb, display_mode_t m)
{
    memset(fb, 0, WIDTH*HEIGHT*sizeof(*fb));
    pet_canvas_t c = square(fb, m);
    int n = c.w, mid = n/2;
    rect(c, 0, 0, n, 2, WHITE);
    rect(c, 0, n-2, n, 2, WHITE);
    rect(c, 0, 0, 2, n, WHITE);
    rect(c, n-2, 0, 2, n, WHITE);
    rect(c, mid-1, mid-32, 2, 64, WHITE);
    rect(c, mid-32, mid-1, 64, 2, WHITE);
    // Even-sized ring about the exact centre between the four central pixels.
    int radius = n/5;
    for (int j = -radius; j < radius; ++j) {
        for (int i = -radius; i < radius; ++i) {
            int d = (2*i+1)*(2*i+1) + (2*j+1)*(2*j+1);
            if (d >= (radius-2)*(radius-2)*4 && d <= radius*radius*4)
                c.origin[(j+mid)*c.step_y + (i+mid)*c.step_x] = CYAN;
        }
    }
    for (int j = 0; j < 20; ++j) rect(c, mid-1-j, 12+j, 2+j*2, 1, CYAN);
    rect(c, mid-3, 32, 6, 14, CYAN);
    label(c, mid, 65, "UP", 4, WHITE);
    label(c, n/8, mid, "L", 5, CYAN);
    label(c, n-n/8, mid, "R", 5, AMBER);
    char size[12];
    snprintf(size, sizeof(size), "%d PX", n);
    label(c, mid, n-42, size, 4, WHITE);
}
