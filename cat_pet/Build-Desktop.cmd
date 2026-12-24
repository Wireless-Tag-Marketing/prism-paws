@echo off
setlocal
cd /d "%~dp0" || exit /b 1
where.exe cargo.exe >nul 2>nul || (
    echo Rust x64 MSVC and the Windows C++ build tools are required. See README.md.
    exit /b 1
)
if not exist "KuroCat\node_modules\.bin\tsc.cmd" (
    call Frontend.cmd ci || exit /b 1
)
call Frontend.cmd build || exit /b 1
call picker\build.cmd || exit /b 1
set "CARGO_TARGET_DIR=%CD%\KuroCat\src-tauri\target"
cargo.exe build --manifest-path KuroCat/src-tauri/Cargo.toml --release --locked --features tauri/custom-protocol --bin KuroCat || exit /b 1
copy /y /b "%CARGO_TARGET_DIR%\release\KuroCat.exe" "runtime\KuroCat.exe" >nul || exit /b 1
echo Built Windows desktop and picker. Run Start-KuroCat.cmd to launch.
