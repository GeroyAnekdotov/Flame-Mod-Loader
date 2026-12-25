# Flame Mod Loader: developer kit 0.5.0

Everything needed to write a code mod for Dungeon Keeper II as a DLL of its own, which runs beside the modules of
other authors. A module fits exactly one version of the loader: for another one it is built again.
For a resource pack you need no kit, only [MOD_FORMAT.md](MOD_FORMAT.md).

You need:

- the Mod Loader of the **same version**, installed with the Mod Manager in a **copy** of the game (Dungeon Keeper II 1.7, GOG or Steam edition);
- Visual Studio 2022, any edition or the free Build Tools, with "Desktop development with C++". Any of its updates will do
  (17.0 to 17.14); Visual Studio 2019 and versions after 2022 are refused;
- some C++. You need neither Flame's source nor its build.

## Your first module in five minutes

1. Unpack the kit anywhere. The path may contain spaces.
2. Build the example. Double-click `build.cmd`, or in a command prompt:

   ```
   build.cmd examples\match_log "D:\Games\DK2 copy"
   ```

   The second argument is the game folder with the loader. The DLL goes straight into its `flame\modules`, where the Mod
   Manager shows it as "added by hand". Without the argument, install the archive `build.cmd` makes with the Mod Manager.
3. Start the game with "Start Game" in the Mod Manager (`DKII-DX.exe` itself opens the manager) and play a Skirmish for a minute. Press F11 once, then quit the match.
4. Look into `flame\match_log`: there is a table with the gold, mana, creatures and land of every keeper. Open it with a
   spreadsheet program and draw a chart.

## Your own module

1. Copy `examples\template` to a folder of your own, anywhere.
2. Give it a name: the id and version in `FLAME_MODULE("my-mod", "1.0", init)`, `my_mod` in `CMakeLists.txt`, and `mod.json`.
3. Build it with `build.cmd <your folder> <game folder>`.
4. Settings for the player: `options` for a few values, or a program or file of your own behind "Configure" ([MOD_FORMAT.md](MOD_FORMAT.md), Settings).
5. To give it away: `build\<your folder>.zip` is the finished mod for the Mod Manager.

Then read [GUIDE.md](GUIDE.md): the rules, all events and services, and what the loader's messages mean. The complete
reference is the header itself, `sdk\include\flame_module.h`.

## What is here

| | |
|---|---|
| `examples\match_log` | a useful small module: options, match and menu, world ticks, a key, saved games, reading the game's data |
| `examples\with_settings` | a mod with settings: a module, a small program behind "Configure" in the Mod Manager, and the file between them |
| `examples\template` | the smallest module that does something: an event, a call into the game, a replaced function |
| `sdk` | headers, two import libraries, `flame_module_sdk.cmake`. Finds its own files, so the kit can be moved |
| `build.cmd` | finds Visual Studio 2022, builds one module and packs it as a mod |
| `GUIDE.md` | the guide |
| `MOD_FORMAT.md` | the archive of a mod and its description `mod.json`, also for resource packs |
| `KNOWN_LIMITATIONS.txt` | what was tested, what was not, what is not possible |
| `LICENSE.txt`, `NOTICES.txt` | MIT for our part; whose the rest is |
| `SHA256SUMS.txt` | SHA-256 of every file |

## Questions and problems

Please use the page you downloaded this from. **Every question you had to ask, and everything you had to guess, is a fault of the
guide:** tell us, too. Useful in a report: the edition of your game, your version of Visual Studio, `flame\latest.log`. Please do not
report anything about this kit to DiaLight or on Flame's issue page.
