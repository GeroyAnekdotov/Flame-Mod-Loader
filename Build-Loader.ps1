<#
.SYNOPSIS
Builds the Flame Mod Loader and the sdk folder of the developer kit from this source tree.
.DESCRIPTION
Run it in the "x86 Native Tools Command Prompt for VS 2022". Writes only inside this folder: "build", ".venv" and the
headers and libraries Flame's build generates. Starts and installs nothing.
.PARAMETER Game
The folder of your installed Dungeon Keeper II 1.7. The build reads the names of the exports of its QMIXER.DLL and
WEANETR.dll. Nothing is copied from the game and nothing is written to it.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string] $Game)

$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot 'build'
if ($env:VSCMD_ARG_TGT_ARCH -ne 'x86') { throw 'Run this in the "x86 Native Tools Command Prompt for VS 2022".' }
if ($PSScriptRoot -match '\s') { throw "Flame's build does not work in a folder with a space in its path. Move this folder, for example to C:\Flame-Mod-Loader." }
foreach ($file in 'DKII-DX.exe', 'QMIXER.DLL', 'WEANETR.dll') {
    if (-not (Test-Path -PathType Leaf -LiteralPath (Join-Path $Game $file))) { throw "$Game has no $file. Name the folder of Dungeon Keeper II 1.7 with -Game." }
}
$Game = (Resolve-Path -LiteralPath $Game).ProviderPath.TrimEnd('\')

function Invoke-Tool([string] $Name, [scriptblock] $Command) {
    & $Command
    if ($LASTEXITCODE) { throw "$Name failed with exit code $LASTEXITCODE" }
}
Invoke-Tool 'CMake configure' {
    cmake -S $PSScriptRoot -B $build -G Ninja -DCMAKE_BUILD_TYPE=Release -DNO_VCRUNTIME=ON "-DCMAKE_INSTALL_PREFIX=$build\install" "-DDK2_DIR=$Game"
}
Invoke-Tool 'CMake build' { cmake --build $build }
# Flame's build writes headers it does not declare; the files that include them are only seen by the second run.
Invoke-Tool 'CMake build (second pass)' { cmake --build $build }
Invoke-Tool 'CMake install' { cmake --install $build }
Invoke-Tool 'developer kit' { cmake --install $build --component module_kit --prefix "$build\kit\sdk" }
Write-Output "Built: $build\install and $build\kit\sdk"
