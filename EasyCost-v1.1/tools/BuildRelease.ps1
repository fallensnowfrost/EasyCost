param([switch]$Offline)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/ReleaseInfo.ps1"
if($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$releaseVersion"){throw 'Tag does not match the project version.'}
& "$PSScriptRoot/Publish.ps1" -CreateZip -Offline:$Offline
& "$PSScriptRoot/BuildInstaller.ps1" -Offline:$Offline
dotnet publish "$PSScriptRoot/../installer/Setup/Setup.csproj" -c Release -r win-x64 --self-contained true "-p:Payload=$buildDir/$msiName" "-p:Version=$releaseVersion" -p:NuGetLockFilePath=obj/setup.lock.json "-p:NuGetAudit=$(!$Offline)" -o "$buildDir/setup"
if($LASTEXITCODE){throw 'EXE setup packaging failed'}
Copy-Item "$buildDir/setup/EasyCost.Setup.exe" "$releaseDir/$setupName" -Force
foreach($path in @("$buildDir/single/EasyCost.Desktop.exe","$buildDir/$releaseName/EasyCost.Desktop.exe")){
    if((Get-Item $path).VersionInfo.ProductVersion.Split('+')[0] -ne $releaseVersion){throw "Incorrect version: $path"}
}
$hashes=foreach($name in @($setupName,"$releaseName.zip")){
    $hash=(Get-FileHash -LiteralPath "$releaseDir/$name" -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
Set-Content -LiteralPath "$releaseDir/SHA256SUMS.txt" -Value $hashes -Encoding ascii
$hashes
