// RGB565 compositor for the P4. Single display task, no heap allocations.
// Coordinates for each actor follow the 660 px desktop pose exports.
#include "pet_render.h"
#include <math.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>

extern const uint16_t atlas[] __asm__("_binary_pet_atlas_bin_start");
enum { CAT_W=520, CAT_H=440, KEYBOARD=PET_CAT_COUNT*CAT_W*CAT_H, MOUSE=KEYBOARD+660*172 };
typedef struct {
    int w,h;
    uint8_t cat,prev,emotion,buttons,vk[2],hand,click;
    bool switching,have_mouse,have_key,have_click;
    int16_t kx[2],ky[2];
    bool arm_on[2];
    uint32_t key_at[2],hold[2],key_time,click_at,move_at,move_start,emotion_at,transition,activity;
    char label[13];
    float mx,my;
} state_t;
static state_t s;
static pet_canvas_t canvas;
static pet_canvas_t panel(uint16_t *pixels) {
    return (pet_canvas_t){pixels,s.w,s.h,1,s.w};
}
static inline uint16_t *pixel(int x,int y) {
    return canvas.origin+(x*canvas.step_x+y*canvas.step_y);
}
static inline int min_i(int a,int b) { return a<b?a:b; }
static inline int max_i(int a,int b) { return a>b?a:b; }
static inline float sat(float a) { return a<0?0:a>1?1:a; }
static inline float smooth(float a) { a=sat(a); return a*a*(3-2*a); }
static inline int rnd(float a) { return (int)(a+(a>=0?.5f:-.5f)); }
static inline uint16_t rgb(unsigned c) {
    return (uint16_t)(((c>>8)&0xf800)|((c>>5)&0x07e0)|((c>>3)&0x001f));
}
static uint16_t mix(uint16_t a,uint16_t b,int t) {
    int lo=32-t;
    int r=((a>>11)*lo+(b>>11)*t+16)>>5;
    int g=(((a>>5)&63)*lo+((b>>5)&63)*t+16)>>5;
    int bl=((a&31)*lo+(b&31)*t+16)>>5;
    return (uint16_t)((r<<11)|(g<<5)|bl);
}
static void span(int x,int y,int end,uint16_t c) {
    if((unsigned)y>=(unsigned)canvas.h) return;
    int left=max_i(0,x), right=min_i(canvas.w,end);
    for(int i=left;i<right;i++) *pixel(i,y)=c;
}
static void oval(int x,int y,int w,int h,uint16_t a,uint16_t b) {
    if(w<1||h<1) return;
    for(int j=max_i(-h,-y);j<=min_i(h,canvas.h-1-y);j++){
        float f=(float)j/h;
        int r=rnd(w*sqrtf(fmaxf(0,1-f*f)));
        span(x-r,y+j,x+r+1,a==b?a:mix(a,b,(j+h)*16/h));
    }
}
static void disc(int x,int y,int r,uint16_t c) { oval(x,y,r,r,c,c); }
static void line(int x,int y,int xx,int yy,int r,uint16_t c) {
    int dx=xx-x, dy=yy-y, n=max_i(1,max_i(dx<0?-dx:dx,dy<0?-dy:dy));
    for(int i=0;i<=n;i++) disc(x+dx*i/n,y+dy*i/n,r,c);
}
static void round_box(int x,int y,int w,int h,int r,uint16_t c) {
    for(int j=0;j<h;j++) {
        int d=max_i(0,max_i(r-j,j-(h-r-1)));
        int inset=r-rnd(sqrtf((float)(r*r-d*d)));
        span(x+inset,y+j,x+w-inset,c);
    }
}
// Original 5 x 7 pixel alphabet, with uppercase display variants for lowercase.
static const uint8_t font[][7] = {
    ['A']={14,17,17,31,17,17,17}, ['B']={30,17,17,30,17,17,30},
    ['C']={15,16,16,16,16,16,15}, ['D']={30,17,17,17,17,17,30},
    ['E']={31,16,16,30,16,16,31}, ['F']={31,16,16,30,16,16,16},
    ['G']={15,16,16,23,17,17,15}, ['H']={17,17,17,31,17,17,17},
    ['I']={14,4,4,4,4,4,14}, ['J']={7,2,2,2,2,18,12},
    ['K']={17,18,20,24,20,18,17}, ['L']={16,16,16,16,16,16,31},
    ['M']={17,27,21,21,17,17,17}, ['N']={17,25,25,21,19,19,17},
    ['O']={14,17,17,17,17,17,14}, ['P']={30,17,17,30,16,16,16},
    ['Q']={14,17,17,17,21,18,13}, ['R']={30,17,17,30,20,18,17},
    ['S']={15,16,16,14,1,1,30}, ['T']={31,4,4,4,4,4,4},
    ['U']={17,17,17,17,17,17,14}, ['V']={17,17,17,17,17,10,4},
    ['W']={17,17,17,21,21,21,10}, ['X']={17,17,10,4,10,17,17},
    ['Y']={17,17,10,4,4,4,4}, ['Z']={31,1,2,4,8,16,31},
    ['0']={14,17,19,21,25,17,14}, ['1']={4,12,4,4,4,4,14},
    ['2']={14,17,1,2,4,8,31}, ['3']={30,1,1,14,1,1,30},
    ['4']={2,6,10,18,31,2,2}, ['5']={31,16,16,30,1,1,30},
    ['6']={14,16,16,30,17,17,14}, ['7']={31,1,1,2,4,8,8},
    ['8']={14,17,17,14,17,17,14}, ['9']={14,17,17,15,1,1,14},
    ['-']={0,0,0,31}, ['+']={0,4,4,31,4,4}, ['/']={1,1,2,4,8,16,16},
    ['\\']={16,16,8,4,2,1,1}, ['=']={0,0,31,0,31}, ['_']={0,0,0,0,0,0,31},
    [':']={0,4,4,0,4,4}, ['.']={0,0,0,0,0,6,6}, [';']={0,4,4,0,4,4,8},
    [',']={0,0,0,0,6,4,8}, ['!']={4,4,4,4,4,0,4}, ['?']={14,17,1,2,4,0,4},
    ['[']={14,8,8,8,8,8,14}, [']']={14,2,2,2,2,2,14}, ['\'']={4,4,8},
    ['(']={2,4,8,8,8,4,2}, [')']={8,4,2,2,2,4,8}, ['*']={0,21,14,31,14,21},
    ['<']={1,2,4,8,4,2,1}, ['>']={16,8,4,2,4,8,16}, [96]={8,4,2},
    ['%']={25,25,2,4,8,19,19}, ['#']={10,10,31,10,31,10,10}, ['|']={4,4,4,4,4,4,4},
    ['@']={14,17,23,21,23,16,15}, ['~']={0,0,8,21,2},
};
static void text(int x,int y,const char *label,int k,uint16_t c) {
    if (!label) return;
    for(;*label && x<canvas.w;label++,x+=k*6) {
        unsigned ch=(unsigned char)*label;
        if(ch>='a'&&ch<='z') ch-=32;
        if(ch>=sizeof font/sizeof font[0]) ch='?';
        for(int j=0;j<7;j++) for(int i=0;i<5;i++) {
            if(font[ch][j]&(16>>i)) for(int v=0;v<k;v++)
                span(x+i*k,y+j*k+v,x+(i+1)*k,c);
        }
    }
}
void pet_render_text(uint16_t *pixels,int x,int y,const char *label,uint16_t color) {
    pet_render_label(panel(pixels),x,y,label,2,color);
}
void pet_render_label(pet_canvas_t target,int x,int y,const char *label,int scale,uint16_t color) {
    if (!target.origin || scale<1) return;
    canvas=target;
    text(x,y,label,scale,color);
}
void pet_render_init(int width,int height,uint8_t cat) {
    s=(state_t){.w=width,.h=height,.cat=cat<PET_CAT_COUNT?cat:PET_CAT_BIUBIU};
}
void pet_render_set_cat(uint8_t cat,uint32_t now) {
    if(cat>=PET_CAT_COUNT || s.cat==cat) return;
    s.prev=s.cat; s.cat=cat; s.switching=true; s.transition=now; s.activity=now;
    s.emotion=0; s.have_key=false; s.have_click=false; s.arm_on[0]=s.arm_on[1]=false;
}
static void key_position(uint8_t vk,int16_t *x,int16_t *y) {
    // Match the cat-facing 65% keyboard in the desktop pose.
    static const char *rows[]={"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM"};
    for (int i=0;i<4;i++) {
        const char *p=vk?strchr(rows[i],vk):NULL;
        if(p) { *x=(int16_t)(561-i*13-36*(int)(p-rows[i])); *y=(int16_t)(535-23*i); return; }
    }
    *x=379; *y=448;
    if(vk==0x0d){*x=136;*y=484;}
    else if(vk==0x08){*x=129;*y=527;}
    else if(vk==0x1b){*x=606;*y=537;}
    else if(vk>=0x25&&vk<=0x28){*x=(int16_t)(197-(vk-0x25)*26);*y=463;}
    else if(vk!=0x20){*x=555;*y=452;}
}
void pet_render_key(uint8_t vk,const char *label,bool down,uint32_t now) {
    if(!down) {
        for(int i=0;i<2;i++) if(s.vk[i]==vk && s.arm_on[i]) {
            uint32_t t=now-s.key_at[i];
            s.hold[i]=t>600?600:t<85?85:t;
        }
        return;
    }
    int16_t x,y; key_position(vk,&x,&y);
    int hand=x>=325;
    if(s.have_mouse && now-s.move_at<300) hand=1;
    s.hand=(uint8_t)hand; s.kx[hand]=x; s.ky[hand]=y;
    s.arm_on[hand]=true;
    s.key_at[hand]=s.key_time=s.activity=now;
    s.vk[hand]=vk; s.hold[hand]=600; s.have_key=true;
    if(s.emotion==6) s.emotion=0;
    size_t i=0;
    if(label) for(; i<sizeof(s.label)-1 && label[i];i++) s.label[i]=label[i];
    if(!i) s.label[i++]=(vk>=32&&vk<=90)?(char)vk:'?';
    s.label[i]=0;
}
void pet_render_mouse(uint16_t x,uint16_t y,uint8_t buttons,uint32_t now) {
    if(buttons & ~s.buttons) {
        s.click=buttons & ~s.buttons;
        s.click_at=now; s.have_click=true;
    }
    float mx=x/32767.5f-1, my=y/32767.5f-1;
    if(!s.have_mouse || mx!=s.mx || my!=s.my || s.buttons!=buttons) {
        if(!s.have_mouse || now-s.move_at>1550) s.move_start=now;
        s.move_at=s.activity=now; s.have_mouse=true;
        if(s.emotion==6) s.emotion=0;
    }
    s.mx=mx; s.my=my; s.buttons=buttons;
}
void pet_render_emote(uint8_t emotion,uint32_t now) {
    if(emotion>6) return;
    s.emotion=emotion; s.emotion_at=s.activity=now;
}

