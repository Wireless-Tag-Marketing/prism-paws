// Native smoke tests of the exact stream parser linked into the P4 firmware.
#include "packet.h"
#include "display_mode.h"
#include <assert.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <io.h>
#include <fcntl.h>
#endif

static uint8_t payload[KC_CAPACITY], frame[KC_CAPACITY + KC_HEADER];
static int calls;
static bool receive(void *user, uint8_t kind, const uint8_t *p, size_t n) {
    (void)user;
    if (kind==KC_JPEG || kind==KC_PRISM_JPEG) assert(kc_baseline(p,n));
    ++calls;
    return true;
}

static void le(uint8_t *p,uint32_t x) {
    for (int i=0;i<4;i++) p[i]=(uint8_t)(x>>(8*i));
}

static size_t packet(unsigned type,size_t n) {
    memcpy(frame,"KCAT\1",5);
    frame[5]=type;
    le(frame+8,n);
    le(frame+12,kc_crc32(frame+16,n));
    return n+16;
}

static void validate(uint8_t *data,size_t n) {
    kc_parser_t parser={.body=payload};
    size_t off=0;
    int before=calls;
    while (off<n) {
        size_t m=1+((off*7)%1021);
        if (m>n-off) m=n-off;
        assert(kc_feed(&parser,data+off,m,receive,NULL));
        off+=m;
    }
    assert(calls==before+1);
}

#ifndef PIPE_PROBE
static void check_resync(void) {
    // A truncated, invalid header can overlap the next HELLO by 1–12 bytes.
    // Split the stream at every byte, including inside the new magic.
    uint8_t stream[KC_HEADER*2];
    packet(KC_HELLO,0);
    for (size_t off=4;off<KC_HEADER;++off) {
        memset(stream,0xff,off);
        memcpy(stream,"KCAT",4);
        memcpy(stream+off,frame,KC_HEADER);
        size_t n=off+KC_HEADER;
        for (size_t cut=0;cut<=n;++cut) {
            kc_parser_t p={.body=payload};
            int before=calls;
            assert(kc_feed(&p,stream,cut,receive,NULL));
            assert(kc_feed(&p,stream+cut,n-cut,receive,NULL));
            assert(calls==before+1 && p.pos==0);
        }
    }

    // Multiple bad candidates before one valid header in a single read.
    memcpy(stream,"KCATKCATKCATKCAT",KC_HEADER);
    memcpy(stream+KC_HEADER,frame,KC_HEADER);
    validate(stream,KC_HEADER*2);

    // A bad CRC does not turn bytes from a declared payload into commands.
    memcpy(frame+KC_HEADER,stream+KC_HEADER,KC_HEADER);
    memcpy(frame+2*KC_HEADER,stream+KC_HEADER,KC_HEADER);
    size_t n=packet(KC_HELLO,32);
    frame[12]^=1;
    kc_parser_t p={.body=payload};
    int before=calls;
    assert(kc_feed(&p,frame,n,receive,NULL));
    assert(calls==before && p.pos==0);
}
#endif

// Optional Windows test mode consumes just the anonymous pipe. Only aggregate
// counts are written. No pixel data, key names or screenshots are persisted.
static int pipe_test(void) {
#ifdef _WIN32
    _setmode(_fileno(stdin),_O_BINARY);
#endif
    unsigned n, valid=0;
    while (fread(&n,4,1,stdin)==1) {
        if (n>KC_CAPACITY || fread(frame+16,1,n,stdin)!=n) return 2;
        if (!n) continue;
        if (!kc_baseline(frame+16,n)) return 3;
        validate(frame,packet(KC_JPEG,n));
        if (++valid==10) {
            FILE *out=fopen("probe.txt","w");
            if (!out) return 4;
            fprintf(out,"10 valid 480x640 baseline JPEG frames, fragmented parser OK\n");
            fclose(out);
            return 0;
        }
    }
    return 5;
}

