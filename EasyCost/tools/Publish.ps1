param([switch]$Offline,[switch]$CreateZip,[switch]$Versioned)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/ReleaseInfo.ps1"
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:DOTNET_CLI_HOME=[IO.Path]::GetFullPath("$PWD\..\.cli")
    $env:DOTNET_CLI_TELEMETRY_OPTOUT=1
    $sdk="$PWD\..\.dotnet\dotnet.exe"
    if(!(Test-Path $sdk)){ $sdk='dotnet.exe' }
    # -Versioned remains accepted for older callers. All output is versioned now.
    $name=$releaseName
    $out="$buildDir/$name"
    $archive="$releaseDir/$name.zip"
    New-Item -ItemType Directory -Force $releaseDir | Out-Null
    $options=@()
    if($Offline){ $options+='-p:NuGetAudit=false' }
    & $sdk publish src/EasyCost.Desktop/EasyCost.Desktop.csproj -c Release -m:1 -r win-x64 --self-contained true -p:UseSharedCompilation=false -p:DebugType=None -p:DebugSymbols=false -p:SatelliteResourceLanguages=zh-Hans -p:NuGetLockFilePath=obj/publish.lock.json -o $out @options
    if($LASTEXITCODE -ne 0){throw 'Publish failed'}
    $required='EasyCost.Desktop.exe','coreclr.dll','hostfxr.dll','hostpolicy.dll','PresentationFramework.dll','Microsoft.Data.Sqlite.dll','SQLitePCLRaw.provider.winsqlite3.dll'
    foreach($file in $required){
        if(!(Test-Path "$out\$file" -PathType Leaf)){throw "Missing $file"}
    }
    if(Get-ChildItem $out -Force -Recurse -File | Where-Object Name -Match '(\.db($|-)|shortcuts\.json|\.bak$|\.tmp$)'){throw 'Unexpected user data in publish output'}
    Copy-Item -LiteralPath "$PWD\使用与验证.md" -Destination "$out\使用与验证.md" -Force
    Copy-Item -LiteralPath "$PWD/../CHANGELOG.md" -Destination "$out/CHANGELOG.md" -Force
    $notices=New-Item -ItemType Directory -Force -Path "$out\Licenses"
    Copy-Item -LiteralPath "$PWD/../LICENSE" -Destination "$out/LICENSE" -Force
    $packages=Join-Path $env:DOTNET_CLI_HOME '.nuget/packages'
    $manifest=Get-Content "$out\EasyCost.Desktop.deps.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach($item in $manifest.libraries.PSObject.Properties){
        $lib=$item.Name.Replace('runtimepack.','').ToLowerInvariant()
        if($lib -notmatch '^(microsoft\.|sqlitepclraw)'){continue}
        $folder=Join-Path $packages $lib
        if(!(Test-Path $folder)){continue}
        foreach($file in Get-ChildItem $folder -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY|NOTICE)|\.nuspec'){
            Copy-Item $file.FullName -Destination (Join-Path $notices.FullName ($lib.Replace('/','-')+'-'+$file.Name))
        }
    }
    if(!$CreateZip){
        Get-FileHash "$out\EasyCost.Desktop.exe" -Algorithm SHA256
        return
    }
    $tmp="$archive.$([Guid]::NewGuid()).tmp"
    [IO.Compression.ZipFile]::CreateFromDirectory($out,$tmp,[IO.Compression.CompressionLevel]::Optimal,$true)
    $zip=[IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        foreach($file in ($required + @('LICENSE'))){
            if(!$zip.GetEntry("$name/$file")){throw "Archive missing $file"}
        }
    } finally { $zip.Dispose() }
    [IO.File]::Move($tmp,$archive,$true)
    Get-FileHash $archive -Algorithm SHA256
} finally { Pop-Location }

