FLAME MOD LOADER 0.5.0 - the loader without the Mod Manager
===============================================================

The Mod Manager does all of this for you. Read on only if you would rather do it by hand. You can change your mind later: the Mod
Manager recognises a loader installed this way. Keep PATCH.dll.original for that; it is the game's own file.

INSTALL
  1. Use a copy of the game. In it, rename the game's own PATCH.dll to PATCH.dll.original.
  2. Copy PATCH.dll and the folder "flame" from the folder "loader" of the download into the folder that holds DKII-DX.exe.
     If that folder already has a "flame" folder (Flame, or a mod built on it), use a fresh copy of the game.
  3. Start DKII-DX.exe. The main menu says "V1.7 Flame Mod Loader 0.5.0".

  DKII-DX.exe opens Flame's own small window; "Play" starts the game. Once the Mod Manager has looked after this game, DKII-DX.exe opens
  the manager instead. "DKII-DX.exe -skip-launcher" starts the game directly, without either.

MODS
  - A code mod: put its DLL into flame\modules. To remove it, delete it there.
  - A resource pack: put its folder into flame\resources and name it in flame\config.toml:  alt-resources = "one;two"
    The first one goes before the others.
  - Settings: flame\config.toml, one table for each module, for example [modules.match-log].
  - If a module does not fit, or two modules replace the same function of the game, a message names them and the game does
    not start. The same messages, in English, are in flame\latest.log.

REMOVE
  Delete PATCH.dll and the folder "flame", and rename PATCH.dll.original back to PATCH.dll.

This is a modified build of Flame f6e2a3d by DiaLight (https://github.com/DiaLight/Flame), not an official one. Please do not report
its problems to DiaLight. KNOWN_LIMITATIONS.txt and NOTICES.txt lie beside this file.
