#pragma once
#include "pet_render.h"
#include <math.h>

typedef struct {
    uint32_t tapped;
    uint8_t step;
    bool running, down;
} pet_demo_t;

// Called even when the display is streaming. Release the simulated inputs
// once on exit, without resetting the cat, transition or demo preference.
static inline void pet_demo_update(pet_demo_t *demo, bool run, uint32_t now)
{
    static const char *const letters[]={"K","A","T","S"};
    if (demo->down && (!run || now-demo->tapped>=130)) {
        const char *label=letters[demo->step];
        pet_render_key(label[0],label,false,now);
        demo->down=false;
    }
    if (!run) {
        if (demo->running) pet_render_mouse(32768,32768,0,now);
        demo->running=false;
        return;
    }
    demo->running=true;
    if (now-demo->tapped>=750) {
        demo->step=(demo->step+1)%4;
        const char *label=letters[demo->step];
        pet_render_key(label[0],label,true,now);
        if (demo->step==0) pet_render_emote(1+(now/3000)%5,now);
        demo->tapped=now;
        demo->down=true;
    }
    pet_render_mouse(32768+28500*sinf(now*.0018f),32768+17000*cosf(now*.0025f),
                     demo->down && demo->step==2 ? 1 : 0,now);
}

// Include rendering and scanout submission in the 36 ms frame budget.
// Round up to milliseconds and leave at least one RTOS tick for late frames.
static inline uint32_t pet_offline_wait_ms(int64_t elapsed_us, uint32_t tick_hz)
{
    const uint32_t tick_ms=(1000+tick_hz-1)/tick_hz;
    uint32_t remaining=elapsed_us>=36000 ? 0 : (36000-elapsed_us+999)/1000;
    return remaining>tick_ms ? remaining : tick_ms;
}
