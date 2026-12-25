# Changelog

## 0.5.0

- **The Mod Manager opens when you start the game:** `DKII-DX.exe`, started directly, by a shortcut or by a shop, opens it with that game chosen. "Start Game" and
  "Configure Flame" go on from there without coming back. Only one window at a time. If the manager was moved or deleted, Flame's own window opens and says so. `DKII-DX.exe` itself is not changed,
  and after "Remove Everything" it starts the game as before. Suggested by Impboy.
- **Create Shortcut:** a shortcut on the desktop that starts the game directly with the enabled mods, after the same checks as "Start Game". If they find something, the Mod Manager opens and says what.
- **The main menu in high resolution:** `menu-res` can be any mode of the screen from 640x480 up. The menu keeps its layout and is drawn at that size.
- **Configure Flame** no longer shows the resource packs, and saving there leaves them alone: the Mod Manager looks after them. Flame's own window, opened without the manager, is unchanged.
- **Corrected:** a crash at the start of a match with the software renderer (an uninitialized field); a crash right after the start if the program that started the game had just ended (Flame took a
  console for available that was not).
- **For mod developers:** module interface 3 is unchanged, but modules have to be built again. Flame implements 24 more functions of the game, all of the menu and its drawing; the guide lists them.

## 0.4.0

The first public release.

- **Mod Manager:** choose the game, and the loader is installed by itself; an update is offered with a list of the mods it would disable. Install mods from ZIP files, enable and disable them, see what does not go together, remove everything
  again, start the game.
- **Load order:** drag the mods into the order in which the game takes them; what a module needs is always started before it.
- **Compatibility** at a glance: a line in green, yellow, red or grey beside "Start Game", with the details behind it.
- **Actions** of a mod, by its button or a right click: settings, readme, website, everything known about it, enable, disable, remove.
- **Configure Flame:** opens the settings of the game itself from the Mod Manager; **Start Game** starts the game without that window.
- **Configure** opens the program, page or file for its settings, whether the mod brings it or it came in an archive of its own; the player's settings are kept
  apart from the mod.
- **Loaded mods** in the main menu: modules and resource packs, versions, and whether they are really loaded.
- **Window size:** the option `window-size` (for example `fit`) fits the game's window to the screen and keeps its proportions.
- **Mod Loader**, based on Flame `f6e2a3d`: several code mods as DLLs of their own in one game, module interface 3, for every compiler of Visual Studio
  2022. A set of modules that cannot run is refused with a message before anything is changed.
- **Corrections beside the modules:** computer keepers of a loaded game stay the saved ones; the Game Speed of the Skirmish lobby is
  remembered; no crash at the edge of the map; creatures are called back within the radius of the original game.
- **Developer kit** with guide, build script and three examples; a format for mod archives.
