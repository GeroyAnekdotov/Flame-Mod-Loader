Several mods for Dungeon Keeper II side by side, switched on and off with a click.

**Players:** download `FlameModLoader-0.4.0.zip`, unpack it into a folder of its own, start `FlameModManager.exe`. Three example mods are included.
**Mod developers:** `FlameModLoader-0.4.0-developer-kit.zip` has headers, a guide, a build script and three examples with source.

- Choose your game: installations from Steam and GOG are found by themselves. The Mod Loader is installed into the one you choose and kept in order.
- Install mods from ZIP files, enable and disable them, and see what does not go together before the game starts.
- One coloured line says whether the enabled mods are compatible; a click shows the details.
- Drag mods into the order in which the game should take them.
- "Start Game" starts the game at once; "Configure Flame" opens the settings of window and resolution.
- Open the settings of a mod with "Configure" among its actions, if its author made a program or file for them. Your settings survive updates.
- See in the game's main menu what is really loaded.
- Existing resource packs for Flame can be used, too.
- "Remove Everything" puts every replaced file of the game back.

You need Dungeon Keeper II 1.7 and Windows 10 or 11. Do not use code mods in network games.

**Tested, on one computer with Windows 11:** the English GOG and Steam editions, whose program and data are the same. With both: installing, a start from the Mod
Manager, short Skirmish matches with mods and a resource pack, "Remove Everything". With the Steam edition also saving and loading with this version. The Mod Manager found a real Steam installation by itself.
**Not tested:** finding a game installed by GOG's own installer (made-up entries only; "Browse" always works), starting the game from Steam or GOG Galaxy,
Steam's overlay, the shops' repair functions with mods installed, the disc edition, other languages, long matches, whole campaigns.

The programs are not signed, so Windows may warn. `SHA256SUMS.txt` holds the checksums. A code mod is a program with all your rights: install only
mods from people you trust.

The loader is a modified build of [Flame](https://github.com/DiaLight/Flame) `f6e2a3d` by DiaLight, to whom we owe the foundation of all this. It is not
an official Flame: please report problems here. No file of the game is included.

**Source:** this repository is a fork of Flame; the tag `v0.4.0` holds the source, and [docs/RELEASE_0.4.0.md](https://github.com/GeroyAnekdotov/Flame-Mod-Loader/blob/v0.4.0/docs/RELEASE_0.4.0.md) says
how it belongs to these files. The archives "Source code" below are made by GitHub and are not needed for playing or for writing mods.

## Screenshots

**The Mod Manager with several active mods**

![Flame Mod Manager with four enabled mods and the line "All enabled mods are compatible"](https://raw.githubusercontent.com/GeroyAnekdotov/Flame-Mod-Loader/40c0e3fcfd797798971a3fbd9afe0c053a74dfa0/docs/screenshots/1-mod-manager.png)

**The actions of a mod, and the configurator of Advanced AI Overhaul (AAO)**

![The menu "Actions" of a mod in front of AAO's settings window](https://raw.githubusercontent.com/GeroyAnekdotov/Flame-Mod-Loader/40c0e3fcfd797798971a3fbd9afe0c053a74dfa0/docs/screenshots/2-actions-and-aao-configurator.png)

**"Loaded mods" in the game's main menu**

![The list of loaded mods in the main menu of Dungeon Keeper II](https://raw.githubusercontent.com/GeroyAnekdotov/Flame-Mod-Loader/40c0e3fcfd797798971a3fbd9afe0c053a74dfa0/docs/screenshots/3-loaded-mods.png)

**A Skirmish match with AAO, its Observer HUD and the Quuz HD textures**

![A dungeon with HD textures and the Observer HUD in the upper right corner](https://raw.githubusercontent.com/GeroyAnekdotov/Flame-Mod-Loader/40c0e3fcfd797798971a3fbd9afe0c053a74dfa0/docs/screenshots/4-skirmish-aao-quuz-hd.png)

The HD textures are the texture pack Quuz_HD by **Quuz**. AAO and Quuz_HD are separate mods and not part of these downloads.
