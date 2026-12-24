// Standalone host smoke test. No ESP-IDF, GUI, serial port or hardware needed.
#include "pet_render.h"
#include "prism_render.h"
#include <stdio.h>
#include <stdlib.h>
#include <assert.h>
#include <string.h>

extern const unsigned char _binary_pet_atlas_bin_start[], _binary_pet_atlas_bin_end[];

#define WIDTH 480
#define HEIGHT 640
static uint16_t pixels[WIDTH*HEIGHT];
static uint16_t expected[WIDTH*HEIGHT];

static void save(int index) {
    char file[64]; snprintf(file,sizeof file,"frame-%02d.ppm",index);
    FILE *f=fopen(file,"wb"); assert(f);
    fprintf(f,"P6\n%d %d\n255\n",WIDTH,HEIGHT);
    for(int i=0;i<WIDTH*HEIGHT;i++) {
        fputc(pixels[i]>>8 & 248,f);
        fputc(pixels[i]>>3 & 252,f);
        fputc(pixels[i]<<3 & 248,f);
    }
    fclose(f);
}

static void render(int index,uint32_t ms) {
    pet_render_frame(pixels,ms);
    pet_render_text(pixels,18,8,"DEMO",0x536F);
    save(index);
}

static const display_mode_t prism={.prism=true,.size=416,.mirror_y=true};

static void check_edges(display_mode_t m, bool mask) {
    int x0=(WIDTH-m.size)/2+m.dx,y0=(HEIGHT-m.size)/2+m.dy;
    for(int y=0;y<HEIGHT;y++) {
        int x1=y>=y0 && y<y0+m.size ? x0+m.size : x0;
        for(int x=0;x<x0;x++) assert(pixels[y*WIDTH+x]==0);
        for(int x=x1;x<WIDTH;x++) assert(pixels[y*WIDTH+x]==0);
        if(mask) for(int x=x0;x<x1;x++) assert(pixels[y*WIDTH+x]==0xffff);
    }
}

// Verify the signed strides against the independent, coordinate-based
// definition on the wire. Cover artwork, text and the asymmetric test plate.
static void check_transform(display_mode_t m) {
    int last=m.size-1,x0=(WIDTH-m.size)/2+m.dx,y0=(HEIGHT-m.size)/2+m.dy;
    check_edges(m,false);
    for(int y=0;y<m.size;y++) for(int x=0;x<m.size;x++) {
        int u=x,v=y;
        switch(m.rotation) {
            case 1: u=last-y; v=x; break;
            case 2: u=last-x; v=last-y; break;
            case 3: u=y; v=last-x; break;
        }
        if(m.mirror_x) u=last-u;
        if(m.mirror_y) v=last-v;
        assert(pixels[(y0+v)*WIDTH+x0+u]==expected[(y0+y)*WIDTH+x0+x]);
    }
}

