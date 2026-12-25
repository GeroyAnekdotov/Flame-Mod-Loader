# Changelog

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
