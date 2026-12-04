# Native .NET acceptance: no WSL, Python, installs, or real project access.
# Use from any directory in the checked-out repository.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Native Windows is required for this entry point.' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Push-Location $repo
try {
    & dotnet run --project headless-core/NativeAcceptance -c Release --disable-build-servers
    $result = $LASTEXITCODE
    if ($result -ne 0) {
        Write-Error "NativeAcceptance failed ($result). Keep the printed evidence directory." -ErrorAction Continue
        exit $result
    }
} finally {
    Pop-Location
}
exit 0
