# Building

## The Mod Manager

It builds with the C# compiler that is part of Windows. From the top folder:

```
powershell -ExecutionPolicy Bypass -File manager\Build-Manager.ps1
```

The result is `manager\build\FlameModManager.exe`. To use it, put the folder `loader` of a release beside it.

## The loader

You need

- **your installed Dungeon Keeper II 1.7.** The build reads the names of the exports of its `QMIXER.DLL` and `WEANETR.dll`. It only reads: nothing is
  copied from the game or written to it. This branch holds neither of the two ([why](GAME_FILES.md));
- Visual Studio 2022 with C++, and its "x86 Native Tools Command Prompt for VS 2022";
- Git, Python 3, CMake 3.25 or higher and Ninja. Visual Studio's C++ workload brings the last two;
- an internet connection the first time: Flame's build installs the Python package Capstone into the folder `.venv` of the source tree;
- a path without a space for the source. The path of the game may have spaces.

In that command prompt, from the top folder:

```
powershell -ExecutionPolicy Bypass -File Build-Loader.ps1 -Game "C:\Games\Dungeon Keeper 2"
```

The results are `build\install` (`PATCH.dll` and the folder `flame`, the files for the game's folder; [how to install them](../release/loader/README.txt)) and `build\kit\sdk`, the `sdk` folder of
the developer kit. The same by hand:

```
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DNO_VCRUNTIME=ON -DCMAKE_INSTALL_PREFIX=build\install "-DDK2_DIR=C:\Games\Dungeon Keeper 2"
cmake --build build
cmake --build build
cmake --install build
cmake --install build --component module_kit --prefix build\kit\sdk
```

The second `cmake --build` is no mistake: Flame's build generates headers without declaring them, and only the second run sees them.

**A build of your own is a different build.** The loader identifies a build by its Git revision, and modules made for the published release do not load
in yours, nor the other way round. Build modules with the `sdk` folder of the same build. For mods for the published loader take the
developer kit from the releases.

There is no build on GitHub's servers: they have no installed game.
