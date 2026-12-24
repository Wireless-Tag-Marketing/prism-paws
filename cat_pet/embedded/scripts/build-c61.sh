#!/usr/bin/env bash
# Build the ESP-Hosted SDIO coprocessor independently of the P4 application.
set -euo pipefail

root=$(cd "$(dirname "$0")/.." && pwd -P)
hosted=${1:-"$root/firmware/managed_components/espressif__esp_hosted"}
work=${2:-"$HOME/work/cat-pet-tools/c61-rebuild"}
dest="$root/dist/c61"
lock="$root/c61/dependencies.lock"
: "${IDF_PATH:?Activate ESP-IDF v6.1 first}"
idf_version=$(idf.py --version)
[[ "$idf_version" == "ESP-IDF v6.1" ]] || { echo "Expected ESP-IDF v6.1, got $idf_version" >&2; exit 1; }
[[ -f "$hosted/slave/main/idf_component.yml" && -d "$hosted/common" ]] || {
    echo "Missing ESP-Hosted source at $hosted. Pass the unpacked espressif/esp_hosted directory as argument 1." >&2
    exit 1
}
hosted=$(realpath "$hosted")
work=$(realpath -m "$work")
[[ "$work/" != "$hosted/"* ]] || { echo "Use a build directory outside the managed component." >&2; exit 1; }
mkdir -p "$work"
run=$(mktemp -d "$work/build.XXXXXXXX")
echo "C61 project and build logs: $run"
mkdir "$run/slave"
cp -R "$hosted/common" "$run/"
cp -R "$hosted/slave/"{main,CMakeLists.txt,partitions.esp32c61.csv,sdkconfig.defaults,sdkconfig.defaults.esp32c61,sdkconfig.ci.sdio,sdkconfig.rename} "$run/slave/"
cd "$run/slave"

# IDF Component Manager stores local dependencies relative to the project.
# Resolve the SDK example in the active checkout, not the original build tree.
python - "$hosted" "$lock" <<'PY'
import os
from pathlib import Path
import sys
import yaml
hosted, lock = map(Path, sys.argv[1:])
if str(yaml.safe_load((hosted / "idf_component.yml").read_text())["version"]) != "2.12.12":
    raise SystemExit("Expected espressif/esp_hosted 2.12.12")
cmd = Path(os.environ["IDF_PATH"]) / "examples/system/console/advanced/components/cmd_system"
if not (cmd / "CMakeLists.txt").is_file():
    raise SystemExit(f"Missing IDF cmd_system component at {cmd}")
data = yaml.safe_load(lock.read_text())
data["dependencies"]["cmd_system"]["source"]["path"] = os.path.relpath(cmd)
Path("dependencies.lock").write_text(yaml.safe_dump(data, sort_keys=False))
PY

export IDF_TARGET=esp32c61
idf.py -DSDKCONFIG_DEFAULTS='sdkconfig.defaults;sdkconfig.ci.sdio' build 2>&1 | tee "$run/build.log"

# Check the effective configuration, not just the input defaults.
for kv in IDF_TARGET='"esp32c61"' ESP_HOSTED_CP_WIFI=y ESP_SDIO_HOST_INTERFACE=y \
          ESP_SDIO_STREAMING_MODE=y ESP_SDIO_HIGH_SPEED=y ESP_SDIO_GPIO_RESET=-1 \
          ESP_SDIO_PIN_CLK=26 ESP_SDIO_PIN_CMD=25 ESP_SDIO_PIN_D0=27 ESP_SDIO_PIN_D1=28 \
          ESP_SDIO_PIN_D2=22 ESP_SDIO_PIN_D3=23 ESPTOOLPY_FLASHSIZE_4MB=y \
          ESPTOOLPY_FLASHMODE_DIO=y ESPTOOLPY_FLASHFREQ_80M=y; do
    grep -Fxq "CONFIG_$kv" sdkconfig || { echo "Unexpected C61 sdkconfig, expected CONFIG_$kv" >&2; exit 1; }
done

cd build
stage="$run/dist"
mkdir -p "$stage/bootloader" "$stage/partition_table"
cp bootloader/bootloader.bin "$stage/bootloader/"
cp partition_table/partition-table.bin "$stage/partition_table/"
cp flash_args flasher_args.json network_adapter.bin ota_data_initial.bin "$stage/"
cp "$hosted/LICENSE" "$stage/LICENSE.esp_hosted"
(
    cd "$stage"
    python -m esptool --chip esp32c61 merge-bin --output c61-merged.bin @flash_args
)

python - "$stage" "$hosted" "$lock" "$idf_version" <<'PY'
import hashlib
import json
from pathlib import Path
import sys
import yaml
stage, hosted, lock = map(Path, sys.argv[1:4])
project = json.loads(Path("project_description.json").read_text())
if project["target"] != "esp32c61" or project["project_version"] != "2.12.12":
    raise SystemExit("C61 image version mismatch")
resolved = yaml.safe_load(Path("../dependencies.lock").read_text())
expected = yaml.safe_load(lock.read_text())
for name, entry in expected["dependencies"].items():
    if name != "cmd_system" and resolved["dependencies"].get(name) != entry:
        raise SystemExit(f"Dependency mismatch: {name}")
merged = (stage / "c61-merged.bin").read_bytes()
flasher = json.loads((stage / "flasher_args.json").read_text())
if len(merged) > 4 * 1024 * 1024:
    raise SystemExit("Merged image exceeds the selected flash size")
for start, path in flasher["flash_files"].items():
    offset = int(start, 0)
    binary = (stage / path).read_bytes()
    if not binary or merged[offset:offset+len(binary)] != binary:
        raise SystemExit(f"Mismatch in merged image at {start}: {path}")
meta = {
    "chip": project["target"],
    "esp_idf": sys.argv[4],
    "esp_hosted": project["project_version"],
    "esp_hosted_commit": yaml.safe_load((hosted / "idf_component.yml").read_text())["repository_info"]["commit_sha"],
    "transport": "SDIO 4-bit, streaming, high-speed",
    "sdio_c61_gpio": {"clk": 26, "cmd": 25, "data": [27, 28, 22, 23]},
    "flash_settings": flasher["flash_settings"],
    "merged_offset": "0x0",
    "lock_sha256": hashlib.sha256(lock.read_bytes()).hexdigest(),
}
(stage / "build-info.json").write_text(json.dumps(meta, indent=2) + "\n")
PY
(
    cd "$stage"
    sha256sum bootloader/bootloader.bin partition_table/partition-table.bin \
        ota_data_initial.bin network_adapter.bin c61-merged.bin flash_args \
        flasher_args.json build-info.json LICENSE.esp_hosted > SHA256SUMS
)
mkdir -p "$dest"
cp -R "$stage/." "$dest/"
(cd "$dest" && sha256sum -c SHA256SUMS)
echo "ESP32-C61 SDIO artifacts: $dest"
