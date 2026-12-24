#include "stream_state.h"

static bool active(const pet_stream_t *s, int64_t now)
{
    return s->owner != PET_OFFLINE && now - s->received < PET_STREAM_TIMEOUT_US;
}

bool pet_stream_offer(pet_stream_t *s, pet_source_t source, size_t bytes, bool prism, int64_t now)
{
    if (source == PET_WIFI && s->owner == PET_USB && active(s, now)) return false;
    // A pause invalidates the old picture even if a resume arrives before
    // the next poll. Newer JPEGs from the same stream may queue during DMA.
    if (!bytes || source != s->owner || prism != s->prism || !active(s, now)) {
        ++s->generation;
        s->good_until = 0;
    }
    s->owner = source;
    s->received = now;
    s->pending = bytes;
    s->paused = !bytes;
    s->prism = prism;
    return true;
}

void pet_stream_release(pet_stream_t *s, pet_source_t source)
{
    if (s->owner == source) *s = (pet_stream_t){.generation = s->generation + 1};
}

pet_decode_job_t pet_stream_take(pet_stream_t *s, bool test_pattern, int64_t now)
{
    pet_decode_job_t job = {0};
    if (test_pattern) {
        // The calibration plate has replaced the last good picture.
        s->good_until = 0;
    } else if (active(s, now) && s->pending) {
        job = (pet_decode_job_t){s->generation, s->received, s->pending};
    }
    s->pending = 0;
    return job;
}

bool pet_stream_commit(pet_stream_t *s, pet_decode_job_t job, int64_t now)
{
    if (!job.bytes || job.generation != s->generation ||
        now - job.received >= PET_STREAM_TIMEOUT_US) return false;
    s->good_until = job.received + PET_STREAM_TIMEOUT_US;
    return true;
}

pet_source_t pet_stream_mode(const pet_stream_t *s, int64_t now)
{
    if (!active(s, now)) return PET_OFFLINE;
    if (s->paused) return PET_PAUSED;
    return now < s->good_until ? s->owner : PET_OFFLINE;
}
