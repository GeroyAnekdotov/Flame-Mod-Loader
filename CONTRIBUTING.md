# Contributing

Reports, translations, mods and code are welcome. The project has no fixed plan after 0.4.0: what you need and bring decides.

## Reports

Please say which edition of the game you have, which mods were enabled, and attach `flame\latest.log` from the game's folder, with the newest
file of `flame\CrashInfo` if the game crashed. Problems of one mod belong to its author. Nothing about this project belongs on
Flame's issue page.

## Branches

- Changes to the Mod Loader or the Mod Manager start from `mod-loader`, and pull requests go to **`mod-loader` of this repository**. GitHub offers
  DiaLight's Flame as the target of a fork's pull request: please change that.
- `main` is Flame as DiaLight publishes it. Nothing of ours goes there.
- A correction of Flame itself that has nothing to do with modules belongs to [Flame](https://github.com/DiaLight/Flame): a branch of its own from
  `main`, one topic, no file of this project. The other branches here are such proposals; they are independent of each other.

## Translations

- The Mod Manager: copy `manager\text\en.toml` to `<language>.toml` beside it, for example `de.toml`. The rules are at its head. To see the result, put the
  file into the folder `text` beside the program and start it.
- The loader's own messages: the same with `flame\text\en.toml` in the game's folder. Its source is `tools\flame_loader\text\en.toml`.

## The Mod Manager

It builds with the C# compiler that is part of Windows, so the language is C# 5: [docs/BUILDING.md](docs/BUILDING.md).

- `Game.cs` holds every decision and every change of a file, `Archive.cs` reads mods, `ModuleFile.cs` DLLs, `MainForm.cs` only shows and asks.
- `Game.Plan` says what the loader needs and changes nothing; `CarryOut` does it. The window asks before anything a player could lose.
- Code of a mod is never run or loaded by the manager.
- What the head of `Game.cs` says about the order of changes is what makes a cut-off repairable. The tests cut the work off before every
  single change of a file.
- Every text is in `en.toml`. No text in the code.

The tests need real modules as fixtures: a folder with `loader` (from a release) and `modules`. The head of `manager\tests\ManagerTest.cs` names them.
`alpha`, `beta`, `gamma`, `recorder` and the refused ones are in `manager\tests\modules` as source; build them with the developer kit of the same release.

```
powershell -ExecutionPolicy Bypass -File manager\Build-Manager.ps1 -Test -Fixtures <folder>
```

## The loader

[docs/BUILDING.md](docs/BUILDING.md) says how to build it with your installed game.

- The module interface is `module_api\flame_module.h`. A change there, however small, needs a new interface number.
- Flame's conventions hold: MSVC, x86, C++23, `/Gz`. No C++ library object crosses the boundary of a DLL.
- Change as little as possible in Flame's own files, so that newer versions of Flame can be merged.

## What cannot be taken

- Files of Dungeon Keeper II, or anything made from them. `.gitignore` refuses those that Flame has; a merge from `main` can bring them
  back and must leave them deleted ([docs/GAME_FILES.md](docs/GAME_FILES.md)).
- Code or artwork of others without their permission. Flame has several forks; each has its own author.
- Code under the GPL, for example from KeeperFX: its terms do not go together with those of this repository.

What you contribute to our own parts is under their MIT licence; [LICENSE.md](LICENSE.md) says which parts these are.
