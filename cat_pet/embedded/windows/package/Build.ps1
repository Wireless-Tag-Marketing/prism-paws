# Windows PowerShell 5.1 / PowerShell 7. Build from the tested P4 runtime, not the user's .local profile.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
$source = Join-Path $project 'embedded\dist\windows'
$release = Join-Path $project 'embedded\dist\Windows-EXE'
$work = Join-Path $project '.tools\windows-package'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$icon = Join-Path $project 'KuroCat\src-tauri\icons\icon.ico'
$manifest = Join-Path $PSScriptRoot 'Launcher.manifest'
$bootstrap = Join-Path $work 'MicrosoftEdgeWebview2Setup.exe'
$utf8 = New-Object Text.UTF8Encoding($false)
[void][IO.Directory]::CreateDirectory($work)
[void][IO.Directory]::CreateDirectory($release)

if (!(Test-Path -LiteralPath $bootstrap)) {
    & curl.exe -fsSL --proto '=https' --proto-redir '=https' --max-time 90 --output $bootstrap 'https://go.microsoft.com/fwlink/p/?LinkId=2124703'
    if ($LASTEXITCODE) {throw 'WebView2 bootstrapper download failed.'}
}
$cert = Get-AuthenticodeSignature -FilePath $bootstrap
if ($cert.Status -ne 'Valid' -or $cert.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation,') {
    throw 'Expected a valid Microsoft-signed WebView2 bootstrapper.'
}

# Explicit allowlist. Do not copy logs, local user state, firmware, or private TLS keys.
$common = @('选猫.exe', 'Start-KuroCat.cmd', 'runtime/KuroCat.exe', 'runtime/PetLink.exe',
    'runtime/LICENSE', 'runtime/cats.json', 'runtime/defaults.json')
foreach ($id in @('nannan','orange-tabby','ruyi','jinbao','black','paopao')) {
    $common += "runtime/portraits/$id.png"
}
$known = @{}
foreach ($entry in [IO.File]::ReadAllLines((Join-Path $source 'SHA256SUMS'))) {
    if ($entry -notmatch '^([a-f0-9]{64})  (.+)$') { throw 'Bad release manifest.' }
    $known[$Matches[2]] = $Matches[1]
}
$pair = Join-Path $source 'runtime\pairing.txt'
if ((Get-FileHash -LiteralPath $pair).Hash -ne (Get-FileHash -LiteralPath (Join-Path $project 'embedded\firmware\main\pair\pairing.txt')).Hash -or
    [IO.File]::ReadAllText($pair) -notmatch '\A[0-9a-f]{64}\r?\n[0-9a-f]{64}\r?\n?\z') {
    throw 'Pairing file does not match the P4 firmware.'
}
$hashes = @()
foreach ($edition in @('Standard','Paired')) {
    $files = $common
    $label = '通用'
    if ($edition -eq 'Paired') {
        $files += 'runtime/pairing.txt'
        $label = '已配对'
    }
    $files += 'runtime/MicrosoftEdgeWebview2Setup.exe'
    $folder = [IO.Directory]::CreateDirectory((Join-Path $release ($label + '版'))).FullName
    $name = if ($edition -eq 'Paired') { 'PrismPaws.exe' } else { 'PrismPaws-USB.exe' }
    $output = Join-Path $folder $name
    $index = Join-Path $work 'index.txt'
    $arguments = @('/nologo','/target:winexe','/platform:x64','/optimize+','/warnaserror+','/codepage:65001',
        '/reference:System.Windows.Forms.dll',"/win32icon:$icon","/win32manifest:$manifest","/out:$output")
    if ($edition -eq 'Paired') { $arguments += '/define:PAIRED' }
    $rows = @()
    foreach ($file in $files) {
        if ($file -eq 'runtime/MicrosoftEdgeWebview2Setup.exe') {
            $inputFile = $bootstrap
            $digest = (Get-FileHash -LiteralPath $inputFile).Hash
        } else {
            $inputFile = Join-Path $source $file
            $digest = (Get-FileHash -LiteralPath $inputFile).Hash
            if ($digest -ne $known[$file]) { throw "Release manifest mismatch for $file" }
        }
        $arguments += "/resource:$inputFile,Payload$($rows.Count)"
        $rows += "$digest  $file"
    }
    [IO.File]::WriteAllLines($index,[string[]]$rows,$utf8)
    $arguments += "/resource:$index,PayloadIndex"
    $arguments += (Join-Path $PSScriptRoot 'Launcher.cs')
    & $compiler @arguments
    if ($LASTEXITCODE) {throw "$edition compilation failed."}
    $check = Start-Process -FilePath $output -ArgumentList '--self-test' -WindowStyle Hidden -PassThru -Wait
    if ($check.ExitCode) {throw "$edition self-test failed."}
    $hashes += (Get-FileHash -LiteralPath $output).Hash.ToLowerInvariant() + "  " + $label + "版/$name"
    Write-Output "$edition self-test OK ($($files.Count) resources): $output"
}
[IO.File]::WriteAllLines((Join-Path $release 'SHA256SUMS'),[string[]]$hashes,$utf8)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '使用说明.txt') -Destination $release -Force
