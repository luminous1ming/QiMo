#Requires -Version 7.0
[CmdletBinding()]
param([switch]$Offline)

$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot 'lib'
$null = [IO.Directory]::CreateDirectory($lib)
$versions = @(
    @{
        Name = 'sherpa-onnx.dll'
        Url = 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/1.12.40/org.k2fsa.sherpa.onnx.1.12.40.nupkg'
        Entry = 'lib/net8.0/sherpa-onnx.dll'
        Sha256 = '766706175f0e7ca241e74ca28be57d5ad1bc6061a7b5e08eb386dcb3a1d8d8b2'
    }
    @{
        Name = 'sherpa-onnx-c-api.dll'
        Url = 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/1.12.40/org.k2fsa.sherpa.onnx.runtime.win-x64.1.12.40.nupkg'
        Entry = 'runtimes/win-x64/native/sherpa-onnx-c-api.dll'
        Sha256 = 'a0e5d20e0e2a358d54ac59d30b08163985644ee9055c99df03a15b27684f43b6'
    }
    @{
        Name = 'onnxruntime.dll'
        Url = 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/1.12.40/org.k2fsa.sherpa.onnx.runtime.win-x64.1.12.40.nupkg'
        Entry = 'runtimes/win-x64/native/onnxruntime.dll'
        Sha256 = '756c938b0f2d14c45c7ad469c6429041d7e905ee6c6ad6049aa67ce937567e97'
    }
    @{
        Name = 'System.Speech.dll'
        Url = 'https://api.nuget.org/v3-flatcontainer/system.speech/8.0.0/system.speech.8.0.0.nupkg'
        Entry = 'runtimes/win/lib/net8.0/System.Speech.dll'
        Sha256 = 'd156c5349bce411159affaa1369ee2bbac3d4cba7793bcedaf9c85f9c9fb5839'
    }
    @{
        Name = 'speech-license.txt'
        Url = 'https://api.nuget.org/v3-flatcontainer/system.speech/8.0.0/system.speech.8.0.0.nupkg'
        Entry = 'LICENSE.TXT'
        Sha256 = 'd7a68596ab69b06f51ca278a6545148e4269a9381c26d597c13df5d88e08cf5b'
    }
    @{
        Name = 'speech-notices.txt'
        Url = 'https://api.nuget.org/v3-flatcontainer/system.speech/8.0.0/system.speech.8.0.0.nupkg'
        Entry = 'THIRD-PARTY-NOTICES.TXT'
        Sha256 = '19c19dcac9f3ee6302cfbc6745bb8e79f08efc4c933eb8dc5509bf14b88347ec'
    }
    @{
        Name = 'sherpa-license.txt'
        Url = 'https://raw.githubusercontent.com/k2-fsa/sherpa-onnx/v1.12.40/LICENSE'
        Sha256 = 'cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30'
    }
    @{
        Name = 'ort-license.txt'
        Url = 'https://raw.githubusercontent.com/microsoft/onnxruntime/v1.24.4/LICENSE'
        Sha256 = '2f07c72751aed99790b8a4869cf2311df85a860b22ded05fa22803587a48922c'
    }
    @{
        Name = 'ort-notices.txt'
        Url = 'https://raw.githubusercontent.com/microsoft/onnxruntime/v1.24.4/ThirdPartyNotices.txt'
        Sha256 = '0e07b95f3a8d6230037707c5c4a2b554d12c4cb67369669ac255635528ffcee2'
    }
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
                & curl.exe -fsSL --max-time 120 --retry 2 $item.Url -o $package
                if ($LASTEXITCODE) { throw "Download failed for $($item.Name)" }
                $zip = [IO.Compression.ZipFile]::OpenRead($package)
                try {
                    $entry = $zip.GetEntry($item.Entry)
                    if (!$entry -or $entry.Length -gt 32MB) { throw "Unexpected package entry $($item.Entry)" }
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $temp)
                } finally { $zip.Dispose() }
            } else {
                & curl.exe -fsSL --max-time 240 --retry 2 $item.Url -o $temp
                if ($LASTEXITCODE) { throw "Download failed for $($item.Name)" }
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
