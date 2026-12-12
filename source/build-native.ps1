$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$gcc = Get-Command gcc.exe -ErrorAction SilentlyContinue
$toolDirectory = if ($env:RAINSTRAP_MINGW) { $env:RAINSTRAP_MINGW } elseif ($gcc) { Split-Path $gcc.Source } else { Join-Path $env:USERPROFILE 'mingw64\bin' }
foreach ($tool in @('gcc.exe', 'windres.exe')) { if (!(Test-Path -LiteralPath (Join-Path $toolDirectory $tool))) { throw 'Native build requires MinGW-w64. Set RAINSTRAP_MINGW to its bin directory.' } }
$hashAlgorithm = [Security.Cryptography.SHA256]::Create()
$payloadStream = [IO.File]::OpenRead((Join-Path $PSScriptRoot 'RainStrap.Core.exe'))
try { $payloadHash = [BitConverter]::ToString($hashAlgorithm.ComputeHash($payloadStream)).Replace('-', '').ToLowerInvariant() }
finally { $payloadStream.Dispose(); $hashAlgorithm.Dispose() }
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'payload-hash.h'), ('#define RAIN_PAYLOAD_HASH L"' + $payloadHash + '"'), [Text.Encoding]::ASCII)
& (Join-Path $toolDirectory 'windres.exe') 'NativeBootstrap.rc' '-O' 'coff' '-o' 'NativeBootstrap.res'
if ($LASTEXITCODE -ne 0) { throw 'Native resources failed.' }
& (Join-Path $toolDirectory 'gcc.exe') '-specs=native.specs' '-std=c11' '-Os' '-Wall' '-Wextra' '-Werror' '-municode' '-mwindows' '-static' '-static-libgcc' 'NativeBootstrap.c' 'NativeBootstrap.res' '-o' 'RainStrap.exe' '-lshell32' '-ladvapi32' '-lbcrypt'
if ($LASTEXITCODE -ne 0) { throw 'Native launcher failed.' }
