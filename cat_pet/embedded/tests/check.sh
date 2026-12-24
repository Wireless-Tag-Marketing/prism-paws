#!/usr/bin/env bash
set -euo pipefail
if (( $# > 1 )) || [[ $# == 1 && $1 != --host-only ]]; then
    echo "Usage: bash tests/check.sh [--host-only]" >&2
    exit 2
fi
# EIM puts its cross-assembler before the native GCC tools.
export PATH="/usr/bin:/bin:$PATH"
cd "$(dirname "$0")/.."
tmp=$(mktemp -d)
trap 'rm -rf -- "$tmp"' EXIT
gcc -std=c11 -O1 -Wall -Wextra -Werror -fsanitize=address,undefined -no-pie \
  -Ifirmware/main tests/protocol.c firmware/main/packet.c -o "$tmp/protocol"
"$tmp/protocol"
gcc -std=c11 -O1 -Wall -Wextra -Werror -fsanitize=address,undefined -no-pie \
  -Ifirmware/main tests/stream_state.c firmware/main/stream_state.c -o "$tmp/stream"
"$tmp/stream"
gcc -std=c11 -O1 -Wall -Wextra -Werror -fsanitize=address,undefined -no-pie \
  -Ifirmware/main -Ifirmware/components/pet_render/include tests/offline.c -lm -o "$tmp/offline"
"$tmp/offline"
mkdir "$tmp/freertos"
touch "$tmp"/{esp_log,esp_timer,nvs,nvs_flash,freertos/FreeRTOS,freertos/semphr}.h
gcc -std=c11 -O1 -Wall -Wextra -Werror -fsanitize=address,undefined -no-pie \
  -Ifirmware/main -I"$tmp" tests/view_state.c -o "$tmp/view"
"$tmp/view"
bash art/check.sh
if [[ $# == 1 ]]; then
    echo 'Host tests passed.'
    exit 0
fi
(cd dist/c61 && sha256sum -c SHA256SUMS)
(cd dist/p4 && sha256sum -c SHA256SUMS)
if [[ -f dist/windows/SHA256SUMS ]]; then
    (cd dist/windows && sha256sum -c SHA256SUMS)
fi
cmp firmware/main/pair/pairing.txt dist/windows/runtime/pairing.txt
echo 'Pairing package matches the firmware build.'
