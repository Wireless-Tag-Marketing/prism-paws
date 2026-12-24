#include "offline.h"
#include <assert.h>
#include <stdio.h>

static uint8_t held, buttons;
static uint16_t mx, my;
static unsigned keys, moves;

void pet_render_key(uint8_t vk, const char *label, bool down, uint32_t now)
{
    (void)now;
    assert(label[0]==vk && !label[1]);
    assert(down ? !held : held==vk);
    held=down ? vk : 0;
    ++keys;
}

void pet_render_mouse(uint16_t x, uint16_t y, uint8_t mask, uint32_t now)
{
    (void)now;
    mx=x;
    my=y;
    buttons=mask;
    ++moves;
}

void pet_render_emote(uint8_t emotion, uint32_t now)
{
    (void)now;
    assert(emotion>=1 && emotion<=5);
}

static void check_demo(void)
{
    pet_demo_t demo={0};
    pet_demo_update(&demo,false,900);
    assert(!moves && !keys);
    pet_demo_update(&demo,true,1000);
    assert(held=='A' && !buttons);
    pet_demo_update(&demo,true,1130);
    assert(!held);
    pet_demo_update(&demo,true,1750);
    assert(held=='T' && buttons==1);
    // Pause, begin streaming or disable the demo before the 130 ms release.
    pet_demo_update(&demo,false,1780);
    assert(!held && !buttons && mx==32768 && my==32768);
    assert(keys==4 && moves==4);
    pet_demo_update(&demo,false,4000);
    pet_demo_update(&demo,false,3600000);
    assert(keys==4 && moves==4); // no repeated input while inactive
    pet_demo_update(&demo,true,3600010);
    assert(held=='S' && !buttons);
    pet_demo_update(&demo,false,3600011);
    assert(!held && !buttons && keys==6);
    pet_demo_update(&demo,true,UINT32_MAX-99);
    assert(held=='K');
    pet_demo_update(&demo,true,29);
    assert(held=='K');
    pet_demo_update(&demo,true,30);
    assert(!held);
}

int main(void)
{
    check_demo();
    assert(pet_offline_wait_ms(0,1000)==36);
    assert(pet_offline_wait_ms(9000,1000)==27);
    assert(pet_offline_wait_ms(9500,1000)==27);
    assert(pet_offline_wait_ms(35999,1000)==1);
    assert(pet_offline_wait_ms(36000,1000)==1);
    assert(pet_offline_wait_ms(120000,1000)==1);
    assert(pet_offline_wait_ms(120000,100)==10);
    puts("Demo input release, resume, time wrap and offline frame budget passed.");
}
