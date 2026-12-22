# Builds Glass Island as ONE self-installing program: dist\GlassIsland.exe
# Double-click that file (or copy it anywhere and run it) to install or update Glass Island for your account.
#   -Install      also installs it right away, without the confirmation dialog
#   -Standalone   also builds dist\GlassIsland-standalone.exe, which is larger but needs no .NET on the PC
# Requires the .NET 10 SDK to build; GlassIsland.exe itself needs the .NET 10 Desktop Runtime.
param([switch]$Install, [switch]$Standalone)
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$dist = Join-Path $src 'dist'

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }

function Build([string]$name, [string[]]$options) {
    Write-Host "Building dist\$name ..."
    $out = Join-Path $src "obj\publish\$name"
    & $dotnet publish (Join-Path $src 'GlassIsland.csproj') -c Release -r win-x64 `
        -p:PublishSingleFile=true -p:DebugType=none @options -o $out -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    New-Item $dist -ItemType Directory -Force | Out-Null
    Copy-Item (Join-Path $out 'GlassIsland.exe') (Join-Path $dist $name) -Force
    Write-Host "Built $(Join-Path $dist $name)"
}

Build 'GlassIsland.exe' @('--self-contained', 'false')
if ($Standalone) {
    Build 'GlassIsland-standalone.exe' @('--self-contained', 'true',
        '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true')
}

if ($Install) {
    # Wait for the installer only (Start-Process -Wait would also wait for the Glass Island it launches).
    $installer = Start-Process (Join-Path $dist 'GlassIsland.exe') -ArgumentList '--install' -PassThru
    $installer.WaitForExit()
    Write-Host 'Installed: Glass Island is running, in the Start menu and Settings > Apps, and starts when you sign in.'
}
