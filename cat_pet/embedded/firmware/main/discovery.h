#pragma once
#include <stdint.h>

// Both arguments point to static storage owned by the link task.
void discovery_start(const uint8_t token[32], const uint8_t device_id[6]);
