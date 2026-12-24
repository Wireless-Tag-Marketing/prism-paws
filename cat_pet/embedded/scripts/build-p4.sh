#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd -P)
work=${1:-"$HOME/work/cat-pet-tools/prismpaws-p4"}
dest="$root/dist/p4"
app=PrismPaws_Firmware.bin
[[ $(idf.py --version) == 'ESP-IDF v6.1' ]] || { echo 'Activate ESP-IDF v6.1 first'; exit 1; }
bash "$root/scripts/pair.sh"
mkdir -p "$work" "$dest"
work=$(realpath "$work")
[[ "$work/" != "$root/firmware/"* ]] || { echo "Build outside firmware/"; exit 1; }
rsync -rt --exclude=managed_components --exclude=build --exclude=sdkconfig --exclude=sdkconfig.old "$root/firmware/" "$work/"
cd "$work"
export IDF_TARGET=esp32p4
idf.py -B build build 2>&1 | tee build.log
for kv in IDF_TARGET='"esp32p4"' ESP32P4_REV_MIN_FULL=301 SPIRAM_SPEED_200M=y \
  CACHE_L2_CACHE_LINE_SIZE=64 ESPTOOLPY_FLASHSIZE_16MB=y TINYUSB_CDC_ENABLED=y \
  TINYUSB_DESC_MANUFACTURER_STRING='"PrismPaws"' TINYUSB_DESC_PRODUCT_STRING='"PrismPaws Firmware"' \
  ESP_WIFI_REMOTE_ENABLED=y SLAVE_IDF_TARGET_ESP32C61=y ESP_HOSTED_SDIO_SLOT=1 \
  ESP_HOSTED_SDIO_GPIO_RESET_SLAVE=52 ESP_HOSTED_SDIO_BUS_WIDTH=4 \
  ESP_HOSTED_SDIO_PIN_CMD=19 ESP_HOSTED_SDIO_PIN_CLK=18; do
    grep -Fxq "CONFIG_$kv" sdkconfig || { echo "Wrong effective setting $kv"; exit 1; }
done
mkdir -p "$dest/bootloader" "$dest/partition_table"
cp build/bootloader/bootloader.bin "$dest/bootloader/"
cp build/partition_table/partition-table.bin "$dest/partition_table/"
cp build/{flash_args,flasher_args.json} "build/$app" "$dest/"
cp components/pet_display/LICENSE.WT_BSP "$dest/"
cp "$root/art/KuroCat-LICENSE" "$dest/"
mkdir -p "$root/dist/windows/runtime"
cp main/pair/pairing.txt "$root/dist/windows/runtime/"
cd "$dest"
python -m esptool --chip esp32p4 merge-bin --output p4-merged.bin @flash_args
python - "$work" "$(idf.py --version)" "$app" <<'PY'
from pathlib import Path
import json,sys,hashlib,yaml
work=Path(sys.argv[1])
merged=Path("p4-merged.bin").read_bytes()
flash=json.loads(Path("flasher_args.json").read_text())
for addr, path in flash['flash_files'].items():
    off=int(addr,0)
    data=Path(path).read_bytes()
    if not data or data != merged[off:off+len(data)]:
        raise SystemExit("Merged image mismatch: "+path)
desc=json.loads((work/'build/project_description.json').read_text())
app=sys.argv[3]
if desc['project_name']+'.bin' != app or flash['flash_files'].get('0x10000') != app:
    raise SystemExit('Unexpected P4 application name or offset')
deps=yaml.safe_load((work/'dependencies.lock').read_text())['dependencies']
meta=dict(name='PrismPaws Firmware',project=desc['project_name'],application=app,
          target=desc['target'],idf=sys.argv[2],board='WT9932P4C61-TINY',
          panel='ST7102 480x640',flash=flash['flash_settings'],merged_offset='0x0',
          dependencies={key:value['version'] for key,value in deps.items()},
          firmware_bytes=Path(app).stat().st_size,
          config_sha256=hashlib.sha256((work/'sdkconfig').read_bytes()).hexdigest())
Path("build-info.json").write_text(json.dumps(meta,indent=2)+"\n")
PY
sha256sum bootloader/bootloader.bin partition_table/partition-table.bin "$app" p4-merged.bin \
  flash_args flasher_args.json LICENSE.WT_BSP KuroCat-LICENSE build-info.json > SHA256SUMS
sha256sum -c SHA256SUMS
echo "P4 output $dest"
echo "Build log $work/build.log"
