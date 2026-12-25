# Writing a module

For the Flame Mod Loader 0.5.0, module interface 3. Start with [README.md](README.md). The complete reference is the
header, `sdk\include\flame_module.h`; this guide says how things hang together.

**This is not a stable interface.** A module fits one exact version of the loader. With the next version, build it again.

**Coming from 0.4.0:** the interface is the same, number 3. Build your module again and name `0.5.0` as the loader in `mod.json`. Two things to look at:
[functions Flame implements now](#functions-of-the-menu), if you replace or draw in the menu, and [Testing](#testing-and-finding-mistakes), because `DKII-DX.exe` opens the Mod Manager.

## What a module is

A 32-bit DLL in `flame\modules`. It exports its descriptor and the game functions it replaces, and nothing else. It is
native code in the game's process: it can do whatever the game can, and crash it.

Two ways to change the game, and one to only watch:

| You want to | Use |
|---|---|
| know what happens (a match starts, a tick, a key, a save) | an event. Any number of modules can listen |
| change or add a button of the menus | `frontend_wrap`, `frontend_add`. Several modules can share a button |
| change what a function of the game does | a replacement. **One module per function**: prefer one of the others |

`examples\template` shows an event, a call and a replacement; `examples\match_log` options, keys, saves and the game's data;
`examples\with_settings` a program for the settings, opened from the Mod Manager.

## Finding things in the game

Flame's headers describe what is known of the game: `sdk\flame\api\dk2` the classes (generated from DiaLight's map of
the program), `sdk\flame\src\dk2` those Flame defines itself. Functions are in `dk2_functions.h` or in their class, with
their address in front; variables in `dk2_globals.h`.

- A name like `fun_441B00` or `f268` means: nobody knows yet what it is. Other names are somebody's reading of the machine
  code, not Bullfrog's documentation. Check what you rely on.
- Declare nothing yourself that is there. `static_assert`s in the headers check the size of every class.
- The game's lists and pointers can be empty or in the middle of a change. Check for null and put a limit on every loop.
- `sceneObjects[index]` holds everything that lives in the level; the lists of the game link by that index, 0 ends them.
- For research, Flame's repository has the map itself, in the folder `mapping`.

## Building

`build.cmd <project folder> [game folder]` is enough. By hand, in the "x86 Native Tools Command Prompt for VS 2022":

```
cmake -S my_mod -B my_mod\build -G Ninja -DCMAKE_BUILD_TYPE=Release -DFLAME_MODULE_SDK=<kit>\sdk\flame_module_sdk.cmake
cmake --build my_mod\build
```

The whole `CMakeLists.txt`:

```cmake
cmake_minimum_required(VERSION 3.20)
project(my_mod CXX)
include("${FLAME_MODULE_SDK}")
flame_add_module(my_mod my_mod.cpp other.cpp)
```

`flame_add_module` sets what has to be as in Flame: 32 bits, C++23, `/Gz` (functions are `__stdcall` unless they say
otherwise, so write `__cdecl` where the header has it), and the runtime library inside the DLL.

## Rules

| Rule | Why |
|---|---|
| The id is 1 to 32 characters of `a-z 0-9 _ - .` and unique among the installed modules | it names the module in messages and names its table of options. Modules are started in the order of the player's list in the Mod Manager, a mod named in `requires` always before the one that names it; without the manager by id |
| Export nothing but `flame_module` and replacements | every other export is refused: the loader reads exports as claims on game functions |
| One module per game function | two claims on one function stop the game from starting |
| Replacing a function Flame implements means bringing the whole function; `FLAME_PREVIOUS` gives null for it | Flame's version cannot be entered once it is redirected. Prefer an event where one stands at the place you need |
| Import game functions only; nothing from `PATCH.dll`, from another module, or of Flame's own from `Flame.dll` | refused while the files are inspected. Flame's logger, options and switches are reached through the host table; helpers of Flame that are not game functions are compiled into the module from source |
| A replacement must work before `init` has run | the game can call it earlier. `flame_host` is set before any code of the module runs; whatever `init` prepares is not |
| Code that runs while the DLL loads (global constructors, `DllMain`) calls neither the game nor the host | the replacements are applied after all modules are loaded |
| Register callbacks only in `init` | `on` returns 0 afterwards; the lists never change once the game runs |
| A callback returns, does not throw, changes only fields marked "in and out", and keeps no pointer from `data` | a C boundary; the data lives on Flame's stack |
| Only plain data crosses to Flame: no `std::string`, no memory that one side allocates and the other frees | every DLL has its own runtime library |
| Only functions can be replaced, not variables | a variable has no single place to redirect |

## The host table

