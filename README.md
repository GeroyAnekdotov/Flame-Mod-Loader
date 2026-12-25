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

1. Download `FlameModLoader-0.5.0.zip` from the [releases](https://github.com/GeroyAnekdotov/Flame-Mod-Loader/releases) and unpack it into a folder
   of its own. Take that file, not "Source code".
2. Start `FlameModManager.exe` and choose the folder of your game. The Mod Loader is installed by itself.
3. Click **Install Mod** and choose the ZIP file of a mod. Three examples are in the folder `mods`.
4. Click **Start Game**.

From then on `DKII-DX.exe`, Steam, GOG and your old shortcuts open the Mod Manager first. For a direct start with your mods, click **Create
Shortcut**: it puts one on your desktop. [More about starting the game](#starting-the-game).

**Updating from 0.4.0:** start the new `FlameModManager.exe` and agree to the update. Code mods made for 0.4.0 have to be replaced by their versions for 0.5.0;
the manager names them. Resource packs and settings stay.

The manager checks every mod before it enables it, names mods that do not go together, and puts every file back that was replaced:
[how it works](#how-it-works), and [which mods go together](#mod-compatibility-and-load-order).
The loader can also be [installed by hand](release/loader/README.txt). The [README](release/player/README.txt) of the download says more, the
[known limitations](release/common/KNOWN_LIMITATIONS.txt) what was tested.

You need Dungeon Keeper II 1.7 (tested: the English GOG and Steam editions) and Windows 10 or 11.

**A code mod is a program with all the rights you have on your computer. Install only mods from people you trust.**

## How it works

Four things work together:

| | What it does |
|---|---|
| **Flame**, by DiaLight | makes Dungeon Keeper II run well on today's computers and corrects many of its mistakes. It is the foundation |
| **Mod Loader** | our extension of Flame. When the game starts, it loads the code mods, connects them to the game and stops the start if they cannot work together |
| **Mod Manager** | the program with the window. It installs, checks, sorts and removes mods, and puts replaced files back. While you play it has nothing to do |
| **Mods** | made by anybody, each a ZIP file of its own. They need not know of each other |

A mod can hold one of these parts or several:

| Part | What it is | Example |
|---|---|---|
| **Code** | one or more modules. A module is a DLL file that adds to the game or changes how it behaves | a new computer opponent |
| **Resource pack** | pictures, sounds, texts or models the game uses instead of its own. The originals are not touched | HD textures |
| **Game files** | files for the game's folder. A file that was there before is kept and put back later | a new map |
| **Configurator** | optional: a program, a page or a settings file that opens with "Configure" | a window with the settings of the mod |

Advanced AI Overhaul, for example, is one mod with code, game files and a configurator.

**Many modules run at the same time**, up to 32, from different mods or from the same one. They can do so because there are two ways to
work with the game:

- **Listening.** The Mod Loader announces what happens: a match begins, a key is pressed, the game was saved. Any number of modules can listen to
  the same event, one after the other. Several modules can also share a button of the menus.
- **Replacing.** A module can put its own version in the place of one function of the game, a small piece of the program with one job, such as a
  decision of the computer keeper. **Only one module can replace a particular function.** Different modules can replace different functions.

### Starting the game

| You start | What happens |
|---|---|
| **Start Game** in the Mod Manager | the game starts at once |
| **the shortcut** made by "Create Shortcut" | the same without the manager's window, with the mods enabled at that time and in their order. If something is in the way, the manager opens and says what it is |
| `DKII-DX.exe`, Steam, GOG or an older shortcut | the Mod Manager opens with that game chosen, or comes to the front if it is open |
| **Configure Flame** in the Mod Manager | the settings of window, resolution and more. The game does not start |
| `DKII-DX.exe -skip-launcher` | the game, without any window before it and without the manager's checks |

The program of the game is not changed for this: the Mod Loader, which it loads, opens the manager. If you moved or deleted the manager, a small window
says so and lets you play. After "Remove Everything", `DKII-DX.exe` starts the game as it did before.

**With Steam,** Windows asks for the rights of an administrator at every start; that is Steam's own setting for this game. Steam regards the game as ended once the
Mod Manager opens: it does not count the time you play, and saved games may reach its cloud only at the next start from Steam. With the launch option
`-skip-launcher` (in Steam: Properties, General) it starts the game directly with your mods instead, shows it as running, counts the time and synchronizes
saved games. The checks of the manager are then left out; to change your mods, start `FlameModManager.exe` itself. Steam's overlay does not appear in the game
either way ([known limitations](release/common/KNOWN_LIMITATIONS.txt)).

## Mod compatibility and load order

### What is checked for you

The Mod Manager looks into the files of a mod before it enables it, and explains in words what does not fit:

| It finds | What happens |
|---|---|
| **Two modules replace the same function** of the game | only one of the two mods can be enabled. The manager offers to exchange them |
| **Two modules have the same id** (the name a module is known by) | the same. Usually it is one module in two mods |
| **Two mods bring the same game file** | the same |
| **A conflict declared by an author** | the same. One of the two authors is enough |
| **A mod that is needed is missing or too old** | the mod cannot be enabled. If the needed mod is installed and only switched off, the manager offers to enable both |
| **A module was built for another version of the Mod Loader** | the mod cannot be enabled. It needs a version made for your loader |
| **Two resource packs bring the same file** | no conflict: both stay enabled, and the order decides (see below) |

The Mod Loader checks the modules once more when the game starts: the version they were built for, their ids and the functions they replace. If
something is wrong, it names the modules and the game does not start. This also protects those who install mods by hand. Dependencies, declared
conflicts and game files are checked by the Mod Manager only.

### Examples

| Together | Works? | Why |
|---|---|---|
| Advanced AI Overhaul, the texture pack Quuz_HD, Match Log and Welcome | **Yes** | the four in the screenshots: three code mods that replace no function in common, and a resource pack |
| Match Log and Welcome | **Yes** | both listen for the beginning of a match. Any number of modules may |
| A pack with HD textures and a pack with new sounds | **Yes** | they bring different files |
| Two texture packs that both bring a new picture of the same wall | **Yes, the order decides** | the picture of the higher pack is used. All other pictures of both packs are used, too |
| Two mods with a new computer opponent that replace the same function | **No** | a function can have only one replacement |
| Two mods that both bring the map `MyMap.kwd` | **No** | there is room for one file of that name |
| A mod that needs "Base Pack 2.0", while 1.5 is installed | **No**, until you update | the needed mod is too old |
| A code mod built for another version of the Mod Loader | **No** | a module fits exactly one version |

### Load order

The list in the Mod Manager is the load order. Drag a row to change it.

- **Resource packs:** the game looks through them from top to bottom and takes the first file it finds. **The higher pack wins**, file by file. Files
  are not mixed: of two versions of one picture you see one.
- **Code:** modules are started from top to bottom, and hear of what happens in that order. Only the end of the game is announced in reverse.
- **Dependencies:** a module that another mod needs is always started first. The manager moves it up by itself, wherever you put the two.
- **Added by hand:** modules and resource packs that the Mod Manager did not install come after those in the list.

For most mods the order makes no difference. It matters when two resource packs bring the same file, or when an author says so.

**Why does another order not help when two mods replace the same function?** Resource packs lie on top of each other, so there can be a first and a
second. A replaced function has one place, and one version has to stand in it. Whatever the order, the other mod would lose a part it relies on and
might do anything from nothing to damaging a saved game. So the Mod Loader does not choose silently: you choose one of the two mods. An author can often
solve it for good by listening to an event instead of replacing the function.

### What no check can find

"All enabled mods are compatible" means: none of the problems above was found. It does not promise that the mods make sense together. **Conflicts of
meaning cannot always be detected**, for example:

- One mod makes creatures cheaper, another makes gold scarcer. Each works, but together the balance is lost.
- Two mods use the same key.
- Two mods change the same number in the game through different functions, and one undoes what the other did.
- One mod brings a file as a game file, another the same file in a resource pack. The game uses the one of the resource pack.
- A mod is simply faulty. Modules are not isolated from each other: one can crash the game.

If something is strange, disable half of your mods and try again; that finds the culprit quickly. Then tell its author. An author who knows of
such a conflict can declare it, and from then on the manager names it.

### For authors

- Prefer an event to a replacement: it goes together with every other mod. List the functions your module replaces in its description.
- `requires` and `conflicts` in `mod.json` name other mods, `requires` also the oldest version that will do. Declare only what the manager
  cannot see by itself.
- Modules cannot call each other, also not within one mod.
- All details: [the archive of a mod and `mod.json`](release/kit/MOD_FORMAT.md), [first steps](release/kit/README.md) and
  [the guide](release/kit/GUIDE.md) of the developer kit, and [the interface itself](module_api/flame_module.h).

### What is there and what is not

Everything above is part of version 0.5.0. These are **not**:

| | State |
|---|---|
| **New creatures and new rooms** | Not implemented. Mods can change the behaviour and the look of what the game has, but there is no interface for adding a creature or a room of a new kind. That is a subject for future research, without a promise or a date |
| **Code mods in multiplayer games** | Not supported and not tested. Nothing checks that all players have the same mods, and different ones can make the players' games drift apart. Do not use code mods there |
| **Finding, downloading and updating mods** | Not implemented. You download a mod yourself and install its ZIP file |

What was tested and what was not is in the [known limitations](release/common/KNOWN_LIMITATIONS.txt).

## For mod developers

- A **resource pack** needs only a ZIP file: [the archive of a mod](release/kit/MOD_FORMAT.md).
- A **code mod** needs the developer kit, `FlameModLoader-0.5.0-developer-kit.zip` in the releases, and Visual Studio 2022 with C++.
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
| `docs` | building, the releases and their source ([0.5.0](docs/RELEASE_0.5.0.md), [0.4.0](docs/RELEASE_0.4.0.md)), [files of the game in the history](docs/GAME_FILES.md) |

| Branch | |
|---|---|
| `mod-loader` | this project |
| `main` | Flame as DiaLight publishes it, unchanged |
| the others | single changes proposed to Flame, each on its own on top of `main`; they are not part of the Mod Loader |

## State of the project

With version 0.4.0, the first public release, the project did what it set out to do. Version 0.5.0 brings what its users asked for since. Whether and
where it goes on depends on them: mods, translations, reports and pull requests are welcome.

## Licence and thanks

There is no single licence for this repository: [LICENSE.md](LICENSE.md). What we wrote as works of our own (the Mod Manager, the module header, the
kit, the documentation, the examples) is under the [MIT licence](release/common/LICENSE.txt). It does not cover Flame, whose repository names no
licence. DiaLight allowed us in writing to use Flame freely and supports this fork; that is a permission for this project, not a licence for others.
The libraries inside keep their own licences, see [the notices](release/common/NOTICES_LOADER.txt).

Dungeon Keeper II is a game by Bullfrog Productions and Electronic Arts, who have nothing to do with this project. The downloads and this branch
contain no program or data file of the game. **The history inherited from Flame does**: [docs/GAME_FILES.md](docs/GAME_FILES.md) names every one.
