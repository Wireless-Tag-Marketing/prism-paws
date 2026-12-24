#!/usr/bin/env bash
# Create a device identity locally. A rebuild preserves the existing pairing.
set -euo pipefail
umask 077
root=$(cd "$(dirname "$0")/.." && pwd)
keys="$root/firmware/main/pair"
mkdir -p "$keys"
cd "$keys"
if [[ ! -e server.key && ! -e server.pem && ! -e token.bin ]]; then
    openssl req -new -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 \
        -days 3650 -nodes -sha256 -subj '/CN=cat-pet' -addext 'subjectAltName=DNS:cat-pet' \
        -addext 'basicConstraints=critical,CA:FALSE' -keyout server.key -out server.pem
    openssl rand -out token.bin 32
fi
test -s server.pem && test -s server.key && [[ $(wc -c <token.bin) == 32 ]] || { echo "Incomplete pairing files"; exit 1; }
cmp <(openssl x509 -in server.pem -pubkey -noout) <(openssl pkey -in server.key -pubout)
{ openssl x509 -in server.pem -outform DER | sha256sum | cut -d' ' -f1
  od -An -v -tx1 token.bin | tr -d ' \n'; echo
} > pairing.txt
