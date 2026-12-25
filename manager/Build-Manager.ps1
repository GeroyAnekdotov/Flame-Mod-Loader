<#
.SYNOPSIS
Builds the Flame Mod Manager with the C# compiler that is part of Windows (.NET Framework 4.8). Nothing has to be installed.
.PARAMETER Out
Folder for FlameModManager.exe and its folder "text". Default: build, beside this script.
.PARAMETER Version
Shown in the window's title. Default: the first line of VERSION, in the folder above this one.
.PARAMETER Test
Also builds manager_test.exe from the folder "tests" and runs it.
.PARAMETER Fixtures
For -Test: a folder with real modules and a loader; see tests\ManagerTest.cs.
#>
[CmdletBinding()]
param([string] $Out, [string] $Version, [switch] $Test, [string] $Fixtures)

$ErrorActionPreference = 'Stop'
if (-not $Out) { $Out = Join-Path $PSScriptRoot 'build' }
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "The C# compiler of .NET Framework 4.8 was not found: $compiler" }
if (-not $Version) { $Version = (Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'VERSION') -TotalCount 1).Trim() }
$numbers = [regex]::Match($Version, '^\d+\.\d+\.\d+').Value
if (-not $numbers) { throw "Not a version: $Version" }
[void](New-Item -ItemType Directory -Force $Out, (Join-Path $Out 'text'))
$Out = (Resolve-Path -LiteralPath $Out).ProviderPath
$info = Join-Path $Out 'version.cs'
[IO.File]::WriteAllText($info, "[assembly: System.Reflection.AssemblyVersion(`"$numbers.0`")]`r`n[assembly: System.Reflection.AssemblyInformationalVersion(`"$Version`")]`r`n")
$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName) + $info
$english = Join-Path $PSScriptRoot 'text\en.toml'
$common = '/nologo', '/utf8output', '/codepage:65001', '/optimize+', '/warn:4', '/warnaserror+', "/resource:$english,en.toml", '/reference:System.Web.Extensions.dll',
    '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll'
try {
    & $compiler @common '/target:winexe' "/out:$Out\FlameModManager.exe" "/win32icon:$PSScriptRoot\src\manager.ico" "/win32manifest:$PSScriptRoot\src\app.manifest" @sources
    if ($LASTEXITCODE) { throw "The compiler reported errors ($LASTEXITCODE)" }
    Copy-Item -Path (Join-Path $PSScriptRoot 'text\*.toml') -Destination (Join-Path $Out 'text') -Force
    Write-Output "Built: $Out\FlameModManager.exe $Version"
    if ($Test) {
        & $compiler @common '/target:exe' '/main:FlameModManager.ManagerTest' "/out:$Out\manager_test.exe" @sources (Join-Path $PSScriptRoot 'tests\ManagerTest.cs')
        if ($LASTEXITCODE) { throw "The compiler reported errors in the tests ($LASTEXITCODE)" }
        & "$Out\manager_test.exe" $Fixtures (Join-Path $PSScriptRoot 'src')
        if ($LASTEXITCODE) { throw 'Tests of the manager failed' }
    }
} finally { Remove-Item -LiteralPath $info -Force -Confirm:$false }
