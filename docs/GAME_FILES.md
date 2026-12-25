# Files of the original game in the inherited history

**The branch `mod-loader` contains no program or data file of Dungeon Keeper II**, and neither do the downloads. This fork keeps Flame's whole history, and there are
such files in it. They came with Flame's first public commit and with later ones, not from us. They belong to Bullfrog Productions and Electronic Arts,
and no licence or permission named in this repository covers them.

They are reachable through

- the older commits of `mod-loader`: Flame's up to `f6e2a3d`, and our first one on top of it, `Flame Mod Loader 0.4.0: the changes to Flame`, which keeps the
  tree exactly as 0.4.0 was built from it. The commit after it removes them;
- the branch `main` and the branches with proposals to Flame, in their current files as well: they are Flame's own tree, and removing the files there is DiaLight's decision;
- Flame's own tags, if they are copied here.

We did not rewrite the history: it is DiaLight's record of the work, and every fork of Flame shares it. A clone of only the current state has none of these files:

```
git clone --depth 1 --branch mod-loader https://github.com/GeroyAnekdotov/Flame-Mod-Loader.git
```

## Files of the game, unchanged

| File | Bytes | Git blob | SHA-256 | In Flame since | In Flame today |
|---|---|---|---|---|---|
| `libs/dkii_exe/DKII.EXE`, the game's program | 2,977,280 | `634057aa147e` | `e99818fbe9ad337a…` | `aff1870`, 2024-07-19 | yes |
| `libs/qmixer_dll/QMIXER.DLL` | 198,656 | `7c3ad1d855e0` | `460292fe61a75996…` | `aff1870`, 2024-07-19 | yes |
| `libs/weanetr_dll/WEANETR.dll` | 142,848 | `84da74f7935c` | `fafd6e306432d245…` | `aff1870`, 2024-07-19 | yes |
| `resources/packed_icon.ico`, the icon in the game's program | 11,478 | `652cd52b8aab` | `9d7ed6d026e1e2f3…` | `aff1870`, 2024-07-19 | yes |
| `resources/PatchSoundByQuuz/creature_maidenSFX.map`, the same file as the game's `creature_elven_archerSFX.map` | 4,346 | `f81ddbec5be4` | `c9bb7a60b73b7a71…` | `cae70bc`, 2024-12-15 | no, removed in `89fcb13`, 2025-11-30 |

The two DLLs and the sound map are byte for byte those of the GOG edition. `DKII.EXE` differs from that edition's file in seven bytes of its header and lacks 10,240 bytes at the end.

## Files made from files of the game

| Files | Git blobs | In Flame | |
|---|---|---|---|
| `resources/PatchEditorByQuuz/Graphics/TerrainIcons.bmp`, `KeeperSpellIcons.bmp`, with `maps/Thumbnails/MapColours.png` | `a7d80785facf`, `160c464635bf`, `531fda039c07` | since `cae70bc`, 2024-12-15; still there | pictures for the game's level editor, corrected by Quuz. The first two show artwork of the game |
| `resources/PatchSoundByQuuz/MaidenHW.sdt` | `f3472e8d8e9e` | `cae70bc` to `89fcb13` | sounds, put together by Quuz; parts are the same as in the game's `ElvenArcherHW.sdt` |
| `resources/PatchLevels170/*.kld`, 15 files | see below | `617d92a`, 2024-10-11, to `89fcb13` | corrected versions of the variables of 15 levels of the campaign |

The 15 levels: `Level9`, `Level10`, `Level13`, `Level14`, `Level15a`, `Level19`, `Level20`, `level5`, `level7`, `level11A`, `level11B`, `level11C`, `level12`, `level15b`, `level18`,
each with `Variables.kld`. `git ls-tree -r 617d92a resources/PatchLevels170` lists them with their blobs.

## Binary files that are not the game's

`libs/dinput_dll/dinput.dll` is Microsoft's DirectInput from Windows 10 and is still in this branch: Flame's build reads the names of its exports. The libraries in
`libs/microsoft.dxsdk…` are Microsoft's, `resources/DDrawCompat/ddraw.dll` (only in the history, `617d92a` to `9f791f0`) is
[DDrawCompat](https://github.com/narzoul/DDrawCompat) by narzoul. `mapping` holds DiaLight's description of the game's program: names, types and addresses, not its code.

## How this list was made

On 2026-12-25 every file version of the history up to Flame's `033726e`, with all of Flame's tags and the proposals to Flame, 2,340 in all, was compared with the files of an installed
GOG edition: whole files by SHA-256, and all binary files also in blocks of 256 bytes against the game's programs. The files made from the game were found by their
names and looked at one by one. Pieces of the game inside its packed archives (`.WAD`) were not searched for. Flame's source rewrites functions of the game; that is what Flame is, and is
not listed here.
