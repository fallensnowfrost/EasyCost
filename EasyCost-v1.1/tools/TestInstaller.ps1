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
$setup=Join-Path $Packages $setupName
$wizard=Start-Process $setup -ArgumentList '--check-ui' -PassThru -WindowStyle Hidden
if(!$wizard.WaitForExit(60000) -or $wizard.ExitCode){throw "Wizard rendering failed: $($wizard.ExitCode)"}
Write-Host 'PASS MiSans wizard and both path fields'
function Invoke-Installer([string]$Path,[string]$Step,[string]$Mode='/i'){
    if($Mode -eq '/i'){$Path=(Get-Item -LiteralPath $Path).FullName}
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
    Test-App '2.4.0'
    $before=(Get-FileHash $ledger).Hash
}
$oldLedger=$ledger
$oldExe=$exe
$program=Join-Path $env:RUNNER_TEMP '简账 EasyCost'
$data=Join-Path $env:RUNNER_TEMP '我的 账本'
$exe=Join-Path $program 'EasyCost.exe'
$ledger=Join-Path $data 'Data/ledger.db'
function Invoke-Setup([string]$Destination,[int]$Expected){
    $process=Start-Process $setup -ArgumentList "--quiet `"$program`" `"$Destination`"" -PassThru -WindowStyle Hidden
    if(!$process.WaitForExit(120000) -or $process.ExitCode -ne $Expected){
        Get-ChildItem $env:TEMP -Filter 'EasyCost-Setup-*.log' | ForEach-Object {
            Select-String -LiteralPath $_.FullName -Pattern 'Return value 3|Error [0-9]{4}' -Context 3,1
            Get-Content -LiteralPath $_.FullName -Tail 8
        }
        throw "EXE setup returned $($process.ExitCode), expected $Expected"
    }
}
Invoke-Setup $program 1
if(Test-Path $exe){throw 'Overlapping paths should be rejected'}
Invoke-Setup $data 0
if(Test-Path $oldExe){throw 'Old executable still present'}
if((Get-ItemPropertyValue HKCU:\Software\EasyCost\Storage Root) -ne $data){throw 'Incorrect storage path'}
if($Scenario -eq 'upgrade' -and ((Get-FileHash $oldLedger).Hash -ne $before -or (Get-FileHash $ledger).Hash -ne $before)){throw 'Ledger copy mismatch'}
Write-Host "PASS EXE $Scenario with custom program and ledger folders"
Test-App $releaseVersion
if($Scenario -eq 'clean'){
    python -c "import sqlite3,sys,pathlib; db=sqlite3.connect(pathlib.Path(sys.argv[1]).as_uri()+'?mode=ro',uri=True); counts=[db.execute('select count(*) from '+table).fetchone()[0] for table in ('accounts','transactions','entries','receipts')]; print(counts); sys.exit(any(counts))" $ledger
    if($LASTEXITCODE){throw 'Expected empty accounts and transactions on first launch'}
    Write-Host 'PASS empty ledger on first launch'
}
$after=(Get-FileHash $ledger).Hash
if($Scenario -eq 'upgrade' -and $after -ne $before){throw 'Ledger changed during upgrade'}
if(Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{A730DF25-38CB-42DA-8095-000200040000}'){throw 'Old MSI registration still present'}
Invoke-Installer "{$productCode}" 'uninstall' '/x'
if(Test-Path $exe){throw "Uninstall left executable at $exe"}
if(Test-Path $shortcut){throw 'Uninstall left Start menu shortcut'}
if((Get-FileHash $ledger).Hash -ne $after){throw 'Uninstall changed ledger'}
Write-Host "PASS $Scenario, uninstall removed app and preserved data"