static const struct {
    unsigned fur,paw,iris_top,iris_bottom,pupil;
    int pupil_w,pupil_h,eye_y,eye_w,eye_h;
} coat[]={
    {0xbc5d30,0x7d391f,0x456428,0xcaea6a,0x21150f,13,19,136,32,25},
    {0xfff9ee,0xfff9ee,0x64502d,0xd7bc65,0x211b15,15,18,132,28,23},
    {0x8191ab,0xfffaf1,0x814609,0xffe899,0x152032,21,25,139,32,31},
    {0x717e93,0x697587,0x944307,0xffba4a,0x17131b,23,24,139,32,31},
    {0x191a1e,0x1d1e24,0xc0db31,0xdafb42,0x0b0c10,13,21,138,32,31},
    {0x909195,0xfaf8f3,0x46584d,0xbbc487,0x12141b,13,18,133,29,24}
};
_Static_assert(sizeof coat / sizeof coat[0] == PET_CAT_COUNT,"Missing cat palette");
typedef struct { int x,y,cat,look; float scale; } pose_t;
static void sprite(const uint16_t *src,int w,int h,int x,int y,float scale,const pose_t *p,int tail) {
    if(scale<.01f) return;
    int width=rnd(w*scale),height=rnd(h*scale),step=rnd(65536.f/scale);
    for(int j=max_i(0,-y);j<min_i(height,canvas.h-y);j++) {
        int row=min_i(h-1,(j*step)>>16);
        const uint16_t *sp=src+row*w;
        int left=x;
        // The neck hinge gently follows the gaze while the belly stays put.
        if(p) left+=p->look*min_i(96,max_i(0,296-row))/96;
        int start=max_i(0,-left),end=min_i(width,canvas.w-left);
        int hinge=rnd(349*scale);
        int normal=p?min_i(end,hinge):end;
        for(int i=start;i<normal;i++){
            uint16_t px=sp[min_i(w-1,(i*step)>>16)];
            if(px) *pixel(i+left,j+y)=px;
        }
        // Shear the free end around its attachment. Draw columns together
        // so the transparent outline has no holes during a tail flick.
        if(p && row>=220) {
            for(int i=max_i(start,hinge);i<end;i++){
                uint16_t px=sp[min_i(w-1,(i*step)>>16)];
                int yy=y+j+tail*(i-hinge)/max_i(1,width-hinge);
                if(px && (unsigned)yy<(unsigned)canvas.h) *pixel(i+left,yy)=px;
            }
        }
    }
}
static void eye(pose_t p,int side,float gaze_x,float gaze_y,float openness,int mood,float t) {
    const int cat=p.cat;
    const float k=p.scale;
    int x=p.x+p.look+side*rnd((cat==PET_CAT_PAOPAO?51:50)*k), y=p.y+rnd((coat[cat].eye_y+12)*k);
    int w=rnd(coat[cat].eye_w*k), h=rnd(coat[cat].eye_h*k*openness);
    uint16_t ink=rgb(cat==PET_CAT_BIUBIU?0xabc952:cat==PET_CAT_PAOPAO?0x24242b:0x382630);
    int stroke=max_i(1,rnd(2*k));
    if(mood==5){
        int xx=x,yy=y;
        for(int j=1;j<=44;j++) {
            float a=j*.34f+t*.006f;
            int nx=x+rnd(w*j*.021f*cosf(a)), ny=y+rnd(w*j*.021f*sinf(a));
            line(xx,yy,nx,ny,stroke,ink);xx=nx;yy=ny;
        }
        return;
    }
    if(h<3||mood==1||mood==4||mood==6){
        int bend=rnd(k*(mood==6?-8:10));
        for(int i=-w;i<=w;i++) disc(x+i,y+bend*i*i/(w*w+1),stroke,ink);
        return;
    }
    int pw=max_i(2,rnd(coat[cat].pupil_w*k)),ph=max_i(2,rnd(coat[cat].pupil_h*k));
    int dx=rnd((w-pw)*.79f*gaze_x),dy=rnd(k*6*gaze_y);
    uint16_t pupil=rgb(coat[cat].pupil),a=rgb(coat[cat].iris_top),b=rgb(coat[cat].iris_bottom);
    for(int j=-h-4;j<=h+4;j++) {
        int yy=y+j;
        if((unsigned)yy>=(unsigned)canvas.h) continue;
        for(int i=-w;i<=w;i++){
            int xx=x+i;
            if((unsigned)xx>=(unsigned)canvas.w) continue;
            int v=j+side*i/7;
            int r2=i*i*h*h+v*v*w*w;
            if(r2>w*w*h*h) continue;
            if(mood==2 && j<-h/3-side*i/2) continue;
            int px=i-dx,py=j-dy;
            bool dark=(px*px*ph*ph+py*py*pw*pw<=pw*pw*ph*ph);
            uint16_t c=dark?pupil:mix(a,b,16+v*15/h);
            if(cat==PET_CAT_PAOPAO && r2>(w-2)*(w-2)*h*h) c=mix(c,ink,26);
            else if(!dark && r2>(w-1)*(w-1)*h*h) c=mix(c,ink,9);
            if(cat!=4 && dark) {
                int gl=px+pw/2,gt=py+ph/2;
                if(gl*gl+gt*gt<=max_i(2,w*w/(cat==PET_CAT_PAOPAO?43:25)) ||
                   (cat==2 && (px-pw/3)*(px-pw/3)+(py-ph/3)*(py-ph/3)<w*w/87)) c=0xffff;
            }
            *pixel(xx,yy)=c;
        }
    }
    if(mood==2) line(x-side*w,y-h/3+w/2,x+side*w,y-h/3-w/2,stroke,ink);
}
static void sparkle(int x,int y,int r,uint16_t c) {
    for(int i=-r;i<=r;i++){
        int dx=r-(i<0?-i:i);
        int w=dx*dx/(3*r+1);
        span(x-w,y+i,x+w+1,c);
    }
}
static void actor(pose_t p,int mood,float gx,float gy,uint32_t now) {
    float k=p.scale;
    float t=(float)(now%100000);
    int phase=(int)((now+852*p.cat)%3970);
    float open=sat(fabsf(phase-1270.f)/96.f);
    if(mood==2) open=.78f;
    if(mood==6) p.y+=rnd(k*9);
    sprite(atlas+CAT_W*CAT_H*p.cat,CAT_W,CAT_H,p.x-rnd(189*k),p.y,k,&p,
           rnd((21*sinf(t*.003f)+8*sinf(t*.006f))*k));
    for(int side=-1;side<=1;side+=2) eye(p,side,gx,gy,open,mood,t);
    int x=p.x+p.look,y=p.y+rnd(187*k);
    if(mood==3||mood==4||mood==1) {
        for(int i=-1;i<=1;i+=2)
            oval(x+rnd(i*81*k),y,rnd(16*k),rnd(6*k),rgb(0xff9f9b),rgb(0xf58383));
        if(mood==3) oval(x,y+3,rnd(12*k),rnd(9*k),rgb(0xff969c),rgb(0xad4f55));
        else {
            int yy=p.y-rnd((2+sinf(t*.008f)*8)*k);
            int xx=x+rnd(116*k),r=rnd(10*k);
            uint16_t red=rgb(0xe85561);
            disc(xx-r,yy,r,red);disc(xx+r,yy,r,red);
            for(int i=0;i<r*2;i++) span(xx-r*2+i,yy+i,xx+2*r-i+1,red);
        }
    }
    if(mood==2) {
        uint16_t c=rgb(0xdd4c39); int ax=x+rnd(128*k),ay=p.y+rnd(22*k),r=rnd(14*k);
        for(int i=-1;i<=1;i+=2) for(int j=-1;j<=1;j+=2){
            line(ax+i*r,ay+j*3,ax+i*5,ay+j*5,1,c);
            line(ax+i*5,ay+j*5,ax+i*3,ay+j*r,1,c);
        }
        oval(x,y+6,rnd(10*k),rnd(8*k),rgb(0x532c30),rgb(0xe47377));
    }
    if(mood==5) for(int i=0;i<3;i++) {
        float a=t*.005f+i*2.0944f;
        sparkle(x+rnd(130*k*cosf(a)),p.y+rnd(15*k*sinf(a)),8,rgb(0xe59425));
    }
    if(mood==6) text(x+rnd(98*k),p.y+rnd(35*k+8*sinf(t*.003f)),"Zz",2,rgb(0x72618a));
}
// Project onto the moving shoulder-to-wrist axis. Keep the bands attached
// to the forearm and feather its root into the underlying silver shoulder.
static void tabby_arm(int sx,int sy,int x,int y,float k,int side,uint16_t fur,uint16_t paw) {
    float dx=x-sx,dy=y-sy,len=fmaxf(1,sqrtf(dx*dx+dy*dy));
    float tx=dx/len,ty=dy/len,inv=1/len;
    int pad=rnd(46*k);
    int left=max_i(0,min_i(x,sx)-pad),right=min_i(canvas.w,max_i(x,sx)+pad);
    int top=max_i(0,min_i(y,sy)-pad),bottom=min_i(canvas.h,max_i(y,sy)+pad);
    for(int j=top;j<bottom;j++) for(int i=left;i<right;i++) {
        float u=((i-sx)*tx+(j-sy)*ty)*inv;
        if(u<-.11f || u>1) continue;
        float t=sat(u),r=(33-12*t)*k;
        float across=(i-sx)*ty-(j-sy)*tx-side*32*k*t*(1-t);
        if(fabsf(across)>r) continue;
        float q=across/r;
        float a=t+.042f*q*q+.024f*side*q;
        float band=fminf(fabsf(a-.27f),fminf(fabsf(a-.58f),fabsf(a-.83f)));
        int stripe=rnd((a<.43f?24:28)*smooth((.082f-band)/.064f));
        uint16_t color=mix(fur,rgb(0x2b2c33),stripe);
        color=mix(color,rgb(0x595b62),rnd(25*smooth((.27f-t)/.11f)));
        color=mix(color,paw,rnd(32*smooth((a-.85f)/.068f)));
        color=mix(color,0,rnd(5*q*q));
        color=mix(color,0xffff,rnd(2*(1-q*q)));
        float opacity=smooth((u+.10f-.12f*q*q)/.28f)*sat(r-fabsf(across));
        uint16_t *d=pixel(i,j);
        *d=mix(*d,color,rnd(32*opacity));
    }
}
// A sweeping forearm follows an arc from the shoulder to the contact point.
static void arm(pose_t p,int side,int x,int y,float reach,int press) {
    int c=p.cat;
    float k=p.scale;
    bool tabby=c==PET_CAT_PAOPAO;
    int start_x=p.x+rnd(side*79*k),start_y=p.y+rnd((tabby?315-12*reach:337)*k);
    float elbow_x=start_x+side*9*k,elbow_y=start_y+61*k;
    uint16_t fur=rgb(coat[c].fur),light=mix(fur,0xffff,c==4?1:2),shade=mix(fur,0,4);
    uint16_t paw=rgb(coat[c].paw);
    int n=max_i(12,max_i(abs(x-start_x),abs(y-start_y))/3);
    if(tabby) tabby_arm(start_x,start_y,x,y,k,side,fur,paw);
    else for(int i=0;i<=n;i++) {
        float u=(float)i/n,v=1-u;
        int xx=rnd(start_x*v*v+2*u*v*elbow_x+x*u*u);
        int yy=rnd(start_y*v*v+2*u*v*elbow_y+y*u*u);
        int r=max_i(2,rnd(k*(31-10*u)));
        uint16_t a=mix(light,fur,rnd(u*22)),b=mix(fur,shade,rnd(32*u));
        oval(xx,yy,r,max_i(1,r*2/3),a,b);
    }
    int wp=max_i(2,rnd((31+reach*3)*k)),hp=max_i(2,rnd(((tabby?16:13)+11*reach-press*3)*k));
    oval(x,y+hp/3,wp,hp,mix(paw,0,4),mix(paw,0,8));
    oval(x,y,wp,hp,mix(paw,0xffff,3),paw);
    if(reach>.35f||tabby) for(int i=-1;i<=1;i+=2) {
        line(x+i*wp/3,y+hp/2,x+i*wp/3,y+hp,1,mix(paw,0,5));
    }
}
static void rest_arms(pose_t p,int bounce,int reach) {
    for(int i=-1;i<=1;i+=2) {
        int x=p.x+rnd(i*54*p.scale),y=p.y+rnd(431*p.scale)+i*bounce;
        if(i<0){ x-=reach; y-=reach/2; }
        arm(p,i,x,y,reach?.5f:0,0);
    }
}

