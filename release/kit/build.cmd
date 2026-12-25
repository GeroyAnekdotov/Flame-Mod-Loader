@echo off
rem Builds a module of the Flame Mod Loader.
rem
rem   build.cmd <folder of the module's project> [folder of the game copy]
rem
rem With a game folder the finished DLL is also put into its flame\modules. Without any argument it builds
rem examples\match_log. If the project has a mod.json, the finished mod is packed as build\<project folder>.zip for the Mod
rem Manager, with the project's folders "resources", "game", "settings" and "configurator" if there are any; programs the project builds
rem into build\configurator join the last one. Needs Visual Studio 2022 (or its Build Tools) with "Desktop development with C++".
setlocal
set "KIT=%~dp0"
set "PROJECT=%~1"
if not defined PROJECT set "PROJECT=%KIT%examples\match_log"
for %%P in ("%PROJECT%") do set "PROJECT=%%~fP"
set "GAME=%~2"
if not exist "%PROJECT%\CMakeLists.txt" (
    echo No module project: "%PROJECT%" has no CMakeLists.txt
    exit /b 1
)
if defined GAME if not exist "%GAME%\flame\Flame.dll" (
    echo "%GAME%" is not a game folder with the loader: it has no flame\Flame.dll
    exit /b 1
)

rem A command prompt of Visual Studio for x86 is used as it is; otherwise Visual Studio 2022 is looked for.
if /i "%VSCMD_ARG_TGT_ARCH%"=="x86" goto have_compiler
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "VS="
if exist "%VSWHERE%" for /f "usebackq delims=" %%V in (`"%VSWHERE%" -latest -products * -version "[17.0,18.0)" -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%V"
if not defined VS (
    echo Visual Studio 2022 with "Desktop development with C++" was not found.
    echo If it is installed, run this from the "x86 Native Tools Command Prompt for VS 2022".
    exit /b 1
)
call "%VS%\VC\Auxiliary\Build\vcvarsall.bat" amd64_x86 >nul || exit /b 1
:have_compiler
where cmake >nul 2>nul || (
    echo CMake was not found. Add "C++ CMake tools for Windows" in the Visual Studio Installer, or install it from cmake.org.
    exit /b 1
)
set "GENERATOR=Ninja"
where ninja >nul 2>nul || set "GENERATOR=NMake Makefiles"

cmake -S "%PROJECT%" -B "%PROJECT%\build" -G "%GENERATOR%" -DCMAKE_BUILD_TYPE=Release "-DFLAME_MODULE_SDK=%KIT%sdk\flame_module_sdk.cmake" || exit /b 1
cmake --build "%PROJECT%\build" || exit /b 1
echo.
for %%D in ("%PROJECT%\build\*.dll") do (
    echo Built: %%~fD
    if defined GAME (
        if not exist "%GAME%\flame\modules" mkdir "%GAME%\flame\modules"
        copy /y "%%~fD" "%GAME%\flame\modules\" >nul || exit /b 1
        echo Copied to: %GAME%\flame\modules\%%~nxD
    )
)
if not exist "%PROJECT%\mod.json" exit /b 0

for %%P in ("%PROJECT%") do set "ARCHIVE=%PROJECT%\build\%%~nxP.zip"
set "STAGE=%PROJECT%\build\mod"
if exist "%STAGE%" rmdir /s /q "%STAGE%"
if exist "%ARCHIVE%" del "%ARCHIVE%"
mkdir "%STAGE%\modules" || exit /b 1
copy /y "%PROJECT%\mod.json" "%STAGE%\" >nul || exit /b 1
copy /y "%PROJECT%\build\*.dll" "%STAGE%\modules\" >nul || exit /b 1
for %%F in (resources game settings configurator) do if exist "%PROJECT%\%%F" xcopy /e /i /q /y "%PROJECT%\%%F" "%STAGE%\%%F" >nul || exit /b 1
if exist "%PROJECT%\build\configurator\*.exe" (
    if not exist "%STAGE%\configurator" mkdir "%STAGE%\configurator"
    copy /y "%PROJECT%\build\configurator\*.exe" "%STAGE%\configurator\" >nul || exit /b 1
)
powershell -NoProfile -Command "Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::CreateFromDirectory($env:STAGE, $env:ARCHIVE)" || exit /b 1
echo Mod archive: %ARCHIVE%
