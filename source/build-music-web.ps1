param([Parameter(Mandatory=$true)][string]$ResponseFile)

$ErrorActionPreference = 'Stop'
$version = '1.0.4370.26'
$expected = '1C0DACAC84B70109B3FD42F90C53A0BA942ABC3A87590D7A4E0CCD86E4A06CF4'
function Get-MusicPackageHash([string]$Path) {
    $hash = [Security.Cryptography.SHA256]::Create()
    $inputStream = [IO.File]::OpenRead($Path)
    try { [BitConverter]::ToString($hash.ComputeHash($inputStream)).Replace('-', '') }
    finally { $inputStream.Dispose(); $hash.Dispose() }
}
$cache = Join-Path ([IO.Path]::GetTempPath()) "RainStrapMusic-WebView2-$version"
New-Item -ItemType Directory -Path $cache -Force | Out-Null
$archive = Join-Path $cache 'webview2.zip'
if (!(Test-Path -LiteralPath $archive)) {
    $download = Join-Path $cache ([Guid]::NewGuid().ToString('N') + '.nupkg')
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $download
        if ((Get-MusicPackageHash $download) -ne $expected) { throw 'Unexpected WebView2 package checksum.' }
        if (!(Test-Path -LiteralPath $archive)) { [IO.File]::Move($download, $archive) }
    } finally {
        if (Test-Path -LiteralPath $download) { Remove-Item -LiteralPath $download }
    }
}
if ((Get-MusicPackageHash $archive) -ne $expected) { throw 'Unexpected WebView2 package checksum.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$package = Join-Path $cache ('rainstrap-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $package | Out-Null
$entries = @{
    'lib/net462/Microsoft.Web.WebView2.Core.dll' = 'Microsoft.Web.WebView2.Core.dll'
    'lib/net462/Microsoft.Web.WebView2.Wpf.dll' = 'Microsoft.Web.WebView2.Wpf.dll'
    'runtimes/win-x64/native/WebView2Loader.dll' = 'WebView2Loader.x64.dll'
    'runtimes/win-x86/native/WebView2Loader.dll' = 'WebView2Loader.x86.dll'
    'runtimes/win-arm64/native/WebView2Loader.dll' = 'WebView2Loader.arm64.dll'
    'LICENSE.txt' = 'WebView2-License.txt'
    'NOTICE.txt' = 'WebView2-Notice.txt'
}
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $arguments = foreach ($entry in $entries.GetEnumerator()) {
        $path = Join-Path $package $entry.Value
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($entry.Key), $path)
        '/resource:"' + $path + '",' + $entry.Value
        if ($entry.Key.StartsWith('lib/')) { '/reference:"' + $path + '"' }
    }
    [IO.File]::WriteAllLines($ResponseFile, [string[]]$arguments)
} finally { $zip.Dispose() }
