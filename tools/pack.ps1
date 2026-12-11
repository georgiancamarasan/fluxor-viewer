# Usage: tools/pack.ps1 [-Clean]
#
# The PowerShell twin of tools/pack.sh, for Windows without Git Bash; keep it, tools/pack.sh and tools/pack.py in step.
# Packs FluxorViewer.Middleware, FluxorViewer.Protocol and the Viewer as the fluxor-viewer tool into
# artifacts/packages/, the local feed (PK-3, PK-4).
# All three get one -dev.<UTC timestamp> suffix, computed once here so Middleware's dependency names the Protocol
# package packed beside it, and so a re-pack is a new version the NuGet cache can't serve stale.
# -Clean packs plain VersionPrefix (src/Directory.Build.props) instead.
# Runs in Windows PowerShell 5.1 and PowerShell 7.
[CmdletBinding()]
param(
    [switch]$Clean
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot

if ($Clean) {
    $versionArg = '-p:CleanVersion=true'
} else {
    $versionArg = "-p:VersionSuffix=dev.$((Get-Date).ToUniversalTime().ToString('yyyyMMddHHmmss'))"
}

# $ErrorActionPreference doesn't cover native commands in Windows PowerShell, so check the exit code.
& dotnet pack (Join-Path $root 'FluxorViewer.sln') --configuration Release $versionArg
exit $LASTEXITCODE
