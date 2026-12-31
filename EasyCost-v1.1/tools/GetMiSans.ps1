# Fetch the original fonts during development only. Do not distribute standalone copies.
# Xiaomi license and official download: https://hyperos.mi.com/font/zh/download/
param([string]$Archive)
$ErrorActionPreference='Stop'
$cache=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../.cli/MiSans'))
$expected=@{
    Regular='9C120F0A849BC0AA5048DAAE2A3C0F6EECD828B5B33FCE682A9622833F5FEEA6'
    Medium='B03E98374E971594B0B7A9706D0704241F76E1B88556CDDA79C5039EF8A638D1'
    Semibold='77C23F31AE124867778344970155A0C8D34A89897DEDAAB81AEEE82FF00A4CE6'
    Bold='D0C1D327952ED935E86FB78A97A6C182B44F2C2B08777326786B1F8B26D1FE1E'
}
New-Item -ItemType Directory -Force -Path $cache | Out-Null
$missing=@($expected.Keys | Where-Object {
    $file=Join-Path $cache "MiSans-$_.ttf"
    !(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file).Hash -ne $expected[$_]
})
if(!$missing.Count){Write-Output 'Verified cached MiSans fonts.';return}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$download=$null
try {
    if(!$Archive){
        $download=Join-Path $cache ([Guid]::NewGuid().ToString()+'.zip')
        curl.exe --fail --silent --show-error --location --retry 3 --max-time 300 https://hyperos.mi.com/font-download/MiSans.zip -o $download
        if($LASTEXITCODE){throw 'Download failed. Pass the official MiSans.zip using -Archive.'}
        $Archive=$download
    }
    $zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
    try {
        foreach($weight in $missing){
            $name="MiSans-$weight.ttf"
            $entry=$zip.GetEntry("MiSans/ttf/$name")
            if(!$entry -or $entry.Length -gt 10MB){throw "Unexpected font package for $name"}
            $stream=$entry.Open()
            try {$hash=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}
            finally {$stream.Dispose()}
            if($hash -ne $expected[$weight]){throw "Official font changed. Review $name before updating the digest."}
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $cache $name),$true)
        }
    } finally {$zip.Dispose()}
} finally {if($download -and (Test-Path -LiteralPath $download)){Remove-Item -LiteralPath $download}}