| Member | Does |
|---|---|
| `on(self, event, fn, user)` | calls `fn(event, data, user)` at the event. Order: that of the modules, then the order of registration. Returns 0 outside `init` and for an unknown event |
| `previous(decorated_name)` | the original code a replacement of this module took over, or null. Use the `FLAME_PREVIOUS` macro |
| `log(self, text)`, `log_at(self, level, text)` | one line through Flame's logger, prefixed with the module's id. Levels: info, debug (shown with Flame's option `flame:logging:debug`), error |
| `option_get(self, name, type, out, out_size)` | copies the value of one of the module's own options. Returns 0 for an unknown name, another type or a buffer too small |
| `flame_switch(name)` | one of Flame's compiled-in switches by its name in `patches\micro_patches.h`: 1, 0, or -1 for an unknown name. Also `keep_saved_keepers` and `keep_skirmish_speed`, for the options `flame:keep-saved-keepers` and `flame:keep-skirmish-speed` |
| `build()` | Flame's revision, interface value, compiler and the version text of the main menu |
| `frontend_wrap(self, window, button, slot, fn, &previous)` | see "The front end" |
| `frontend_add(self, window, before, &description)` | see "The front end" |

## Events

`data` points to the structure named, or is null; it is valid until the callback returns.

| Event | When | `data` |
|---|---|---|
| `ALL_READY_TO_START` | once, before the first screen | |
| `BEFORE_GAME_LOOP`, `TICK_GAME_LOOP`, `AFTER_GAME_LOOP` | a loop starts; every pass of it; it ended | `FlameLoopInfo` |
| `WORLD_TICK` | after each simulation tick, **in the main menu too** | `FlameWorldTick` |
| `FRAME_DRAWN` | the picture of a pass is drawn and not yet shown | `FlameFrame` |
| `SAVE_RESULT` | a saved game was written, or failed | `FlameSaveResult` |
| `LOAD_RESULT` | a saved game was loaded, or failed | `FlameLoadResult` |
| `KEYBOARD` | a key went down or up, before the game sees it | `FlameKey` |
| `FRONTEND_LAYOUT` | once: Flame's front-end window tables are complete | |
| `FRONTEND_LABELS` | the pre-drawn labels of a window are about to be drawn | `FlameFrontendLabels` |
| `SHUTDOWN` | the game ends in the ordinary way; in reverse module order | |

- **The game loop is not only a match.** The game runs its 3D main menu as a level of its own: one match gives the
  loops menu, match, menu. `FlameLoopInfo` tells them apart: `kind` (front end, level, other), `play_mode`
  (1 campaign, 2 Skirmish, 3 network, 4 My Pet Dungeon, 5 front end), `from_save`. The menu's world ticks as well:
  remember the kind at `BEFORE_GAME_LOOP` before you act on a `WORLD_TICK`.
- **`LOAD_RESULT` is late.** The game has run its level set-up again by then, and in Skirmish and network games
  that starts every computer keeper afresh: its plans, personality and mana are those of a new game. Flame's
  option `flame:keep-saved-keepers` corrects that outside network play (on by default; a player can switch it
  off); `flame_switch("keep_saved_keepers")` tells a module whether it is on. After a successful load inside
  a level the world was exchanged: drop what you knew about the old one. No loop event follows.
- **A file of your own beside a save.** `path` in `SAVE_RESULT` and `LOAD_RESULT` is the full path the game
  opened; copy it, the pointer does not outlive the callback. Write your file at `SAVE_RESULT` with `ok` 1 (the
  game has closed its file by then) and read it at `LOAD_RESULT` with `ok` 1: no tick of the loaded world has run
  yet. A load from the main menu is followed by `BEFORE_GAME_LOOP` with `from_save` 1; do not clear there what
  you just restored. With `ok` 0 write and read nothing. Autosaves give the events like any save, and Flame
  removes old autosaves without an event: clean up your files without a save yourself. In a network game
  (`play_mode` 3) the game saves and loads by itself to resynchronize; ignore those.
- **`KEYBOARD`:** set `handled` to keep the transition from the game; take the release of a key whose press you
  took. Only record the key in the callback; act in the loop.
- **`SHUTDOWN`** does not come after a crash. Write files as you go.

## Options

For a few plain values. Settings with a program or a file of their own: [MOD_FORMAT.md](MOD_FORMAT.md), Settings.

```cpp
static const FlameOptionDecl kOptions[] = {
    // name, type, help, default as integer, as float, as text
    {"speed", FLAME_OPTION_INT, "How fast", 3, 0.0f, nullptr},
};
FLAME_MODULE_WITH_OPTIONS("my-mod", "1.0", init, kOptions, 1);
```

They are the table `[modules.my-mod]` of `flame\config.toml`. Flame writes the defaults with the help text as a
comment, and keeps the table while the module is not installed. A name is 1 to 32 characters of `a-z 0-9 _ -`
and unique in the module; two modules may use the same name. Read a value in `init` or later with `option_get`.

## The front end

Flame owns its front-end window tables. Inside your `FRONTEND_LAYOUT` callback, and only there:

```cpp
static void *behind;
host->frontend_wrap(&flame_module, window, button, FLAME_BUTTON_LEFT_CLICK, (void *) myClick, &behind);
```

puts `myClick` into that field of the button and gives back what was there: Flame's or the game's function, or
that of a module that wrapped the same field before you. Call it from `myClick`, unless you mean to keep the
click from everything behind you. The function must lie in your module.

To add a button of your own, in the same callback:

```cpp
dk2::ButtonCfg mine = {BT_CClickButton, 7001, 0, (void *) myClick, nullptr, /* ... */};
host->frontend_add(&flame_module, window, 533, &mine);   // in front of button 533; or FLAME_BUTTON_AT_END
```

Flame copies the description. Choose an id the window does not have; a taken id is refused, so check the result.
Positions are in the 2560 x 1920 layout of the front end. Buttons that overlap: the first one in the table takes the
click, so put yours in front. The click, tick and drawing functions are yours or the game's. A text drawn by the
game's own functions needs a label (below).

At `FRONTEND_LABELS` append to the list (`labels[count]`, then raise `count`) and change nothing before it;
`first_picture + index` is the picture number your button then names. You are asked for every window: look at
`window`, and append only a label whose `btnId` is a button of that window, or Flame takes your labels out again
and logs an error. The text of a label is in the game's own
text encoding, not ASCII: convert with `dk2::UniToMb_convert`. The game's English fonts hold Western European
Latin only, and a text is cut at the first character they do not have.

### Functions of the menu

The menu can have a higher resolution than 640x480. Everything you give the game there, positions, sizes, the mouse, is still in the coordinates of
640x480 (or in the 2560 x 1920 layout, where a table asks for it), and the game's own drawing functions bring it to the screen. **Do not write pixels into
the surface of the menu yourself:** they would land in the wrong place. In a match nothing has changed.

For that, Flame implements these functions of the game now. A module may still replace one, but `FLAME_PREVIOUS` gives null for it, as for every
function Flame implements:

| Class | Functions, by address |
|---|---|
| `CGuiManager` | `sub_52BC50`, `probably_isCursorAtButton` (52BFC0), `fun_52C0A0` |
| `CFrontEndComponent` | `CFrontEndComponent_onMouseAction` (52FBF0), `draw2dGui_0` (5334C0), `sub_536370` |
| camera | `sub_510790`, `MyCameraState_575A00`, `CPCEngineInterface::maybe_cameraFun` (598880) |
| pictures and text | `MySurface_static_copy` (52CF90), `static_MyDdSurfaceEx_BltWait` (5B57F0), `CursorDrawer::setCursorImage` (5DC120), `MyFontRendererBase::renderChar` (6337A0) |
| `MyNBitTexture` | the drawing functions at 5B30C0, 5B30F0, 5B3130, 5B3170, 5B31E0, 5B3250, 5B32C0, 5B3340, 5B33C0, 5B3490 and 5B34D0 |

## Testing and finding mistakes

- `DKII-DX.exe` opens the Mod Manager once it looks after the game. To start the game itself, use "Start Game" or `DKII-DX.exe -skip-launcher`, also in a debugger.
- `host->log` lines go to Flame's console output. To see them, set `console = true` in the table `[flame]` of
  `flame\config.toml`. The loader's own lines are also in `flame\latest.log`.
- `windowed = true` in the same table runs the game in a window, which makes debugging bearable.
- A crash leaves a report in `flame\CrashInfo` with the stack and the list of loaded DLLs: look for your module's name.
- Keep the `.pdb` file of a build you give away, or its crash reports tell you little.
- Try your module alone, then beside `match_log`, then without the main menu's world in mind: the first loop of the
  process is the menu, not a match.

## When the loader refuses

It shows one message with every problem, and the game does not start. Nothing on the disk was changed.

| The message says | It means | Do |
|---|---|---|
| was built for another Flame | the kit and the installed loader have different versions | install the loader of the kit's version, or build with the kit of the loader's |
| was built for module interface | the same, further apart | the same |
| was built with a compiler this Flame does not support | not Visual Studio 2022 | build with a toolset 14.30 to 14.44 |
| Two modules replace the same game function | both want to own it | only one of the two can be installed. As an author: can an event do it? |
| Two modules have the id | two files of one module, or two authors chose one id | delete the older file, or choose another id |
| exports ..., which is not a function of DKII-DX.exe | an export that is neither the descriptor nor a replacement; often a changed signature | compare the declaration with Flame's header, letter by letter |
| imports ... from Flame.dll, which is not part of the game | something of Flame's own was called | use the host table |
| imports from ..., another file of flame\modules | modules do not call each other | put the code into your own DLL |
| does not export "flame_module" | a DLL that is not a module, or `FLAME_MODULE(...)` is missing | |
| is not a 32-bit DLL | built for x64, or damaged | use the x86 command prompt |
| declares the option | a name, type or default the loader does not take | see "Options" |

A compiler error `a Flame module is compiled with /Gz` or `built with a toolset of Visual Studio 2022` means the project
does not use `flame_add_module`, or another compiler.

## Giving a module away

Give away the archive `build.cmd` makes: it holds the DLL and `mod.json`, and players install it with the Mod Manager. Name the
loader version it was built for in `mod.json` ([MOD_FORMAT.md](MOD_FORMAT.md)). The player needs no runtime library. Headers and
libraries of this kit need not go with it.
Two modules by different authors work together without knowing each other unless both replace the same function: list
the functions yours replaces.
