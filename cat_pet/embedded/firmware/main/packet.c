#include "packet.h"
#include <string.h>
#ifdef ESP_PLATFORM
#include "esp_rom_crc.h"
#endif

static uint32_t le32(const uint8_t *p)
{
    return p[0] | ((uint32_t)p[1]<<8) | ((uint32_t)p[2]<<16) | ((uint32_t)p[3]<<24);
}

uint32_t kc_crc32(const void *payload, size_t n)
{
    if (!n) return 0;
#ifdef ESP_PLATFORM
    return esp_rom_crc32_le(0, payload, n);
#else
    uint32_t x = ~0u;
    const uint8_t *p = payload;
    while (n--) {
        x ^= *p++;
        for (int bit=0; bit<8; ++bit) x = (x >> 1) ^ ((0u-(x&1)) & 0xEDB88320u);
    }
    return ~x;
#endif
}

static bool valid_header(const uint8_t *h, uint32_t n)
{
    if (h[4]!=1 || h[6] || h[7]) return false;
    switch (h[5]) {
        case KC_HELLO: return !n || n==32;
        case KC_PRISM_JPEG:
        case KC_JPEG: return n>=32 && n<=KC_CAPACITY;
        case KC_VIEW: return n==1 || n==9;
        case KC_PAUSE:
        case KC_VIEW_PROBE:
        case KC_PROBE: return !n;
        case KC_PROFILE: return n>=3 && n<=97;
        default: return false;
    }
}

static const char magic[] = "KCAT";
enum { MAGIC_LEN = sizeof(magic)-1 };

// An invalid header may already contain the start of the next packet.
// Keep the earliest full magic or a trailing K, KC or KCA for the next read.
static size_t resync_header(uint8_t *header)
{
    for (size_t i=1; i<KC_HEADER; ++i) {
        size_t left=KC_HEADER-i;
        if (memcmp(header+i,magic,left<MAGIC_LEN ? left : MAGIC_LEN)==0) {
            memmove(header,header+i,left);
            return left;
        }
    }
    return 0;
}

// One independent parser per byte stream. Handle fragmented headers, bursts,
// and resynchronisation after a malformed length without an allocation.
bool kc_feed(kc_parser_t *p, const uint8_t *in, size_t len, kc_rx_fn cb, void *ctx)
{
    while (len) {
        if (p->pos < KC_HEADER) {
            uint8_t c=*in++; --len;
            if (p->pos<MAGIC_LEN && c!=magic[p->pos]) {
                p->pos = (c=='K');
                if (p->pos) p->header[0]='K';
                continue;
            }
            p->header[p->pos++]=c;
            if (p->pos!=KC_HEADER) continue;
            p->need=le32(p->header+8);
            if (!valid_header(p->header,p->need)) {
                p->pos=resync_header(p->header);
                continue;
            }
        }
        size_t used=p->pos-KC_HEADER;
        size_t take=p->need-used;
        if (take>len) take=len;
        if (take) memcpy(p->body+used,in,take);
        p->pos+=take; in+=take; len-=take;
        if (p->pos!=p->need+KC_HEADER) continue;
        p->pos=0;
        if (le32(p->header+12)!=kc_crc32(p->body,p->need)) continue;
        if (!cb(ctx,p->header[5],p->body,p->need)) return false;
    }
    return true;
}

bool kc_profile(const uint8_t *data, size_t n, char ssid[33], char pass[64])
{
    if (n<3) return false;
    size_t a=data[0], b=data[1];
    if (!a || a>32 || (b && b<8) || b>63 || a+b+2!=n || memchr(data+2,0,a+b)) return false;
    memcpy(ssid,data+2,a); ssid[a]=0;
    memcpy(pass,data+2+a,b); pass[b]=0;
    return true;
}

// All three sizes are MCU aligned and map exactly onto the portrait LCD
// with the PPA's 1/16 scale steps. Do not accept arbitrary JPEG dimensions.
bool kc_supported_size(unsigned w,unsigned h)
{
    return (w==480 && h==640) || (w==384 && h==512) || (w==240 && h==320);
}

// Bound segment walks and only accept one three-component baseline frame.
bool kc_baseline(const uint8_t *p, size_t n)
{
    if (n<32 || n>KC_CAPACITY || p[0]!=255 || p[1]!=0xd8 ||
            p[n-2]!=255 || p[n-1]!=0xd9) return false;
    bool sof=false;
    for (size_t i=2; i+3<n;) {
        if (p[i++]!=255) return false;
        while (i<n && p[i]==255) ++i;
        if (i+3>n) return false;
        uint8_t tag=p[i++];
        size_t m=(p[i]<<8)|p[i+1];
        if (m<2 || m>n-i) return false;
        if (tag==0xda) return sof && m==12 && p[i+2]==3 && i+m<n-2;
        if (tag==0xc0) {
            if (sof || m!=17 || p[i+2]!=8 ||
                !kc_supported_size(((unsigned)p[i+5]<<8)|p[i+6],((unsigned)p[i+3]<<8)|p[i+4]) ||
                p[i+7]!=3 ||
                (p[i+9]!=0x22 && p[i+9]!=0x21 && p[i+9]!=0x11) ||
                p[i+12]!=0x11 || p[i+15]!=0x11) return false;
            sof=true;
        } else if (tag!=0xdb && tag!=0xc4 && tag!=0xdd && tag!=0xfe && (tag<0xe0 || tag>0xef)) {
            return false;
        }
        i+=m;
    }
    return false;
}
