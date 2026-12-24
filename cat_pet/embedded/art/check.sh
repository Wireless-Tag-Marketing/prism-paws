#!/usr/bin/env bash
# x86_64 Linux / WSL host renderer. Run from any directory.
set -euo pipefail
# Use the host assembler and linker even in an activated ESP-IDF shell.
export PATH="/usr/bin:/bin:$PATH"
cd "$(dirname "$0")"
src="$(realpath ../firmware/components/pet_render)"
app="$(realpath ../firmware/main)"
mkdir -p .check
(
    cd .check
    cp "$src/pet_atlas.bin" .
    ld -r -b binary pet_atlas.bin -o atlas.o
    gcc -std=c11 -O1 -Wall -Wextra -Werror -fno-omit-frame-pointer \
        -fsanitize=address,undefined -fno-sanitize-recover=all -Wl,-z,noexecstack \
        -I"$src/include" -I"$app" "$src/pet_render.c" "$app/prism_render.c" \
        ../check.c atlas.o -lm -o check
    ./check
)
