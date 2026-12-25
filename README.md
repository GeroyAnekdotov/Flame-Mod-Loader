# Flame Mod Loader & Mod Manager

Several mods for **Dungeon Keeper II** side by side: code mods and resource packs, switched on and off with a click.

Until now a code mod for Dungeon Keeper II usually meant a modified build of [Flame](https://github.com/DiaLight/Flame), and only one of
those can be installed at a time. With the Mod Loader a mod is a DLL of its own, and several run together in one game.

> This is a fork of [Flame](https://github.com/DiaLight/Flame) by **DiaLight**, whose work makes all of this possible. It is based on Flame
> `f6e2a3d` and keeps Flame's whole history. It is not an official Flame: please report problems here, not to DiaLight.
> Flame's own description is in [docs/flame/readme.md](docs/flame/readme.md).

## Screenshots

**The Mod Manager with several active mods**

![Flame Mod Manager with four enabled mods and the line "All enabled mods are compatible"](docs/screenshots/1-mod-manager.png)

**The actions of a mod, and the configurator of Advanced AI Overhaul (AAO)**

![The menu "Actions" of a mod in front of AAO's settings window](docs/screenshots/2-actions-and-aao-configurator.png)

**"Loaded mods" in the game's main menu**

![The list of loaded mods in the main menu of Dungeon Keeper II](docs/screenshots/3-loaded-mods.png)

**A Skirmish match with AAO, its Observer HUD and the Quuz HD textures**

![A dungeon with HD textures and the Observer HUD in the upper right corner](docs/screenshots/4-skirmish-aao-quuz-hd.png)

The HD textures are the texture pack Quuz_HD by **Quuz**. AAO and Quuz_HD are separate mods and not part of this project's downloads.

## For players

1. Download `FlameModLoader-0.4.0.zip` from the [releases](https://github.com/GeroyAnekdotov/Flame-Mod-Loader/releases) and unpack it into a folder
   of its own. Take that file, not "Source code".
2. Start `FlameModManager.exe` and choose the folder of your game. The Mod Loader is installed by itself.
3. Click **Install Mod** and choose the ZIP file of a mod. Three examples are in the folder `mods`.
4. Click **Start Game**.

The manager checks every mod before it enables it, names mods that do not go together, and puts every file back that was replaced.
The loader can also be [installed by hand](release/loader/README.txt). The [README](release/player/README.txt) of the download says more, the
[known limitations](release/common/KNOWN_LIMITATIONS.txt) what was tested.

You need Dungeon Keeper II 1.7 (tested: the English GOG and Steam editions) and Windows 10 or 11.

**A code mod is a program with all the rights you have on your computer. Install only mods from people you trust.**

## For mod developers

- A **resource pack** needs only a ZIP file: [the archive of a mod](release/kit/MOD_FORMAT.md).
- A **code mod** needs the developer kit, `FlameModLoader-0.4.0-developer-kit.zip` in the releases, and Visual Studio 2022 with C++.
  [First steps](release/kit/README.md), [guide](release/kit/GUIDE.md), and three examples with source: [with_settings](release/kit/examples/with_settings), a mod
  with a program for its settings, [match_log](release/kit/examples/match_log), a table of
  every match for a spreadsheet, and [a template](release/kit/examples/template).

A module can replace functions of the game, call them, react to matches, ticks, keys, saves and menus, have options and add buttons. It
fits one exact version of the loader and is built again for the next one. **You need neither this source nor its build to write a mod.**

## For contributors

[docs/BUILDING.md](docs/BUILDING.md) says how to build everything, [CONTRIBUTING.md](CONTRIBUTING.md) how to test and propose changes. The Mod
Manager needs nothing but Windows to be built. The loader needs an installed game: this branch holds no file of the game. A translation needs only
a text editor.

| Folder | |
|---|---|
| `manager` | the Mod Manager, C# with Windows Forms, and its tests |
| `module_api` | the interface for modules, and what makes the developer kit |
| `src`, `tools`, `libs`, `mapping`, `resources` | Flame with our changes; the loader itself is in `tools/flame_loader` and `src/patches/modules.cpp` |
| `release` | the texts and examples that go into the downloads |
| `docs` | building, [the release 0.4.0 and its source](docs/RELEASE_0.4.0.md), [files of the game in the history](docs/GAME_FILES.md) |

| Branch | |
|---|---|
| `mod-loader` | this project |
| `main` | Flame as DiaLight publishes it, unchanged |
| the others | single changes proposed to Flame, each on its own on top of `main`; they are not part of the Mod Loader |

## State of the project

Version 0.4.0 is the first public release, and with it the project does what it set out to do. Whether and where it goes on depends on
the people who use it: mods, translations, reports and pull requests are welcome.

## Licence and thanks

There is no single licence for this repository: [LICENSE.md](LICENSE.md). What we wrote as works of our own (the Mod Manager, the module header, the
kit, the documentation, the examples) is under the [MIT licence](release/common/LICENSE.txt). It does not cover Flame, whose repository names no
licence. DiaLight allowed us in writing to use Flame freely and supports this fork; that is a permission for this project, not a licence for others.
The libraries inside keep their own licences, see [the notices](release/common/NOTICES_LOADER.txt).

Dungeon Keeper II is a game by Bullfrog Productions and Electronic Arts, who have nothing to do with this project. The downloads and this branch
contain no program or data file of the game. **The history inherited from Flame does**: [docs/GAME_FILES.md](docs/GAME_FILES.md) names every one.
