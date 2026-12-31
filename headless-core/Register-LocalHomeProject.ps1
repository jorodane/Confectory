[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Catalog,
    [string]$SourceFolder,
    [Parameter(Mandatory)][string]$NewStore,
    [Parameter(Mandatory)][string]$Id,
    [Parameter(Mandatory)][string]$Label,
    [Parameter(Mandatory)][string]$NewCatalogDirectory,
    [switch]$NoBuild,
    [switch]$FrameRuntime
)
$ErrorActionPreference = 'Stop'
if (-not $SourceFolder) {
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        throw 'Select an absolute host project folder using -SourceFolder on this platform.'
    }
    if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne [Threading.ApartmentState]::STA) { throw "Run the folder picker in Windows PowerShell -STA, or pass -SourceFolder." }
    Add-Type -AssemblyName System.Windows.Forms
    $picker = New-Object System.Windows.Forms.FolderBrowserDialog
    try {
        $picker.Description = 'Select an existing Confectory project folder (project.cproj)'
        $picker.ShowNewFolderButton = $false
        if ($picker.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { return }
        $SourceFolder = $picker.SelectedPath
    }
    finally { $picker.Dispose() }
}
$paths = @($Catalog,$SourceFolder,$NewStore,$NewCatalogDirectory)
$paths = @($paths | ForEach-Object { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($_) })
$arguments = @($paths[0],$paths[1],$paths[2],$Id,$Label,$paths[3])
$modeArguments = @()
if ($FrameRuntime) { $modeArguments += '--frame-runtime' }
$probe = Join-Path $PSScriptRoot 'LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if (-not $NoBuild) {
        & dotnet build (Join-Path $PSScriptRoot 'LocalWebProbe/LocalWebProbe.csproj') -c Release --disable-build-servers
        if ($LASTEXITCODE -ne 0) { throw 'Local editor build failed.' }
    }
    $json = & dotnet $probe --inspect-home-registration @arguments @modeArguments
    if ($LASTEXITCODE -ne 0) { throw 'Host folder inspection failed.' }
    $review = ($json -join "`n") | ConvertFrom-Json
    Write-Host "Selected project: $($review.project) ($SourceFolder)"
    if ($review.frameRuntime) { Write-Host 'Desktop frame runtime enabled. Build and Run still require separate approval.' }
    Write-Host "New catalog: $($review.catalog)"
    if ($review.cardScopeChanged) { Write-Warning 'Existing card ledger is preserved; the expanded catalog starts a separate personal card scope.' }
    Write-Host "Exact registration review: $($review.approval)"
    $confirm = Read-Host 'Enter the exact digest to register (no project is opened)'
    if ($confirm -cne $review.approval) { throw 'Registration not approved.' }
    $json = & dotnet $probe --register-home-project @arguments $confirm @modeArguments
    if ($LASTEXITCODE -ne 0) { throw 'Registration failed.' }
    $registered = ($json -join "`n") | ConvertFrom-Json
    Write-Host "Registered catalog: $($registered.catalog)"
    Write-Host 'Close the old host after preserving drafts and launch the new catalog using Start-LocalEditor.ps1 -Catalog.'
}
finally { Pop-Location }
