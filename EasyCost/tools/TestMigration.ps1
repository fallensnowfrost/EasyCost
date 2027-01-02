param([Parameter(Mandatory)][string]$PreviousSource,[string]$Output)
$ErrorActionPreference='Stop'
$here=(Resolve-Path "$PSScriptRoot/..").Path
$old=(Resolve-Path $PreviousSource).Path
if(!$Output){$Output=Join-Path ([IO.Path]::GetTempPath()) ("EasyCost-migration-"+[guid]::NewGuid())}
if($old -eq $here){throw 'Previous release and candidate must be separate source trees.'}
function Invoke-MigrationProbe([string]$Source,[string]$Action){
    $dir=Join-Path $Source 'artifacts/migration-probe'
    New-Item -Force -ItemType Directory $dir | Out-Null
    Copy-Item "$here/tests/Migration/Program.cs" "$dir/Program.cs"
    # Reuse the same references and locked dependency graph as the rules suite.
    Copy-Item "$Source/tests/Rules/Rules.csproj" "$dir/Migration.csproj"
    Copy-Item "$Source/tests/Rules/packages.lock.json" "$dir/packages.lock.json"
    dotnet restore "$dir/Migration.csproj" --locked-mode
    if($LASTEXITCODE){throw 'Migration restore failed'}
    dotnet run --project "$dir/Migration.csproj" -c Release --no-restore -- $Action $Output
    if($LASTEXITCODE){throw "Migration $Action failed"}
}
Invoke-MigrationProbe $old seed
Invoke-MigrationProbe $here verify
