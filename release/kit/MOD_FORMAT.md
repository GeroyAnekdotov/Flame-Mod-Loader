# The archive of a mod

The Mod Manager installs mods from ZIP files. This is format 1.

```
my-mod.zip
├── mod.json        who and what the mod is
├── modules\        code: DLLs built with the developer kit
├── resources\      a resource pack: Data\..., DK2TextureCache\...
├── game\           files for the game's folder, for example Data\editor\maps\MyMap.kwd
├── configurator\   a program or a page of yours that changes the settings of the mod
├── settings\       the settings files the player begins with
└── readme.txt      what "View README" opens; .md, .html and .pdf work, too. The manager keeps any other file as well
```

`mod.json` lies at the top of the archive, or everything lies in one folder. A mod needs at least one of the folders
`modules`, `resources` and `game`. An archive that holds only a configurator is described [below](#a-configurator-of-its-own-archive).

## mod.json

```json
{
    "format": 1,
    "id": "my-mod",
    "name": "My Mod",
    "version": "1.2",
    "author": "Somebody",
    "description": "What it does, in one or two sentences.",
    "website": "https://example.org",
    "readme": "docs/manual.html",
    "license": "MIT",
    "loader": "0.4.0",
    "requires": ["other-mod", {"id": "base-pack", "version": "2.0"}],
    "conflicts": ["rival-mod"],
    "configurator": {"entrypoint": "configurator/my_settings.exe"}
}
```

| Field | | |
|---|---|---|
| `format` | needed | the number 1 |
| `id` | needed | 1 to 32 characters of `a-z 0-9 _ - .`, beginning with a letter or digit. It never changes: a new archive with the same id is an update. For a mod with one module, use the id of the module |
| `name`, `version` | needed | for people. Versions are also compared: 1.10 is newer than 1.9 |
| `loader` | | the version of the Mod Loader the modules were built for. Only for the message a player sees when they do not fit; whether they fit is read from the DLL |
| `author`, `description`, `license` | | shown to the player. `license` is its name, for example MIT |
| `website` | | what "Visit Website" opens; only addresses that begin with `https://` or `http://` |
| `readme` | | what "View README" opens: a `.txt`, `.md`, `.html`, `.htm` or `.pdf` file of the archive, its path with `/`. Not needed for a `readme` with one of these endings beside `mod.json`: that one is found |
| `requires` | | ids of mods that have to be enabled too, with the oldest version that will do |
| `conflicts` | | ids of mods that do not work together with this one. One side is enough |
| `configurator` | | what "Configure" opens, see [Settings](#settings) |
| `for` | | only in an archive that holds nothing but a configurator |

Anything else in `mod.json` is ignored.

Declare a conflict only for what the manager cannot see. It finds by itself: two modules that replace the same function of the game, the
same module twice, two mods that bring the same file for the game's folder, and modules built for another loader.

## Modules, resources, game

**modules** holds the DLLs directly, without folders. All of them are loaded together with the game. What a module is and how to
build one: [the developer kit](README.md). `build.cmd` of the kit packs the finished mod as such an archive.

The modules are started in the order of the player's list, which a player can change by dragging. A module that is named in `requires` is
always started before the one that names it.

**resources** works like the resource packs of Flame: the game takes a file from here instead of its own, and the original stays as
it is. Only the folders `Data` and `DK2TextureCache` may be in it, laid out as in the game. If two enabled packs bring the same file,
the one higher in the list is used, and the player can drag the rows. Prefer this folder to `game` wherever it works.

**game** is for what `resources` cannot do, such as files that are new in a folder the game lists. A file that is already there is kept and
put back when the mod is disabled or removed. Two mods cannot bring the same file. Not allowed: the folder `flame`, saved games
and settings.

Programs (`.exe`, `.dll`, scripts, shortcuts) are refused everywhere except for the DLLs in `modules` and, if `mod.json` declares a
configurator, `.exe`, `.dll` and `.js` in `configurator`.

## Settings

A mod has to work without any of this. For a few numbers and switches use the options of a module (kit, `GUIDE.md`): they are in
`flame\config.toml`, and you write no program. For more, let the player open something with **Configure**. The Mod Manager shows
it among the actions of every mod that has a configurator, and of no other. What opens is up to you:

| `"entrypoint"` | What happens |
|---|---|
| `configurator/anything.exe` | your program starts, written in any language, with any window |
| `configurator/anything.html`, `.htm`, `.pdf`, `.md`, `.txt` | the document opens in the player's program for it. A page cannot write files by itself: use it to explain, or to make a text to copy |
| `settings/anything.ini`, `.toml`, `.json`, `.cfg`, `.conf`, `.xml`, `.yaml`, `.yml`, `.txt`, `.csv`, `.properties` | the player's copy of this file opens in their editor: a configurator without a line of code |

The path is relative to the archive, with `/`. Only a file that is in the archive can be named; there are no arguments and no commands. Nothing of
a mod is started when it is installed, looked at or enabled, only when the player chooses "Configure". It gets the player's own rights, never
those of an administrator.

**The player's settings are in `<game>\flame\settings\<id>`.** That folder is the mod's own:

- The files of your folder `settings` are copied there when the mod is enabled and when "Configure" is clicked, each only if it is missing.
- The Mod Manager never overwrites or deletes anything there: not at an update, not when the mod is disabled or removed, and not with "Remove
  Everything". A file that a new version of the mod adds is put beside the old ones. If the meaning of a setting changes, your program or
  module has to cope with the old file.
- The module reads it as `flame\settings\<id>\...`: the current folder of the running game is the game's folder. It must have defaults of its own for
  a missing or damaged file.
- Settings, not `modules`, `resources` or `game`: those folders are replaced as a whole by the next version.

A program is told where it is by these variables of its environment. Its working folder is its own.

| | |
|---|---|
| `FLAME_MOD_SETTINGS` | the settings folder of the mod it configures. It exists. Write only here |
| `FLAME_MOD_ID`, `FLAME_MOD_VERSION` | the mod it configures |
| `FLAME_MOD_FOLDER` | the installed mod as unpacked from the archive, to be read only |
| `FLAME_GAME_FOLDER` | the game's folder |

The manager does not wait for the program and does not know what it does. While it runs, its mod cannot be updated or removed. If the player can change
settings during a match, say when the mod reads them.

A complete small example, module and program: `examples\with_settings` of [the developer kit](README.md). `build.cmd` packs both.

### A configurator of its own archive

It may also come separately, later, or from somebody else. The archive then holds `mod.json` and `configurator`, and names the mod it belongs to:

```json
{
    "format": 1,
    "id": "my-mod-settings",
    "name": "Settings for My Mod",
    "version": "1.0",
    "for": {"id": "my-mod", "version": "1.2", "below": "2.0"},
    "configurator": {"entrypoint": "configurator/my_settings.exe"}
}
```

`version` is the oldest version of the mod it fits, `below` the first one it does not fit any more; both can be left out. The player
installs the archive like a mod, before or after the mod itself. It does not appear in the list and there is nothing to enable: as soon as both are
there and the versions fit, the mod has "Configure" among its actions. A separate configurator goes before the one the mod brings. The variables
name the mod, not the configurator, so the settings are the same ones. The configurator is removed together with its mod, or alone with
"Remove Configurator". A mod cannot require it: say in your description that it is optional.

## Archives without mod.json

Two kinds are recognised, so that mods made before the manager can be used:

- a single module DLL, with or without other files: name and version are those of the module;
- a single resource pack: the folder that holds `Data` or `DK2TextureCache`. Its name becomes the name of the mod. Author, version and
  description are taken from Flame's `resource.toml`, if the pack has one.

A readme beside them is found, too.
