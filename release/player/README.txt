FLAME MOD LOADER & MOD MANAGER 0.5.0
========================================

Several mods for Dungeon Keeper II side by side: code mods and resource packs, switched on and off with a click.

The Mod Loader is a modified build of Flame f6e2a3d by DiaLight (https://github.com/DiaLight/Flame). It is NOT an official Flame:
please report problems on the page you downloaded this from, not to DiaLight and not on Flame's issue page.


YOU NEED
  - Dungeon Keeper II 1.7. Tested with the English GOG and Steam editions; what exactly is in KNOWN_LIMITATIONS.txt. The loader checks
    the program file and says so if yours does not fit.
  - Windows 10 or 11.
  - Microsoft's DirectX 9 runtime. If the game says "Load Flame failed", install the "DirectX End-User Runtimes (June 2010)" from
    Microsoft's site.
  - The game in a folder Windows lets you write to, such as C:\Games. In "Program Files" Windows refuses that.

FIRST STEPS
  1. Unpack the whole archive into a folder of its own, not into the game's folder.
  2. Start FlameModManager.exe. The program is not signed, so Windows may warn: "More info", then "Run anyway".
  3. Choose your game. Installations from Steam and GOG are found by themselves: a single one is offered, of several you choose one
     from the list "Game folder". "Browse" takes any other folder. Only then the Mod Loader is installed into the game you chose; the
     files it replaces are kept.
  4. Click "Install Mod" and choose the ZIP file of a mod, or drop the file onto the list. Three examples are in the folder "mods".
  5. "Configure Flame" opens the settings of the game itself: window, resolution and more. For a window as large as the screen
     allows, write fit into "window-size" there (All options, flame).
  6. Click "Start Game". The game starts at once, with these settings and the enabled mods. From now on DKII-DX.exe, Steam, GOG and
     shortcuts you already have open this program first; see STARTING THE GAME.
     The main menu then says "V1.7 Flame Mod Loader 0.5.0" at the bottom left. "Loaded mods" at the bottom right opens a list of
     the mods and resource packs, their versions, and whether each of them is really in the game.

STARTING THE GAME
  - "Start Game" here starts the game itself.
  - DKII-DX.exe, started in any other way (by a double click, from Steam or GOG, by a shortcut you already had), opens this program with that
    game chosen. If the program is open already, its window comes to the front. Options of the shortcut or the shop are passed on.
    For Steam the game has ended at that moment: what that means, and how to avoid it, is in KNOWN_LIMITATIONS.txt.
  - "Create Shortcut", beside "Start Game", puts a shortcut on the desktop. It starts this game directly, with the mods that are enabled at that
    time and in their order. It checks the same as "Start Game": if something is in the way, this program opens and says what it is.
  - If you move or delete this program, DKII-DX.exe opens Flame's own small window instead and says so. "Play" there starts the game with your
    mods. Start FlameModManager.exe once from its new place, and create the shortcut again, and all is as before.

THE MOD LOADER
  The program looks after it by itself and shows its version below the folder of the game. It asks you only if
  - there is an older version: it says first which of your mods do not work with the new one. If you say no, everything stays as
    it is, and you are asked again the next time.
  - there is another Flame, or something else has changed files of the Mod Loader.
  A newer version than the one of this program is never replaced. If you have installed the Mod Loader by hand, it is recognised.

MODS
  - The check mark in front of a mod enables or disables it.
  - The program looks into every mod before it enables it. If two mods change the same part of the game, or a mod needs another
    one or was made for another version of the loader, it says so and names them. It never enables a set that cannot start.
  - The line beside "Start Game" says how the mods stand together: green, all enabled mods are compatible; yellow, a warning or a
    mod that cannot be enabled; red, something has to be solved before the game can start; grey, no game is chosen or the check
    is still running. Click it for the details.
  - The list is in the order in which the game takes the mods. Drag a row with the mouse to move it, or press Alt+Up and Alt+Down.
    Code is started from top to bottom; a mod that another one needs always stays before it. Two resource packs may bring the
    same file. That is no mistake: the one higher in the list is used. "Configure Flame" does not
    show resource packs: they are looked after here.
  - "Actions" in the row of a mod, or a right click on it, shows what can be done with it: its settings, readme and website,
    everything known about it, enable or disable it, remove it.
  - Existing resource packs for Flame work as they are: pack the folder of the pack (the one that holds "Data") as a ZIP file.
  - "Configure" among the actions opens the settings of a mod: a program or a file that belongs to it. Mods that have none do not
    show it. Such a program may also come as a ZIP file of its own: install it like a mod, and "Configure" appears at the mod it
    is for. It is removed together with the mod, or alone with "Remove Configurator".
  - Settings are kept in flame\settings in the game's folder. They stay when you update, disable or remove the mod.
  - Mods with simple settings have them in flame\config.toml instead, in a table such as [modules.match-log], after the first start.
  - A code mod, and a program behind "Configure", is a program with all the rights you have on this computer. The loader checks whether it fits, not whether it means
    well. Install only mods from people you trust.
  - Do not use code mods in network games: nothing checks that all players have the same ones.

THE EXAMPLES
  match-log.zip    writes gold, mana, creatures and land of every keeper into a table for a spreadsheet, one file for each match, in
                   flame\match_log of the game's folder. F11 sets a mark. It only reads and changes nothing in the game.
  welcome.zip      greets you at the beginning of every match. "Configure" changes the text.
  my-mod.zip       the template of the developer kit. It does nothing you could see; it is there to try two mods together.

RESOLUTION OF THE MAIN MENU
  "menu-res" in "Configure Flame" (All options, flame) may be any mode of your screen now, such as 1920x1080. The menu keeps its layout and is drawn
  sharply at that size. "game-res" is the resolution of matches; the two do not depend on each other.

REMOVE
  "Remove Everything" takes the loader and all mods out and puts every file back that was replaced, also another Flame that was
  there before. What stays: settings in flame\config.toml and flame\settings, files that mods wrote themselves, and your saved games. Saved games made
  with Flame do not work in the game without Flame, nor the other way round.
  DKII-DX.exe then starts the game as it did before. Delete a shortcut made here yourself.
  Afterwards no game is chosen; the Mod Loader comes back only if you choose the folder again.
  To be rid of this program, too, delete its folder. It remembers the folder of your game in %APPDATA%\FlameModManager.

IF SOMETHING GOES WRONG
  - The game does not start and a message names a mod: disable that mod.
  - Files of the Mod Loader that are missing, or were put back by the repair function of GOG or Steam, are repaired when you start
    this program or click "Start Game".
  - For a report: flame\latest.log, and flame\CrashInfo if the game crashed, from the game's folder.

FOLDERS HERE
  loader    the files the manager puts into the game. loader\flame\modloader\README.txt says how to install them by hand.
  mods      the examples
  text      the texts of the program. en.toml says how to translate it.
  KNOWN_LIMITATIONS.txt, NOTICES.txt, LICENSE.txt    what was tested; whose work is inside; the licence of our part

Dungeon Keeper II is a game by Bullfrog Productions and Electronic Arts. This archive contains no file of the game, and they have
nothing to do with it.
