#Requires -Version 7.0
[CmdletBinding()]
param([switch]$Offline)

$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot 'lib'
$null = [IO.Directory]::CreateDirectory($lib)
$versions = @(
    @{
        Name = 'Markdig.dll'
        Url = 'https://api.nuget.org/v3-flatcontainer/markdig/0.41.3/markdig.0.41.3.nupkg'
        Entry = 'lib/net8.0/Markdig.dll'
        Sha256 = 'c530fcd2a5cfa26f30ba8cbbb480e0c9fd96529e210072dfc5ccdd0d29ea81e4'
    }
    @{
        Name = 'sd.zip'
        Url = 'https://github.com/leejet/stable-diffusion.cpp/releases/download/master-1260-4aaf34b/sd-master-4aaf34b-bin-win-vulkan-x64.zip'
        Sha256 = 'fe1de19e516005743af2af8f085bed9ca44eac6dad8f4f2d7f24abe8493ea8d5'
    }
)

function Assert-QiMoFileHash([string]$Path, [string]$Expected) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Expected) {
        throw "SHA-256 mismatch: $Path. Check the upstream release before replacing it."
    }
}

foreach ($item in $versions) {
    $dest = Join-Path $lib $item.Name
    if (Test-Path -LiteralPath $dest) {
        Assert-QiMoFileHash $dest $item.Sha256
    } else {
        if ($Offline) { throw "Missing $dest. Run ./restore.ps1 with network access first." }
        $temp = Join-Path $lib ([Guid]::NewGuid().ToString('N') + '.tmp')
        $package = "$temp.nupkg"
        try {
            Write-Host "Downloading $($item.Url)"
            if ($item.Entry) {
                Invoke-WebRequest -Uri $item.Url -OutFile $package -TimeoutSec 120
                $zip = [IO.Compression.ZipFile]::OpenRead($package)
                try {
                    $entry = $zip.GetEntry($item.Entry)
                    if (!$entry -or $entry.Length -ne 477184) { throw 'Unexpected Markdig package' }
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $temp)
                } finally { $zip.Dispose() }
            } else {
                Invoke-WebRequest -Uri $item.Url -OutFile $temp -TimeoutSec 240
            }
            Assert-QiMoFileHash $temp $item.Sha256
            [IO.File]::Move($temp, $dest)
        } finally {
            [IO.File]::Delete($temp)
            [IO.File]::Delete($package)
        }
    }
    Write-Host "Verified $($item.Name)"
}