static void check_prism(void) {
    const display_mode_t bounds[]={
        {.prism=true,.size=320,.dx=-80,.dy=120},
        {.prism=true,.size=320,.dx=80,.dy=-120},
        {.prism=true,.size=416}, {.prism=true,.size=480,.dy=80},
        {.prism=true,.size=480,.dy=-80},
    };
    pet_render_init(WIDTH,HEIGHT,PET_CAT_PAOPAO);
    pet_render_mouse(0,65535,1,100);
    pet_render_key('A',"A",true,100);
    for(unsigned b=0;b<sizeof bounds/sizeof *bounds;b++) {
        display_mode_t base=bounds[b];
        memset(pixels,0xff,sizeof pixels);
        prism_mask_edges(pixels,base);
        check_edges(base,true);
        for(unsigned plate=0;plate<2;plate++) {
            if(plate) prism_render_test(expected,base);
            else {
                prism_render_offline(expected,base,189);
                prism_render_ip(expected,base,"255.255.255.255");
            }
            for(unsigned flags=0;flags<16;flags++) {
                display_mode_t m=base;
                m.rotation=flags%4;
                m.mirror_x=(flags&4)!=0;
                m.mirror_y=(flags&8)!=0;
                if(plate) prism_render_test(pixels,m);
                else {
                    prism_render_offline(pixels,m,189);
                    prism_render_ip(pixels,m,"255.255.255.255");
                }
                check_transform(m);
            }
        }
    }
    // Key action is retained, but a different typed label must change no pixels.
    prism_render_offline(expected,prism,189);
    pet_render_init(WIDTH,HEIGHT,PET_CAT_PAOPAO);
    pet_render_mouse(0,65535,1,100);
    pet_render_key('A',"ALT",true,100);
    prism_render_offline(pixels,prism,189);
    assert(!memcmp(expected,pixels,sizeof pixels));
    save(30); // panel orientation
    display_mode_t upright=prism;
    upright.mirror_y=false;
    prism_render_offline(pixels,upright,189);
    save(31); // as reflected
    pet_render_set_cat(PET_CAT_NANNAN,1000);
    prism_render_offline(pixels,upright,2110);
    save(32);
    prism_render_ip(pixels,upright,"192.0.2.21");
    save(33);
    prism_render_test(pixels,upright);
    save(34);
    for(int cat=0;cat<PET_CAT_COUNT;cat++) {
        pet_render_init(WIDTH,HEIGHT,cat);
        prism_render_offline(expected,prism,7620);
        for(int mood=1;mood<=6;mood++) {
            pet_render_emote(mood,7200);
            prism_render_offline(pixels,prism,7620);
            assert(memcmp(expected,pixels,sizeof pixels)!=0);
            check_edges(prism,false);
        }
    }
    printf("Prism: 16 transforms, 5 placements, mask, calibration, IP, actions verified.\n");
}
int main(void) {
    // Binary blobs have no ASan red zones. Reject stale, five-cat sprites
    // before dereferencing any offsets from a newer compositor.
    size_t atlas_size=(uintptr_t)_binary_pet_atlas_bin_end-(uintptr_t)_binary_pet_atlas_bin_start;
    assert(atlas_size==2u*(520*440*PET_CAT_COUNT + 660*172 + 88*68));
    for(int i=0;i<PET_CAT_COUNT;i++){
        pet_render_init(WIDTH,HEIGHT,i);
        render(i,0);
        pet_render_mouse(17000,13000,1,100);
        pet_render_key('A',"A",true,100);
        render(i+PET_CAT_COUNT,189);
        pet_render_set_cat((i+1)%PET_CAT_COUNT,1000);
        render(i+2*PET_CAT_COUNT,2300);
        render(i+3*PET_CAT_COUNT,6200);
    }
    for(int cat=0;cat<PET_CAT_COUNT;cat++) {
        pet_render_init(WIDTH,HEIGHT,cat);
        pet_render_frame(expected,7620);
        for(int i=1;i<=6;i++) {
            pet_render_emote(i,7200);
            if(cat==PET_CAT_PAOPAO) render(4*PET_CAT_COUNT+i-1,7620);
            else pet_render_frame(pixels,7620);
            assert(memcmp(expected+32*WIDTH,pixels+32*WIDTH,2*WIDTH*(HEIGHT-32))!=0);
        }
    }
    // At the screen corners the mouse paw stretches furthest and the
    // opposite arm can cross the chest to reach the far side of the keyboard.
    for(int corner=0;corner<4;corner++){
        pet_render_init(WIDTH,HEIGHT,PET_CAT_PAOPAO);
        pet_render_mouse((corner&1)?65535:0,(corner&2)?65535:0,1,100);
        pet_render_key((corner&1)?0x08:0x1b,NULL,true,100);
        for(unsigned t=100;t<900;t+=33) pet_render_frame(pixels,t);
    }
    check_prism();
    // Sweep all directed pairs near the uint32_t wrap, including screen
    // clipping at the edges. Use ASan/UBSan on this path when changing math.
    unsigned pairs=0;
    for(int i=0;i<PET_CAT_COUNT;i++) for(int j=0;j<PET_CAT_COUNT;j++) if(i!=j){
        pet_render_init(WIDTH,HEIGHT,i);
        uint32_t begin=UINT32_MAX-1621;
        pet_render_set_cat(j,begin);
        for(unsigned t=0;t<5200;t+=130) {
            pet_render_frame(pixels,begin+t);
            prism_render_offline(pixels,prism,begin+t);
            check_edges(prism,false);
            if(t>=750 && t<=1950) {
                for(int y=0;y<HEIGHT;y++) {
                    assert(!pixels[y*WIDTH+32]);
                    assert(!pixels[y*WIDTH+447]);
                }
            }
        }
        // Verify that the incoming cat really arrived, with its own coat.
        pet_render_frame(pixels,begin+5200);
        static uint16_t final_prism[WIDTH*HEIGHT];
        prism_render_offline(final_prism,prism,begin+5200);
        pet_render_init(WIDTH,HEIGHT,j);
        pet_render_frame(expected,begin+5200);
        assert(memcmp(expected,pixels,sizeof pixels)==0);
        prism_render_offline(expected,prism,begin+5200);
        assert(memcmp(expected,final_prism,sizeof pixels)==0);
        pairs++;
    }
    printf("Normal + prism: %d cats, %d expressions and %u handovers verified.\n",
           PET_CAT_COUNT,6*PET_CAT_COUNT,pairs);
}