int main(int argc, char **argv) {
    (void)argc; (void)argv;
#ifdef PIPE_PROBE
    return pipe_test();
#else
    (void)pipe_test;
    assert(kc_crc32(NULL,0)==0);
    assert(kc_crc32("123456789",9)==0xcbf43926);
    uint8_t data[64]={0};
    kc_parser_t p={.body=payload};
    packet(KC_HELLO,0);
    for(int i=0;i<16;++i) assert(kc_feed(&p,frame+i,1,receive,NULL));
    assert(calls==1);
    packet(KC_PAUSE,0);
    memcpy(data,frame,16);
    memcpy(data+16,frame,16);
    assert(kc_feed(&p,data,32,receive,NULL) && calls==3);
    memset(frame+16,7,32);
    validate(frame,packet(KC_HELLO,32));
    frame[12]^=1;
    assert(kc_feed(&p,frame,48,receive,NULL) && calls==4);
    frame[5]=1; le(frame+8,KC_CAPACITY+1);
    assert(kc_feed(&p,frame,16,receive,NULL) && calls==4);
    packet(KC_HELLO,0);
    assert(kc_feed(&p,frame,16,receive,NULL) && calls==5);
    uint8_t wifi[]={2,8,'a','b','1','2','3','4','5','6','7','8'};
    char a[33],b[64];
    assert(kc_profile(wifi,sizeof(wifi),a,b) && !strcmp(a,"ab") && !strcmp(b,"12345678"));
    assert(!kc_profile(wifi,sizeof(wifi)-1,a,b));
    wifi[0]=33; assert(!kc_profile(wifi,sizeof(wifi),a,b));
    wifi[0]=2; wifi[6]=0; assert(!kc_profile(wifi,sizeof(wifi),a,b));
    uint8_t test[40]={255,216,255,192,0,17,8,2,128,1,224,3,1,34,0,2,17,1,3,17,1,
                      255,218,0,12,3,1,0,2,17,3,17,0,63,0,0,0,0,255,217};
    assert(kc_baseline(test,sizeof(test)));
    for (size_t i=0;i<sizeof(test);++i) assert(!kc_baseline(test,i));
    test[3]=194; assert(!kc_baseline(test,sizeof(test)));
    test[3]=192; test[10]=225; assert(!kc_baseline(test,sizeof(test)));
    test[7]=2; test[8]=0; test[9]=1; test[10]=128;
    assert(kc_baseline(test,sizeof(test))); // 384 x 512
    test[7]=1; test[8]=64; test[9]=0; test[10]=240;
    assert(kc_baseline(test,sizeof(test))); // 240 x 320
    test[8]=65; assert(!kc_baseline(test,sizeof(test)));
    assert(!kc_supported_size(384,640) && !kc_supported_size(240,512));
    validate(frame,packet(KC_PROBE,0));
    validate(frame,packet(KC_VIEW_PROBE,0));
    frame[16]=VIEW_READ;
    validate(frame,packet(KC_VIEW,1));
    uint8_t view[]={VIEW_PREVIEW,13,3,160,1,224,255,112,0};
    memcpy(frame+16,view,sizeof(view));
    validate(frame,packet(KC_VIEW,sizeof(view)));
    display_mode_t m;
    assert(display_mode_decode(view+1,&m));
    assert(m.test && m.prism && m.mirror_y && !m.mirror_x && m.rotation==3);
    assert(m.dx==-32 && m.dy==112 && m.size==416);
    for (unsigned i=1;i<sizeof(view);i++) {
        uint8_t saved=view[i];
        view[i]=i==6 ? 0 : 127;
        assert(!display_mode_decode(view+1,&m));
        view[i]=saved;
    }
    test[8]=64;
    memcpy(frame+16,test,sizeof(test));
    validate(frame,packet(KC_PRISM_JPEG,sizeof(test)));
    check_resync();
    puts("CRC, framing, resync, fragmented reads, profile, JPEG dimensions and prism parameters OK");
    return 0;
#endif
}
