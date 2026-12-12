<#
.SYNOPSIS
    Builds Coreloom's in-game overlay DLL (native/overlay) with MSVC: artifacts/overlay/CoreloomOverlay64.dll.

.DESCRIPTION
    The DLL Coreloom loads into 64-bit DirectX 11 and 12 games to draw its overlay inside them (since 1.9.6). Built with
    the static C runtime (/MT), so it needs nothing but Windows' own kernel32 and user32. Visual Studio's C++ build tools
    are found with vswhere (GitHub's Windows runners have them). The app's project copies the DLL next to Coreloom.exe
    when it exists; without it Coreloom's overlay is always its own window.
#>
[CmdletBinding()]
param(
    [string] $OutDir = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'artifacts/overlay')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$source = Join-Path $root 'native/overlay'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) { throw "vswhere wasn't found: Visual Studio's C++ build tools are needed to build the overlay DLL." }
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw "Visual Studio's C++ build tools (x64) aren't installed." }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$objects = Join-Path $OutDir 'obj'
New-Item -ItemType Directory -Force -Path $objects | Out-Null
$dll = Join-Path $OutDir 'CoreloomOverlay64.dll'

$sources = @('overlay.cpp', 'minhook\src\hook.c', 'minhook\src\buffer.c', 'minhook\src\trampoline.c', 'minhook\src\hde\hde64.c') |
    ForEach-Object { '"' + (Join-Path $source $_) + '"' }
$compile = "cl /nologo /O2 /MT /LD /W3 /std:c++17 /DNDEBUG /I `"$source\minhook\include`" /Fo`"$objects\\`" $($sources -join ' ') /Fe`"$dll`" /link /DLL user32.lib kernel32.lib"
Write-Host $compile
cmd /c "`"$vcvars`" >nul && $compile"
if ($LASTEXITCODE -ne 0) { throw "Building the overlay DLL failed ($LASTEXITCODE)." }
if (-not (Test-Path $dll)) { throw "The overlay DLL wasn't written." }
Write-Host "Built $dll ($((Get-Item $dll).Length) bytes)"
