param([Parameter(Mandatory)][ValidateSet('clean','upgrade')][string]$Scenario,
      [Parameter(Mandatory)][string]$Packages)
$ErrorActionPreference='Stop'
if($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows){
    throw 'This test installs the real product. Run on a disposable GitHub-hosted Windows runner only.'
}
. "$PSScriptRoot/ReleaseInfo.ps1"
$exe=Join-Path $env:LOCALAPPDATA 'Programs/EasyCost/EasyCost.exe'
$data=Join-Path $env:LOCALAPPDATA 'EasyCost'
$ledger=Join-Path $data 'Data/ledger.db'
$shortcut=Join-Path ([Environment]::GetFolderPath('Programs')) '简账 EasyCost.lnk'
if((Test-Path $exe) -or (Test-Path $data) -or (Test-Path $shortcut)){throw 'Expected a clean EasyCost installation environment.'}
$Packages=(Resolve-Path $Packages).Path
$msi=Join-Path $Packages $msiName
function Invoke-Installer([string]$Path,[string]$Step,[string]$Mode='/i'){
    $Path=(Get-Item -LiteralPath $Path).FullName
    $log=Join-Path $env:RUNNER_TEMP "$Step.log"
    Write-Host "Starting $Step with $Path"
    $process=Start-Process msiexec.exe -ArgumentList "$Mode `"$Path`" /qn /norestart /L*v! `"$log`"" -PassThru -WindowStyle Hidden
    if(!$process.WaitForExit(120000)){
        if(Test-Path $log){Get-Content -LiteralPath $log -Tail 20}
        throw "$Step timed out waiting for msiexec"
    }
    if($process.ExitCode){
        Select-String 'Return value 3|Error [0-9]{4}' -LiteralPath $log -Context 5,1
        throw "$Step failed with exit code $($process.ExitCode)"
    }
    Write-Host "PASS $Step"
}
function Test-App([string]$Version){
    if((Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0] -ne $Version){throw 'Wrong installed executable'}
    if((Get-ItemPropertyValue HKCU:\Software\EasyCost Version) -ne $Version){throw 'Incorrect MSI version'}
    if(!(Test-Path $shortcut)){throw 'Missing Start menu shortcut'}
    if(Get-Process -Name EasyCost -ErrorAction SilentlyContinue){throw 'Unexpected running EasyCost instance'}
    # Exercise the installed Unicode shortcut through the Windows shell.
    Write-Host "Launching $Version from Start menu"
    (New-Object -ComObject Shell.Application).ShellExecute($shortcut)
    $end=(Get-Date).AddSeconds(60)
    do {
        Start-Sleep -Milliseconds 500
        $app=Get-Process -Name EasyCost -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | Select-Object -First 1
    } until($app -or (Get-Date) -ge $end)
    if(!$app){throw "Start menu shortcut failed to launch $exe"}
    try {
        $null=$app.Handle
        do {
            Start-Sleep -Milliseconds 500
            $app.Refresh()
            if($app.HasExited){throw "App exited with code $($app.ExitCode)"}
        } until(($app.MainWindowTitle -like '*EasyCost*' -and (Test-Path $ledger)) -or (Get-Date) -ge $end)
        if($app.MainWindowTitle -notlike '*EasyCost*' -or !$app.Responding -or !(Test-Path $ledger)){
            throw "Main window did not start: $($app.MainWindowTitle)"
        }
        Write-Host "Closing $Version"
        if(!$app.CloseMainWindow() -or !$app.WaitForExit(20000) -or $app.ExitCode){throw 'Failed to exit cleanly'}
        Write-Host "PASS start, ledger and normal exit $Version"
    } finally {if(!$app.HasExited){$app.Kill()}}
}
if($Scenario -eq 'upgrade'){
    Invoke-Installer (Join-Path $Packages 'baseline.msi') 'install-baseline'
    New-Item -ItemType Directory -Force (Split-Path $ledger) | Out-Null
    Copy-Item "$Packages/fixture.db" $ledger
    Test-App '2.3.0'
    $before=(Get-FileHash $ledger).Hash
}
Invoke-Installer $msi "install-$Scenario"
Test-App $releaseVersion
$after=(Get-FileHash $ledger).Hash
if($Scenario -eq 'upgrade' -and $after -ne $before){throw 'Ledger changed during upgrade'}
if(Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{9A256B70-A85A-40B9-98CA-1ADDE89D39FF}'){throw 'Old MSI registration still present'}
Invoke-Installer $msi 'uninstall' '/x'
if((Test-Path $exe) -or (Test-Path $shortcut) -or (Get-FileHash $ledger).Hash -ne $after){throw 'Uninstall verification failed'}
Write-Host "PASS $Scenario, uninstall removed app and preserved data"
