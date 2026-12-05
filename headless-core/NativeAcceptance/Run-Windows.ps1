# Native .NET acceptance: no WSL, Python, installs, or real project access.
# Use from any directory in the checked-out repository.
[CmdletBinding(DefaultParameterSetName='Group')]
param(
    [Parameter(ParameterSetName='Group')]
    [ValidateSet('workflow','workspace','data','types','functions','blueprints','properties','resources','runtime','collaboration','helpers')]
    [string]$Group,
    [Parameter(ParameterSetName='Section')]
    [ValidateNotNullOrEmpty()]
    [string]$Section
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Native Windows is required for this entry point.' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Push-Location $repo
try {
    $selection = @()
    if ($Group) { $selection = @('--', "--group=$Group") }
    elseif ($Section) { $selection = @('--', "--section=$Section") }
    & dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers @selection
    $result = $LASTEXITCODE
    if ($result -ne 0) {
        Write-Error "NativeAcceptance failed ($result). Keep the printed evidence directory." -ErrorAction Continue
        exit $result
    }
} finally {
    Pop-Location
}
exit 0
