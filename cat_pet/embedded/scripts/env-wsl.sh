#!/usr/bin/env bash
# Source this file in the existing Ubuntu WSL environment.
# EIM may only define an interactive alias. Build scripts need idf.py on PATH.
if [[ -f "$HOME/.espressif/tools/activate_idf_v6.1.0.sh" ]]; then
    source "$HOME/.espressif/tools/activate_idf_v6.1.0.sh" >/dev/null
    export PATH="$IDF_PATH/tools:$IDF_PYTHON_ENV_PATH/bin:$PATH"
elif [[ -f "$HOME/.espressif/tools/activate_idf_v6.1-rc1.sh" && -x "$HOME/work/cat-pet-tools/idf61/tools/idf.py" ]]; then
    source "$HOME/.espressif/tools/activate_idf_v6.1-rc1.sh" >/dev/null
    unset -f idf.py 2>/dev/null || true
    export IDF_PATH="$HOME/work/cat-pet-tools/idf61"
    export PATH="$IDF_PATH/tools:$IDF_PYTHON_ENV_PATH/bin:$PATH"
fi
idf.py --version
