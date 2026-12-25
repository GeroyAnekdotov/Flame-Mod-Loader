# Release 0.5.0 and its source

## The downloads

Built on 2026-12-25 with Visual Studio 2022's compiler 14.44 and the Windows SDK 10.0.26100.

| File | SHA-256 |
|---|---|
| `FlameModLoader-0.5.0.zip`, for players | `b2e330a18b06a04ee6ebe48b55b399899a062a04f0dd8aaadd02189c4e9280a1` |
| `FlameModLoader-0.5.0-developer-kit.zip`, for mod developers | `01b67469301ae786663c2ff0369fcfe6421fdca67a236b7df343ae5a7b6e8871` |

`SHA256SUMS.txt` in the release holds the same. The archives "Source code" beside them are made by GitHub from the tag `v0.5.0`; players do not need them.

## Which source they were built from

| Commit | |
|---|---|
| `f6e2a3d385bf2e6e95dc70cab88aa387bb7659d9` | Flame by DiaLight, on which everything is based |
| the commits of [0.4.0](RELEASE_0.4.0.md) | our changes up to then |
| `b806d26294cc58956fecc29558fab9ae0c702714` | the changes of the loader for 0.5.0: **the source the DLLs of 0.5.0 were built from**, without the files of the original game |
| the tag `v0.5.0` | adds the changes of the Mod Manager, the developer kit's texts, and these documents |

**The release calls itself build `4e6f18a`**, in the main menu, in `flame\latest.log` and in the kit. That is the revision of the same source in the repository
it was developed in, which is not public because it also holds other, private projects.

## How this was checked

The loader was built from a fresh clone of the commit `b806d26` with `Build-Loader.ps1` and an installed game, by the same compiler, and compared with the published files:

| | Result |
|---|---|
| `PATCH.dll`, `flame\Flame.dll`, `flame\DKII.dll` | the same size. Apart from the name of the revision they differ in 14, 27 and 4 bytes, about as many as in 0.4.0, where they were the time of the build and the numbers that identify the debug information and the revision |
| `flame\text\en.toml` | identical |
| the `sdk` folder of the kit, 897 files | the same files; the only differences are the name of the revision, line ends in one file, and `dkii.lib`, which has the same size and holds time stamps |

A build of your own still counts as a different one, because of its revision: modules for the published 0.5.0 do not load in it ([BUILDING.md](BUILDING.md)).

What was tested with 0.5.0, and what was not: [known limitations](../release/common/KNOWN_LIMITATIONS.txt). What it brings: [CHANGELOG.md](../CHANGELOG.md).
