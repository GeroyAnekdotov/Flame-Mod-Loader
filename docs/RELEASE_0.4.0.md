# Release 0.4.0 and its source

## The downloads

Built on 2026-12-25 with Visual Studio 2022's compiler 14.44 and the Windows SDK 10.0.26100.

| File | SHA-256 |
|---|---|
| `FlameModLoader-0.4.0.zip`, for players | `f0ca6da8cf09ffdf868e6b2caf31fcc76aa766ed996c469e72efa6b4f03096de` |
| `FlameModLoader-0.4.0-developer-kit.zip`, for mod developers | `24c37e76acfaacbac7d7068bed9865aba815e5ad68be8dd369d93b0f71bac461` |

`SHA256SUMS.txt` in the release holds the same. The archives "Source code" beside them are made by GitHub from the tag `v0.4.0`; players do not need them.

## Which source they were built from

| Commit | |
|---|---|
| `f6e2a3d385bf2e6e95dc70cab88aa387bb7659d9` | Flame by DiaLight, on which everything is based |
| `7ac5427d6af1fcf066140f3545c72949eb04f20b` | our changes: **exactly the files the DLLs of 0.4.0 were built from**, Git tree `6d7227a09572cb6b62fe534911cbee7ab6099c65` |
| the next one | removes the files of the original game; the build takes two of them from an installed game instead |
| the tag `v0.4.0` | adds the Mod Manager, the developer kit's texts and examples, and these documents |

**The release calls itself build `6f18ca9`**, in the main menu, in `flame\latest.log` and in the kit. That is the revision of the same files in the repository
they were developed in. That repository is not public, because it also holds other, private projects; its commits are summed up here in one.

## How this was checked

The loader was built from a fresh clone of this branch with `Build-Loader.ps1` and an installed game, by the same compiler, and compared with the published files:

| | Result |
|---|---|
| `PATCH.dll`, `flame\Flame.dll`, `flame\DKII.dll` | the same size. Apart from the name of the revision they differ in 13, 31 and 6 bytes, which are the time of the build and the numbers that identify the debug information and that revision. Code and data are the same |
| `flame\text\en.toml` | identical |
| the `sdk` folder of the kit, 897 files | the same files; the only differences are the name of the revision, line ends in one file and time stamps in `dkii.lib` |

So removing the files of the game changed nothing in the result. A build of your own still counts as a different one, because of its revision: modules for the
published 0.4.0 do not load in it ([BUILDING.md](BUILDING.md)).

What was tested with 0.4.0, and what was not: [known limitations](../release/common/KNOWN_LIMITATIONS.txt). What it brings: [CHANGELOG.md](../CHANGELOG.md).
