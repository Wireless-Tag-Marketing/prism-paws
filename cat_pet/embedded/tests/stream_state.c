// Exercise the exact state used around hardware JPEG decode. An omitted
// commit models a failed decode. All times are monotonic microseconds.
#include "stream_state.h"
#include <assert.h>
#include <stdio.h>

static void display(pet_stream_t *s, pet_source_t src, int64_t now)
{
    assert(pet_stream_offer(s,src,42,false,now));
    pet_decode_job_t job=pet_stream_take(s,false,now);
    assert(job.bytes==42 && pet_stream_commit(s,job,now));
    assert(pet_stream_mode(s,now)==src);
}

static void change_source(void)
{
    pet_stream_t s={0};
    assert(pet_stream_mode(&s,0)==PET_OFFLINE);
    display(&s,PET_WIFI,0);
    assert(pet_stream_offer(&s,PET_WIFI,11,false,1));
    pet_decode_job_t old=pet_stream_take(&s,false,1);
    assert(pet_stream_offer(&s,PET_USB,22,false,2));
    assert(!pet_stream_commit(&s,old,3));
    assert(!pet_stream_offer(&s,PET_WIFI,0,false,3));
    pet_stream_release(&s,PET_WIFI);
    assert(pet_stream_take(&s,false,4).bytes==22);
    // Failed first USB frame cannot inherit Wi-Fi's last good picture.
    assert(pet_stream_mode(&s,4)==PET_OFFLINE);
    display(&s,PET_USB,5);
    assert(!pet_stream_offer(&s,PET_WIFI,33,false,6));
    pet_stream_release(&s,PET_USB);
    assert(pet_stream_mode(&s,6)==PET_OFFLINE);
    display(&s,PET_WIFI,7);
    pet_stream_release(&s,PET_USB);
    assert(pet_stream_mode(&s,7)==PET_WIFI);
    assert(pet_stream_offer(&s,PET_WIFI,44,false,8));
    old=pet_stream_take(&s,false,8);
    assert(pet_stream_offer(&s,PET_WIFI,55,false,9));
    pet_stream_release(&s,PET_WIFI);
    assert(!pet_stream_take(&s,false,10).bytes);
    assert(pet_stream_offer(&s,PET_WIFI,66,false,10));
    assert(!pet_stream_commit(&s,old,11)); // same transport, new connection
    assert(pet_stream_mode(&s,11)==PET_OFFLINE);
}

static void pause_and_calibrate(void)
{
    pet_stream_t s={0};
    display(&s,PET_USB,1);
    assert(pet_stream_offer(&s,PET_USB,12,false,2));
    pet_decode_job_t old=pet_stream_take(&s,false,2);
    assert(pet_stream_offer(&s,PET_USB,0,false,3));
    assert(pet_stream_mode(&s,3)==PET_PAUSED);
    assert(!pet_stream_offer(&s,PET_WIFI,24,false,4));
    assert(!pet_stream_commit(&s,old,4));
    assert(pet_stream_mode(&s,4)==PET_PAUSED);
    display(&s,PET_USB,5);
    assert(pet_stream_offer(&s,PET_USB,0,false,6));
    assert(pet_stream_offer(&s,PET_USB,36,false,7));
    // Pause and resume coalesced before a poll. Resume decoding fails.
    assert(pet_stream_take(&s,false,7).bytes==36);
    assert(pet_stream_mode(&s,7)==PET_OFFLINE);
    display(&s,PET_USB,8);
    assert(pet_stream_offer(&s,PET_USB,48,false,9));
    old=pet_stream_take(&s,false,9);
    assert(pet_stream_offer(&s,PET_USB,60,true,10));
    assert(!pet_stream_commit(&s,old,10)); // switched to prism
    assert(!pet_stream_take(&s,true,11).bytes);
    assert(!pet_stream_take(&s,false,12).bytes); // no replay on cancel
    assert(pet_stream_mode(&s,12)==PET_OFFLINE);
    display(&s,PET_USB,13);
    assert(!pet_stream_take(&s,true,14).bytes);
    assert(pet_stream_mode(&s,14)==PET_OFFLINE);
}

static void age_and_backlog(void)
{
    const int64_t t=PET_STREAM_TIMEOUT_US;
    pet_stream_t s={0};
    assert(pet_stream_offer(&s,PET_USB,12,false,0));
    assert(!pet_stream_take(&s,false,t).bytes); // stale queue
    display(&s,PET_USB,t);
    assert(!pet_stream_offer(&s,PET_WIFI,12,false,2*t-1));
    assert(pet_stream_offer(&s,PET_WIFI,12,false,2*t));
    pet_decode_job_t old=pet_stream_take(&s,false,2*t);
    assert(pet_stream_offer(&s,PET_WIFI,24,false,2*t+1));
    assert(!pet_stream_commit(&s,old,3*t)); // expires in flight
    assert(pet_stream_mode(&s,3*t)==PET_OFFLINE);
    display(&s,PET_WIFI,3*t);
    assert(pet_stream_offer(&s,PET_WIFI,36,false,3*t+1));
    assert(pet_stream_take(&s,false,3*t+1).bytes==36); // fails
    assert(pet_stream_mode(&s,4*t-1)==PET_WIFI);
    assert(pet_stream_mode(&s,4*t)==PET_OFFLINE);
    assert(pet_stream_offer(&s,PET_WIFI,48,false,4*t));
    old=pet_stream_take(&s,false,4*t);
    assert(pet_stream_offer(&s,PET_WIFI,60,false,4*t+1));
    assert(pet_stream_offer(&s,PET_WIFI,72,false,4*t+2));
    assert(pet_stream_commit(&s,old,4*t+3)); // slow decoder still progresses
    assert(pet_stream_take(&s,false,4*t+4).bytes==72);
    assert(!pet_stream_take(&s,false,4*t+5).bytes);
    assert(pet_stream_offer(&s,PET_USB,0,false,4*t+6));
    assert(pet_stream_mode(&s,5*t+6)==PET_OFFLINE);
}

int main(void)
{
    change_source();
    pause_and_calibrate();
    age_and_backlog();
    puts("Source switching, pause, disconnect, calibration and frame expiry passed.");
}
