[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$out = Join-Path $root 'artifacts'
$app = Join-Path $out 'ID6ModeTray'
$version = ([xml](Get-Content (Join-Path $root 'ModeTray\ModeTray.csproj') -Raw)).Project.PropertyGroup.Version
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version") {
    throw "Tag $env:GITHUB_REF_NAME does not match v$version"
}
$setup = Join-Path $out "ID6ModeTray-$version-setup.exe"
$zip = Join-Path $out 'ID6ModeTray.zip'
foreach ($path in $setup, $zip) {
    $expected = "$((Get-FileHash -LiteralPath $path).Hash) *$(Split-Path $path -Leaf)"
    if ((Get-Content -LiteralPath "$path.sha256" -Raw).Trim() -ne $expected) {
        throw "Checksum mismatch: $path"
    }
}

foreach ($path in "$app\ID6ModeTray.exe", "$app\ID6ModeTray.dll", $setup) {
    $info = (Get-Item -LiteralPath $path).VersionInfo
    # Inno Setup pads its version strings with trailing spaces.
    if ($info.ProductName.TrimEnd() -cne 'ID6 Mode Tray' -or $info.ProductVersion.TrimEnd() -cne $version) {
        throw "Unexpected metadata for $path ($($info.ProductName), $($info.ProductVersion))"
    }
}

# Check the actual archive without extracting or executing its contents.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $manifest = Get-Content "$app\release-manifest.json" -Raw | ConvertFrom-Json
    $expected = @{}
    foreach ($file in $manifest.files) { $expected[$file.path] = $file.sha256 }
    foreach ($name in 'release-manifest.json', 'SHA256SUMS.txt') {
        $expected[$name] = (Get-FileHash "$app\$name").Hash
    }
    foreach ($name in 'ID6ModeTray.exe', 'ID6ModeTray.dll', 'LICENSE.txt', 'CODE_SIGNING.md', 'PRIVACY.md',
        'THIRD-PARTY-NOTICES.txt', 'licenses/M2Mqtt-EDL-1.0.txt', 'licenses/M2Mqtt-EPL-1.0.txt', 'M2Mqtt.Net.dll') {
        if (!$expected.ContainsKey($name)) { throw "Missing file in manifest: $name" }
    }
    foreach ($entry in $archive.Entries) {
        if (!$entry.Name) { continue }
        $name = $entry.FullName.Replace('\', '/')
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($hash -ne $expected[$name] -or $hash -ne (Get-FileHash -LiteralPath "$app\$name").Hash) {
            throw "Unexpected or modified archive entry: $name"
        }
        $expected.Remove($name)
    }
    if ($expected.Count) { throw "Missing archive entries: $($expected.Keys -join ', ')" }
} finally {
    $archive.Dispose()
}
Write-Output "Verified ID6 Mode Tray $version metadata, package hashes, ZIP contents and license files."