static void bubble(int x,int y,const char *label,int px) {
    int w=(int)strlen(label)*6*px+16,h=7*px+14;
    x=max_i(w/2+3,min_i(canvas.w-w/2-3,x));
    int left=x-w/2;
    uint16_t ink=rgb(0x342b38);
    round_box(left-2,y-h-2,w+4,h+6,10,ink);
    for(int i=0;i<10;i++) span(x-10+i,y+i,x+11-i,ink);
    round_box(left,y-h,w,h,8,rgb(0xfffcf6));
    for(int i=-1;i<6;i++) span(x-6+i,y+i,x+7-i,rgb(0xfffcf6));
    text(x-(w-16-px)/2,y-h+7,label,px,ink);
}
static void render_scene(pet_canvas_t target,uint32_t now,bool prism) {
    if(!target.origin||target.w<32||target.h<64) return;
    canvas=target;
    // Include the mouse at full left travel (-17 px in the source artwork).
    const float k=prism ? canvas.w/700.f : fminf(canvas.w/682.f,(canvas.h-32)/660.f);
    const int left=canvas.w/2-rnd(330*k);
    const int margin=prism ? 0 : 32;
    const int top=margin+(canvas.h-margin-rnd(610*k))/2;
    int base_x=left+rnd(309*k), base_y=top+rnd(438*k);
    uint32_t idle=now-s.activity,age=now-s.transition;
    float t=(float)(now%100000);
    if(age>=5000) s.switching=false;
    if(s.emotion && s.emotion!=6 && now-s.emotion_at>2300) s.emotion=0;
    int mood=s.emotion?s.emotion:idle>60000?6:0;
    float mouse_amt=s.have_mouse?(s.buttons?1:1-smooth(((float)(now-s.move_at)-1050)/500)):0;
    float gx=s.mx*mouse_amt, gy=s.my*mouse_amt;
    int mx=left+rnd((45+18*gx)*k),my=top+rnd((459+20*gy)*k);
    if(!prism) {
        int floor_y=top+rnd(387*k);
        for(int y=0;y<canvas.h;y++)
            span(0,y,canvas.w,y<floor_y?0xffbd:rgb(0xf1d1b4));
        span(0,floor_y,canvas.w,rgb(0xdab699));
    }
    int mx_press=(s.have_click&&now-s.click_at<165)||s.buttons;
    float idle_sway=sinf(t*.003f);
    int dy=rnd(k*(mood==6?6:3)*idle_sway);
    pose_t p={base_x,top+dy,s.cat,rnd(gx*12*k),k};
    if(s.switching) {
        float a=age*.001f;
        float slide=smooth(a/.72f),exit=smooth((a-1.95f)/1.28f),sit=smooth((a-2.65f)/1.67f);
        float oldsize=1-.31f*slide, newsize=.69f+.31f*sit;
        float contact=sat(1.f-fabsf(a-.77f)/.22f);
        float jump=sinf(sat((a-.72f)/.47f)*3.141593f);
        float walk=sinf(a*20);
        // Move the pair together, preserving their contact while keeping
        // the incoming cat's tail inside the square once both are seated.
        int centre=base_x-(prism ? rnd(44*slide*(1-sit)*k) : 0);
        pose_t old={centre-rnd((145*slide+410*exit)*k),
            base_y-rnd((438*oldsize+48*jump+fabsf(walk)*16*exit)*k),
            s.prev,rnd(10*k),k*oldsize};
        pose_t next={centre+rnd((535-361*slide-174*sit)*k),
            base_y-rnd((438*newsize+fabsf(walk)*12*(1-slide+4*sit*(1-sit)))*k),
            s.cat,-rnd(10*k*(1-sit)),k*newsize};
        if(exit<1) {
            if(!prism) oval(old.x,base_y,rnd(old.scale*157),10,rgb(0xcd9e85),rgb(0xdfb798));
            actor(old,(a>.75f&&a<2.6f)?2:0,1,.12f,now);
            rest_arms(old,rnd(13*walk*k*exit),0);
        }
        if(!prism) oval(next.x,base_y,rnd(next.scale*157),10,rgb(0xcd9e85),rgb(0xdfb798));
        actor(next,(a>.95f&&a<2.33f)?2:(a>4.24f&&a<4.64f)?1:0,sit-1,0,now);
        rest_arms(next,rnd(14*walk*k*(1-slide+4*sit*(1-sit))),rnd(98*contact*k));
        if(contact>.35f) sparkle(centre+rnd(55*k),base_y-rnd(91*k),rnd(20*k*contact),rgb(0xffd849));
    } else {
        if(!prism) oval(base_x,base_y,rnd(175*k),rnd(19*k),rgb(0xcd9e85),rgb(0xdfb798));
        actor(p,mood,gx,gy,now);
    }
    if(!prism) oval(left+rnd(356*k),top+rnd(532*k),rnd(298*k),rnd(54*k),rgb(0xdaac8c),rgb(0xe9be9e));
    sprite(atlas+KEYBOARD,660,172,left,top+rnd(425*k),k,NULL,0);
    sprite(atlas+MOUSE,88,68,mx-rnd(44*k),my-rnd(33*k)+mx_press*2,k,NULL,0);
    if(s.switching) return;
    uint32_t key_age=now-s.key_time;
    int key_x=left+rnd(s.kx[s.hand]*k),key_y=top+rnd(s.ky[s.hand]*k);
    if(s.have_key && key_age<250)
        round_box(key_x-rnd(15*k),key_y-rnd(11*k),rnd(31*k),rnd(23*k),4,rgb(0xffb835));
    for(int i=0;i<=1;i++) {
        float elapsed=(float)(now-s.key_at[i]);
        float hit=s.arm_on[i]?smooth((elapsed+25)/84)*(1-smooth((elapsed-s.hold[i])/167)):0;
        int rx=base_x+rnd((i?53:-53)*k), ry=base_y-rnd(8*k)+dy;
        int x=rx+rnd((left+rnd(s.kx[i]*k)-rx)*hit);
        int y=ry+rnd((top+rnd(s.ky[i]*k)-ry)*hit);
        float reach=hit;
        if(!i && s.have_mouse) {
            float m=smooth((float)(now-s.move_start)/145.f);
            if(now-s.move_at<145 && s.buttons) m=1;
            // Keep tracking continuous motion even as samples arrive.
            m=mouse_amt*m*(1-hit);
            x+=rnd((mx+5-x)*m); y+=rnd((my+mx_press*4-y)*m);
            reach=fmaxf(hit,m);
        }
        arm(p,i?1:-1,x,y,reach,(hit>.82f)||(!i&&mx_press));
    }
    if(prism) return;
    if(s.have_key && key_age<655){
        int raise=rnd(smooth((float)key_age/655)*18*k);
        bubble(key_x,key_y-rnd(35*k)-raise,s.label,strlen(s.label)<=3?3:2);
    }
    if(s.have_click && now-s.click_at<440)
        bubble(mx,my-rnd(42*k),(s.click&1)?"L":(s.click&2)?"R":"M",2);
}
void pet_render_frame(uint16_t *pixels,uint32_t now) {
    render_scene(panel(pixels),now,false);
}
void pet_render_prism(pet_canvas_t target,uint32_t now) {
    render_scene(target,now,true);
}
