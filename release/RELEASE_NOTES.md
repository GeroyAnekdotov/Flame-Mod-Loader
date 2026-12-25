**Players:** download `FlameModLoader-0.5.0.zip`, unpack it into a folder of its own, start `FlameModManager.exe`. Three example mods are included.
**Mod developers:** `FlameModLoader-0.5.0-developer-kit.zip` has headers, a guide, a build script and three examples with source.

## New in 0.5.0

- **The Mod Manager opens when you start the game.** `DKII-DX.exe`, started by a double click, from Steam, from GOG or by an old shortcut, opens the Mod Manager with that
  game chosen. "Start Game" then starts the game itself. Suggested by Impboy.
- **Create Shortcut:** a new button puts a shortcut on your desktop that starts the game directly, with the enabled mods. If something is in the way, the Mod Manager opens and
  says what it is.
- **A sharp main menu:** "menu-res" can be any resolution of your screen, not only 640x480.
- **"Configure Flame" no longer shows resource packs.** The Mod Manager alone looks after them, so the two can no longer disagree.
- **Corrected:** a crash at the start of a match with the software renderer; a crash right after the start if the program that started the game had just ended.

## Updating from 0.4.0

Unpack the new version, start its `FlameModManager.exe`, and agree to the update. **Code mods made for 0.4.0 do not work with 0.5.0:** the manager names them and switches
them off. Get their versions for 0.5.0. For Advanced AI Overhaul 0.9.8 that is `AAO-0.9.8-FlameModLoader-0.5.0.zip` in [its release](https://github.com/GeroyAnekdotov/DK2-Advanced-AI-Overhaul/releases/tag/v0.9.8). Resource packs, settings and the order stay as they are.

## What you need

Dungeon Keeper II 1.7 and Windows 10 or 11. Do not use code mods in network games.

**Tested, on one computer with Windows 11:** the English GOG and Steam editions, whose program and data are the same: every way to start the game, "Play" in Steam included, short Skirmish matches with
a large code mod and a resource pack, the menu in high resolution with the software renderer and Direct3D, "Remove Everything".
**With Steam:** Steam regards the game as ended once the Mod Manager opens, so it does not count the time you play and may synchronize saved games with its cloud only at the next start.
With the launch option `-skip-launcher` (Properties, General) Steam starts the game directly with your mods and does both; tested with "Play" and a match. Steam's overlay does not appear
in the game (`KNOWN_LIMITATIONS.txt`).
**Not tested:** a click on "Play" in GOG Galaxy (what it does was imitated), a game installed by GOG's own installer, the
shops' repair functions, the disc edition, other languages, long matches, whole campaigns.

The programs are not signed, so Windows may warn. `SHA256SUMS.txt` holds the checksums. A code mod is a program with all your rights: install only
mods from people you trust.

The loader is a modified build of [Flame](https://github.com/DiaLight/Flame) `f6e2a3d` by DiaLight, to whom we owe the foundation of all this. It is not
an official Flame: please report problems here. No file of the game is included.

**Source:** this repository is a fork of Flame; the tag `v0.5.0` holds the source, and [docs/RELEASE_0.5.0.md](https://github.com/GeroyAnekdotov/Flame-Mod-Loader/blob/mod-loader/docs/RELEASE_0.5.0.md) says exactly which one the downloads were built from.
