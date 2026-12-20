#Requires -Version 5.1
<#
.SYNOPSIS
  Publish Nlock and, when WiX is installed, build the per-user MSI.

.DESCRIPTION
  Always publishes Nlock.exe, Nlock.Recovery.exe, and Nlock.Setup.exe into
  installer/publish. MSI build needs Windows and the WiX toolset (`wix`).
  Uninstall restore is Nlock.Setup.exe uninstall-restore; a non-zero exit
  aborts MSI uninstall.
#>
$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$publish = Join-Path $root "installer\publish"

Push-Location $root
try {
    if (Test-Path $publish) {
        Remove-Item $publish -Recurse -Force
    }

    dotnet publish "src\Nlock.App\Nlock.App.csproj" -c Release -o $publish
    dotnet publish "src\Nlock.Recovery\Nlock.Recovery.csproj" -c Release -o $publish
    dotnet publish "src\Nlock.Setup\Nlock.Setup.csproj" -c Release -o $publish

    $wix = Get-Command wix -ErrorAction SilentlyContinue
    if (-not $wix) {
        Write-Host "Published to $publish. Install WiX and re-run to build Nlock.msi."
        Write-Host "Per-user EXE install: $publish\Nlock.Setup.exe install --source `"$publish`""
        return
    }

    $msi = Join-Path $root "installer\Nlock.msi"
    & wix build (Join-Path $root "installer\Nlock.wxs") -d "PublishDir=$publish" -o $msi
    Write-Host "Wrote $msi"
}
finally {
    Pop-Location
}
