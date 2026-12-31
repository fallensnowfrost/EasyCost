param([switch]$Offline,[switch]$Verification,[string]$Version)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/ReleaseInfo.ps1"
if(!$Version){$Version=$releaseVersion}
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:DOTNET_CLI_HOME=[IO.Path]::GetFullPath("$PWD\..\.cli")
    if(Test-Path '../.dotnet/dotnet.exe'){$env:DOTNET_ROOT=[IO.Path]::GetFullPath("$PWD\..\.dotnet")}
    $env:DOTNET_CLI_TELEMETRY_OPTOUT=1
    $env:PATH="$env:DOTNET_ROOT;$env:PATH"
    $wix="$env:DOTNET_CLI_HOME\wix\wix.exe"
    if(!(Test-Path $wix)){throw 'Install WiX 4.0.6 into ../.cli/wix first.'}
    $argsPublish=@()
    if($Offline){$argsPublish+='-p:NuGetAudit=false'}
    $target="$buildDir/single"
    $product='简账 EasyCost'
    $folder='EasyCost'
    $id=$productCode
    $upgrade='36A78D61-D267-43A7-B334-0550C2065292'
    $component='BF031539-B663-46D4-B590-2256C82BE253'
    $output="$releaseDir/$msiName"
    $defines=@()
    if($Verification){
        $defines=@('-d','Verification=1')
        $product='EasyCost W8 Verification'
        $folder='EasyCost-QA-908D441B'
        $upgrade='33DE9EE1-601B-4D92-B47D-4E71908F5458'
        $component='F32756E1-1C61-4BB2-89E5-52A760923916'
        $id=switch($Version) {
            '1.0.99' {'DC5191DD-7A7A-42FA-B021-D7A50429D339'}
            '1.1.0' {'88FA243B-D427-4EE6-A811-9684095669E5'}
            '1.1.1' {'CF5FC447-180B-45A6-9FFC-CB87167BEA3A'}
            '1.1.2' {'659F1C9C-EFCC-4A11-9F62-1D1C7C1B5D7E'}
            '1.1.3' {'4BFB845E-0E27-4407-980A-9D5E3F18F3E6'}
            '1.1.4' {'F6F0C0E7-2CE3-475F-99F3-ECCAD675F3A1'}
            '1.1.5' {'CFD5A714-DB23-4A99-9554-C4E92B5579E2'}
            '1.1.6' {'BBF79995-C618-46ED-A04E-8D9DC6A81A35'}
            '1.1.7' {'D80C8428-F35F-4052-867C-F980785C49C7'}
            '1.2.0' {'502B6D1C-D085-4521-8D0D-A742F203EB92'}
            '2.1.0' {'891EE648-C380-4DDC-8806-698A055FCF60'}
            '2.2.0' {'838C9702-A059-4370-8BCB-C34094045345'}
            '2.3.0' {'C3E52800-5337-47B3-843E-6D9C585C7E3F'}
            default {if($Version -ne $releaseVersion){throw 'Unexpected verification version'}; $productCode.Replace('A730DF25','D3F14459')}
        }
        $output="artifacts/qa/Setup-$Version.msi"
        $target="artifacts/qa/single-$Version"
    } elseif($Version -ne $releaseVersion){throw 'Release version must match the desktop project.'}
    New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null
    dotnet publish src/EasyCost.Desktop/EasyCost.Desktop.csproj -c Release -m:1 -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:UseSharedCompilation=false -p:DebugType=None -p:DebugSymbols=false -p:SatelliteResourceLanguages=zh-Hans -p:NuGetLockFilePath=obj/single.lock.json "-p:Version=$Version" -o $target @argsPublish
    if($LASTEXITCODE -ne 0){throw 'Publish failed'}
    & $wix build installer/EasyCost.wxs -arch x64 -pdbtype none -d "Product=$product" -d "Version=$Version" -d "Folder=$folder" -d "ProductCode=$id" -d "UpgradeCode=$upgrade" -d "ComponentCode=$component" -d "Executable=$target/EasyCost.Desktop.exe" @defines -o $output
    if($LASTEXITCODE -ne 0){throw 'MSI packaging failed'}
    Get-FileHash $output -Algorithm SHA256
} finally { Pop-Location }
