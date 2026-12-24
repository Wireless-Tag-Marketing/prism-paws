$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# A .cmd launched by PowerShell 7 can pass its module path to Windows PowerShell.
Import-Module "$PSHOME\Modules\Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1"
Get-Command Get-FileHash | Out-Null
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location -LiteralPath $project
$stage = '.tools\p4-desktop\KuroCat'
$out = 'embedded\dist\windows'
$identity = 'embedded\firmware\main\pair\pairing.txt'

# The overlay belongs only in the staged six-cat desktop. Reuse an existing
# checkout and its dependencies. See README.md for updating the base project.
if (!(Test-Path -LiteralPath $stage)) {
    & robocopy.exe KuroCat $stage /E /XJ /R:1 /W:1 /NFL /NDL /XD node_modules target dist .git
    if ($LASTEXITCODE -ge 8) { throw 'Cannot prepare desktop sources.' }
}
& node.exe embedded/windows/overlay.mjs
if ($LASTEXITCODE) { throw 'Mirror overlay failed.' }
Push-Location -LiteralPath $stage
try {
    if (!(Test-Path node_modules/.bin/tsc.cmd)) {
        & npm.cmd ci --cache ../../npm-cache --ignore-scripts --no-audit --no-fund
        if ($LASTEXITCODE) { throw 'Dependency installation failed.' }
    }
    & npm.cmd run build --cache ../../npm-cache
    if ($LASTEXITCODE) { throw 'Frontend build failed.' }
} finally { Pop-Location }
& node.exe embedded/tests/mirror.mjs
if ($LASTEXITCODE) { throw 'Mirror tests failed.' }
& .\embedded\windows\bridge\build.cmd
if ($LASTEXITCODE) { throw 'PetLink build or self-test failed.' }
Push-Location -LiteralPath $stage
try {
    & cargo.exe build --manifest-path src-tauri/Cargo.toml --target-dir src-tauri/target --release --locked --features tauri/custom-protocol --bin KuroCat
    if ($LASTEXITCODE) { throw 'MSVC desktop build failed.' }
} finally { Pop-Location }
$app = "$stage\src-tauri\target\release\KuroCat.exe"
$picker = Get-Item -LiteralPath '选猫.exe' -ErrorAction SilentlyContinue
if (!$picker -or (Get-ChildItem picker/Picker.cs,picker/Picker.xaml,picker/build.rsp |
    Where-Object { $_.LastWriteTimeUtc -gt $picker.LastWriteTimeUtc })) {
    & .\picker\build.cmd
    if ($LASTEXITCODE) { throw 'Picker build failed.' }
}
$test = Start-Process -FilePath (Join-Path $project '选猫.exe') -ArgumentList '--test' -PassThru -Wait -WindowStyle Hidden
if ($test.ExitCode) { throw 'Picker self-test failed.' }

# Publish only runtime files. User settings, browser caches and logs stay local.
$files = [ordered]@{
    '选猫.exe' = '选猫.exe'
    'Start-KuroCat.cmd' = 'embedded/windows/Start-P4.cmd'
    'Start-P4.cmd' = 'embedded/windows/Start-P4.cmd'
    'runtime/KuroCat.exe' = $app
    'runtime/PetLink.exe' = 'embedded/windows/bridge/PetLink.exe'
}
foreach ($file in 'runtime/cats.json','runtime/defaults.json','runtime/LICENSE') { $files[$file] = $file }
foreach ($cat in 'nannan','orange-tabby','ruyi','jinbao','black','paopao') {
    $file = "runtime/portraits/$cat.png"
    $files[$file] = $file
}
if (Test-Path -LiteralPath $identity) {
    $files['runtime/pairing.txt'] = $identity
} elseif (Test-Path -LiteralPath "$out/runtime/pairing.txt") {
    throw 'Existing pairing cannot be verified against this firmware. Restore the matching pairing files first.'
}
foreach ($file in $files.Values) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing runtime file $file" }
}
[void](New-Item -ItemType Directory -Force -Path "$out/runtime/portraits")
$manifest = foreach ($item in $files.GetEnumerator()) {
    $dest = Join-Path $out $item.Key
    Copy-Item -LiteralPath $item.Value -Destination $dest -Force
    (Get-FileHash -LiteralPath $dest).Hash.ToLowerInvariant() + '  ' + $item.Key
}
[IO.File]::WriteAllLines((Join-Path $project "$out\SHA256SUMS"), [string[]]$manifest, [Text.UTF8Encoding]::new($false))
Write-Output "Built $out"
