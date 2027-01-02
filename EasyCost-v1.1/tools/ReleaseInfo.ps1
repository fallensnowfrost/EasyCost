$project=[xml](Get-Content -Raw -LiteralPath "$PSScriptRoot/../src/EasyCost.Desktop/EasyCost.Desktop.csproj")
$releaseVersion=[string]$project.Project.PropertyGroup.Version
if($releaseVersion -notmatch '^\d+\.\d+\.\d+$'){throw 'Expected a three-part desktop version.'}
$parts=[version]$releaseVersion
if($parts.Major -gt 255 -or $parts.Minor -gt 255 -or $parts.Build -gt 65535){throw 'Version outside Windows Installer bounds.'}
$releaseDir=[IO.Path]::GetFullPath("$PSScriptRoot/../artifacts/releases/$releaseVersion")
$buildDir=[IO.Path]::GetFullPath("$PSScriptRoot/../artifacts/build/$releaseVersion")
$releaseName="EasyCost-$releaseVersion-win-x64"
$msiName="EasyCost-$releaseVersion-x64.msi"
$setupName="EasyCost-$releaseVersion-Setup-x64.exe"
# Keep the upgrade code unchanged. A new MSI product code is required for each version.
$productCode='A730DF25-38CB-42DA-8095-{0:X4}{1:X4}{2:X4}' -f $parts.Major,$parts.Minor,$parts.Build
