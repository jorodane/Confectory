[CmdletBinding(DefaultParameterSetName='Resume')]
param(
    [Parameter(Mandatory,ParameterSetName='Resume')][string]$Catalog,
    [Parameter(ParameterSetName='Resume')][string]$ProjectId = 'project',
    [Parameter(Mandatory,ParameterSetName='New')][string]$NewWorkspace,
    [Parameter(Mandatory,ParameterSetName='New')][string]$Name,
    [Parameter(Mandatory,ParameterSetName='Existing')][string]$SourceRoot,
    [Parameter(Mandatory,ParameterSetName='Existing')][string]$Manifest,
    [Parameter(Mandatory,ParameterSetName='Existing')][string]$Workspace,
    [Parameter(ParameterSetName='Existing')][string]$Approval,
    [Parameter(Mandatory,ParameterSetName='Restore')][string]$PackageRoot,
    [Parameter(Mandatory,ParameterSetName='Restore')][string]$PackageDigest,
    [Parameter(Mandatory,ParameterSetName='Restore')][string]$RestoreWorkspace,
    [Parameter(ParameterSetName='New')][Parameter(ParameterSetName='Restore')][string]$ReusablePackNamespace,
    [ValidateRange(1024,65535)][int]$Port = 8765,
    [switch]$NoBuild,
    [switch]$Workspace3D,
    [switch]$NoBrowser
)
$ErrorActionPreference = 'Stop'
# Resolve selected caller paths before moving to the repository root.
if ($Catalog) { $Catalog = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Catalog) }
if ($NewWorkspace) { $NewWorkspace = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($NewWorkspace) }
if ($SourceRoot) { $SourceRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SourceRoot) }
if ($Manifest) { $Manifest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Manifest) }
if ($Workspace) { $Workspace = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Workspace) }
if ($PackageRoot) { $PackageRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PackageRoot) }
if ($RestoreWorkspace) { $RestoreWorkspace = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($RestoreWorkspace) }
$probe = Join-Path $PSScriptRoot 'LocalWebProbe/bin/Release/net10.0/LocalWebProbe.dll'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if (-not $NoBuild) {
        & dotnet build (Join-Path $PSScriptRoot 'LocalWebProbe/LocalWebProbe.csproj') -c Release --disable-build-servers
        if ($LASTEXITCODE -ne 0) { throw 'Local editor build failed.' }
    }
    if (-not (Test-Path -LiteralPath $probe -PathType Leaf)) { throw 'Local editor assembly not built.' }
    if ($Workspace3D) {
        & dotnet $probe --prepare-workspace3d
        if ($LASTEXITCODE -ne 0) { Write-Warning 'Workspace3D preparation failed; panel editing remains available.' }
    }
    if ($PSCmdlet.ParameterSetName -eq 'New') {
        $prepare = @($probe, '--prepare-local-editor-new', $NewWorkspace, $Name)
        if ($ReusablePackNamespace) { $prepare += $ReusablePackNamespace }
        $json = & dotnet @prepare
        if ($LASTEXITCODE -ne 0) { throw 'New workspace preparation failed.' }
        $Catalog = ($json | ConvertFrom-Json).catalog
        $ProjectId = 'project'
    }
    elseif ($PSCmdlet.ParameterSetName -eq 'Existing') {
        $json = & dotnet $probe --inspect-overlay-reconstruction $SourceRoot $Manifest $Workspace --integrated
        if ($LASTEXITCODE -ne 0) { throw 'Project inspection failed.' }
        $observed = ($json | ConvertFrom-Json).approval
        if (-not $Approval) {
            Write-Host "Selected source: $Manifest"
            Write-Host "Exact inspected approval: $observed"
            $Approval = Read-Host 'Enter the exact digest to approve this local project'
        }
        if ($Approval -cne $observed) { throw 'Exact project approval differs; no workspace prepared.' }
        $json = & dotnet $probe --prepare-local-editor-project $SourceRoot $Manifest $Workspace $Approval
        if ($LASTEXITCODE -ne 0) { throw 'Workspace preparation failed.' }
        $Catalog = ($json | ConvertFrom-Json).catalog
        $ProjectId = 'project'
    }
    elseif ($PSCmdlet.ParameterSetName -eq 'Restore') {
        if ($PackageDigest -cnotmatch '^[0-9a-f]{64}$') { throw 'Exact native source package digest required.' }
        $prepare = @($probe, '--restore-local-editor-package', $PackageRoot, $PackageDigest, $RestoreWorkspace)
        if ($ReusablePackNamespace) { $prepare += $ReusablePackNamespace }
        $json = & dotnet @prepare
        if ($LASTEXITCODE -ne 0) { throw 'Source package restoration failed.' }
        $Catalog = ($json | ConvertFrom-Json).catalog
        $ProjectId = 'restored'
    }
    Write-Host "Local catalog: $Catalog"
    Write-Host 'The local editor opens automatically. Checkpoint/close drafts, then type quit to stop the host.'
    $launch = @($probe, '--launch-local-editor', $Catalog, "$Port", $ProjectId)
    if ($NoBrowser) { $launch += '--no-browser' }
    & dotnet @launch
    if ($LASTEXITCODE -ne 0) { throw "Local editor stopped with exit code $LASTEXITCODE." }
}
finally { Pop-Location }
