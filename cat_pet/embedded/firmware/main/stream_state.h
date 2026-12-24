#pragma once
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

enum { PET_STREAM_TIMEOUT_US = 2500000 };
typedef enum { PET_OFFLINE=0, PET_USB, PET_WIFI, PET_PAUSED } pet_source_t;

// Protected by the link mutex. The readers can supersede an in-flight JPEG
// without waiting on the decoder or touching its buffer.
typedef struct {
    pet_source_t owner;
    bool paused, prism;
    uint32_t generation;
    int64_t received, good_until;
    size_t pending;
} pet_stream_t;

typedef struct {
    uint32_t generation;
    int64_t received;
    size_t bytes;
} pet_decode_job_t;

bool pet_stream_offer(pet_stream_t *s, pet_source_t source, size_t bytes, bool prism, int64_t now);
void pet_stream_release(pet_stream_t *s, pet_source_t source);
pet_decode_job_t pet_stream_take(pet_stream_t *s, bool test_pattern, int64_t now);
bool pet_stream_commit(pet_stream_t *s, pet_decode_job_t job, int64_t now);
pet_source_t pet_stream_mode(const pet_stream_t *s, int64_t now);
