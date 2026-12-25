//
// Module seam of Flame, module interface 3 (experimental: no stable interface is promised).
//
// A module is a DLL in flame\modules, built with Visual Studio 2022 for one exact build of Flame.
// It exports the descriptor `flame_module` and, under the decorated name of the game function,
// every function it replaces. Nothing else. The loader reads both before any module code runs.
//
// Only plain C data crosses the DLL boundary: no C++ library object, no memory that one side
// allocates and the other frees.
//

#ifndef FLAME_MODULE_H
#define FLAME_MODULE_H

#include <stdint.h>
#include "flame_module_build.h"  // FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE of the Flame build in use

#define FLAME_MODULE_ABI 3u          // version of the structures in this file
// The compilers whose modules the loader takes, by _MSC_VER: Visual Studio 2022 from 17.0 (toolset 14.30) to its last
// one, 17.14 (14.44). Checked with real modules of 14.30, 14.38 and 14.44. Flame itself is built with 14.44.
#define FLAME_MSC_VER_MIN 1930u
#define FLAME_MSC_VER_MAX 1944u
#define FLAME_MODULE_MAX 32          // modules in one process
#define FLAME_MODULE_ID_MAX 32       // characters of an id: a-z 0-9 _ - .
#define FLAME_MODULE_EXPORT "flame_module"
#define FLAME_OPTION_MAX 64          // options one module declares
#define FLAME_OPTION_NAME_MAX 32     // characters of an option name: a-z 0-9 _ -
#define FLAME_OPTION_TEXT_MAX 255    // characters of a text option's default
#define FLAME_BUTTON_AT_END 0xFFFFFFFFu  // frontend_add: behind the last button of the window
#define FLAME_ADDED_BUTTON_MAX 64    // buttons all modules together add to one front-end window

#ifdef __cplusplus
extern "C" {
#endif
#pragma pack(push, 4)

typedef struct FlameModuleInfo FlameModuleInfo;
typedef struct FlameHost FlameHost;

// ---- events ----
//
// process    load -> init -> ALL_READY_TO_START -> ( game loop )* -> SHUTDOWN
// game loop  BEFORE_GAME_LOOP ( TICK_GAME_LOOP  WORLD_TICK*  FRAME_DRAWN )* AFTER_GAME_LOOP
//
// The game loop is the loop of CGameComponent. It runs a level, and it also runs the 3D main menu, which
// the game loads as a level of its own; FlameLoopInfo says which. Loops do not nest.
// `data` points to the structure named here, or is null. It is valid until the callback returns.
enum FlameEvent {
    FLAME_EVENT_ALL_READY_TO_START = 0,  // once, before the first component runs. No data
    FLAME_EVENT_BEFORE_GAME_LOOP = 1,    // a game loop starts, its level is loaded. FlameLoopInfo
    FLAME_EVENT_TICK_GAME_LOOP = 2,      // a pass of that loop begins: a frame, not a simulation tick. FlameLoopInfo
    FLAME_EVENT_AFTER_GAME_LOOP = 3,     // that loop ended, its level is still attached. FlameLoopInfo
    FLAME_EVENT_WORLD_TICK = 4,          // after each tick of the world. FlameWorldTick
    FLAME_EVENT_FRAME_DRAWN = 5,         // the picture of this pass is drawn and not yet shown. FlameFrame
    FLAME_EVENT_SAVE_RESULT = 6,         // a saved game was written, or failed. FlameSaveResult
    FLAME_EVENT_LOAD_RESULT = 7,         // a saved game was loaded, or failed; the game's level set-up has run again by then. FlameLoadResult
    FLAME_EVENT_KEYBOARD = 8,            // a key went down or up, before the game sees it. FlameKey
    FLAME_EVENT_FRONTEND_LAYOUT = 9,     // once: the front-end window tables are complete; see frontend_wrap, frontend_add. No data
    FLAME_EVENT_FRONTEND_LABELS = 10,    // the pre-drawn button labels of a window are about to be drawn. FlameFrontendLabels
    FLAME_EVENT_SHUTDOWN = 11,           // the game ends in the ordinary way; in reverse module order. No data
    FLAME_EVENT_COUNT
};

enum FlameLoopKind {
    FLAME_LOOP_FRONTEND = 1,  // the 3D main menu
    FLAME_LOOP_LEVEL = 2,     // a playable level with a world: campaign, Skirmish, network, My Pet Dungeon
    FLAME_LOOP_OTHER = 3      // a loop without a world
};

typedef struct FlameLoopInfo {
    uint32_t size;
    uint32_t kind;        // FlameLoopKind
    uint32_t play_mode;   // the game's own value: 1 campaign, 2 Skirmish, 3 network, 4 My Pet Dungeon, 5 front end
    uint32_t from_save;   // 1: the level of this loop was loaded from a saved game
    uint32_t serial;      // 1 for the first loop of the process, then counting up
} FlameLoopInfo;

typedef struct FlameWorldTick {
    uint32_t size;
    void *game_session;   // dk2::MyGameSession*
    uint32_t game_tick;   // the world's tick counter after this tick
} FlameWorldTick;

typedef struct FlameFrame {
    uint32_t size;
    const FlameLoopInfo *loop;
    uint32_t will_present;  // 0: the window is inactive and this picture is not shown
    void *game_session;     // dk2::MyGameSession*, or null in a loop without a world
} FlameFrame;

typedef struct FlameSaveResult {
    uint32_t size;
    uint32_t ok;          // 1: the file was created and the world was written
    const char *path;
} FlameSaveResult;

typedef struct FlameLoadResult {
    uint32_t size;
    uint32_t ok;
    uint32_t in_place;          // 1: loaded inside a running level; the world was exchanged, no loop event follows
    uint32_t game_tick_before;  // in place: the world's tick counter before the load
    const char *path;
} FlameLoadResult;

typedef struct FlameKey {
    uint32_t size;
    uint32_t key;         // DirectInput key code (DIK_*)
    uint32_t pressed;     // 1 down, 0 up
    uint32_t timestamp;
    uint32_t handled;     // in and out: set to 1 to keep this transition from the game. Never reset it
} FlameKey;

// The labels the game draws once into pictures when the front end starts. The list is Flame's: a module
// appends at labels[count] and adds to count, and changes nothing before it. A change of an earlier entry
// or a count above capacity is undone and logged. So is a label whose btnId is not a button of that window:
// the game would look for that button forever.
typedef struct FlameFrontendLabels {
    uint32_t size;
    int32_t window;          // id of the front-end window
    void *labels;            // dk2::RenderButtonTextInfo[capacity]; entries [0, count) are set
    uint32_t count;          // in and out
    uint32_t capacity;       // most entries this window can hold
    uint32_t first_picture;  // labels[i] becomes picture first_picture + i of the window
} FlameFrontendLabels;

typedef void (__cdecl *FlameEventFn)(uint32_t event, void *data, void *user);
typedef void (__cdecl *FlameInitFn)(const FlameHost *host);

// ---- options ----
//
// A module declares its options as constant data. Flame registers them before it reads
// flame\config.toml, where they live in the table [modules.<module id>]. That table is kept in the
// file while the module is not installed.
enum FlameOptionType {
    FLAME_OPTION_BOOL = 1,   // default_int 0 or 1; read as int32_t
    FLAME_OPTION_INT = 2,    // default_int; read as int32_t
    FLAME_OPTION_FLOAT = 3,  // default_float; read as float
    FLAME_OPTION_TEXT = 4    // default_text; read into a char buffer
};

typedef struct FlameOptionDecl {
    const char *name;          // a-z 0-9 _ -, unique in the module
    uint32_t type;             // FlameOptionType
    const char *help;          // a comment in the file and a line of -h; may be null
    int32_t default_int;
    float default_float;
    const char *default_text;  // for FLAME_OPTION_TEXT, else null
} FlameOptionDecl;

// Exported by a module as data, constant-initialized.
struct FlameModuleInfo {
    uint32_t abi;                 // FLAME_MODULE_ABI. Checked first; the rest is read only if it matches
    uint32_t msc_ver;             // _MSC_VER, from FLAME_MSC_VER_MIN to FLAME_MSC_VER_MAX
    const char *flame_revision;   // FLAME_BUILD_REVISION
    const char *interface_hash;   // FLAME_BUILD_INTERFACE
    const char *id;               // stable identity; names its options and, unless the player chose another order, orders the modules
    const char *version;          // for people
    FlameInitFn init;             // called by Flame once its own start-up is done; may be null
    // Where the loader stores the host table before any code of the module runs; may be null.
    // A replacement can be called by the game before init, so it must not depend on what init does.
    const FlameHost **host;
    const FlameOptionDecl *options;  // may be null
    uint32_t option_count;
};

// ---- services ----

enum FlameLogLevel {
    FLAME_LOG_INFO = 0,
    FLAME_LOG_DEBUG = 1,  // shown only with Flame's option flame:logging:debug
    FLAME_LOG_ERROR = 2
};

typedef struct FlameBuild {
    uint32_t size;
    const char *revision;        // FLAME_BUILD_REVISION of Flame.dll
    const char *interface_hash;  // FLAME_BUILD_INTERFACE of Flame.dll
    uint32_t msc_ver;
    const char *version_text;    // what Flame shows in the main menu; may be empty
} FlameBuild;

// The fields of a front-end button (dk2::ButtonCfg) that hold a function.
enum FlameButtonSlot {
    FLAME_BUTTON_LEFT_CLICK = 0,
    FLAME_BUTTON_RIGHT_CLICK = 1,
    FLAME_BUTTON_ARG1 = 2,    // clickHandler_arg1, for the kinds of button that keep a function there
    FLAME_BUTTON_ARG2 = 3,    // clickHandler_arg2, likewise
    FLAME_BUTTON_TICK = 4,
    FLAME_BUTTON_RENDER = 5,
    FLAME_BUTTON_SLOT_COUNT
};

// Passed to init. Stays valid for the life of the process.
// A function that takes `self` does nothing for a caller that is not a loaded module.
struct FlameHost {
    uint32_t abi;
    // Calls fn at the event. Callbacks of one event run in module order, then in order of registration.
    // Accepted only while the module's own init runs. Returns 0 otherwise, and for an unknown event.
    int (__cdecl *on)(const FlameModuleInfo *self, uint32_t event, FlameEventFn fn, void *user);
    // The code a replacement of this module took over, by the decorated name of the function:
    // the original in DKII-DX.exe. Null for a function Flame itself implements, and for an unknown name.
    void *(__cdecl *previous)(const char *decorated_name);
    void (__cdecl *log)(const FlameModuleInfo *self, const char *text);  // log_at with FLAME_LOG_INFO
    void (__cdecl *log_at)(const FlameModuleInfo *self, uint32_t level, const char *text);
    // Copies the value of one of the module's own options to out: int32_t, float, or text with its end.
    // Returns 0 for an unknown name, another type, or a buffer that is too small.
    int (__cdecl *option_get)(const FlameModuleInfo *self, const char *name, uint32_t type, void *out, uint32_t out_size);
    // One of Flame's compiled-in switches by its name in patches\micro_patches.h, for example
    // "response_to_threat_fix": 1 on, 0 off, -1 unknown name. Read it in init or later.
    // "keep_saved_keepers" answers for the option flame:keep-saved-keepers: 1 means that the computer
    // keepers of a loaded game are the saved ones (never in network play). "keep_skirmish_speed" answers for
    // flame:keep-skirmish-speed: 1 means that the Game Speed of the Skirmish lobby is stored at the match start.
    int (__cdecl *flame_switch)(const char *name);
    const FlameBuild *(__cdecl *build)(void);
    // Puts fn into a function field of a front-end button and gives back what was there: Flame's or the
    // game's function, or the function of a module that wrapped the same field before. fn passes its call
    // on to *previous unless it means to keep it from everything behind it. Flame owns the tables; this
    // is the only way to change them. Accepted only inside the module's FRONTEND_LAYOUT callback.
    // Returns 0 for an unknown or ambiguous button, an unknown slot, a field that holds no function
    // (null is accepted in the click, tick and render fields; *previous is then null), or an fn
    // outside the module.
    int (__cdecl *frontend_wrap)(const FlameModuleInfo *self, int32_t window, uint32_t button, uint32_t slot,
                                 void *fn, void **previous);
    // Adds a button to a front-end window: a copy of *description (dk2::ButtonCfg) goes into Flame's table of the
    // window, in front of the button `before`, or behind the last one with FLAME_BUTTON_AT_END. The order matters
    // where buttons overlap: the first one under the cursor takes a click. The game itself makes, draws and runs
    // the button, as every other one; later modules can wrap it and add in front of it.
    // Click, tick and render functions: of the module, or functions of the game named in its source; null for none.
    // What clickHandler_arg1, clickHandler_arg2 and btn_arg1 mean depends on the kind of button: they are copied as
    // they are, and the game trusts them. A text drawn by the game's own render functions comes from textId, or from
    // a label the module appends at FRONTEND_LABELS.
    // Accepted only inside the module's FRONTEND_LAYOUT callback. Returns 0, and changes nothing, for an unknown
    // window, an unknown or ambiguous `before`, an id that is 0 or that the window already has, an unknown kind of
    // button, a function field that holds no code, a window that is full (FLAME_ADDED_BUTTON_MAX, or 30 texts drawn
    // in advance), and the end of a window whose last button the game repeats (WindowCfg::flags & 1).
    int (__cdecl *frontend_add)(const FlameModuleInfo *self, int32_t window, uint32_t before, const void *description);
};

// ---- between PATCH.dll and Flame.dll; not for modules ----

typedef struct FlameLoadedModule {
    const FlameModuleInfo *info;
    void *base;
    const char *file;
    uint32_t size;           // of the module's image
} FlameLoadedModule;

typedef struct FlameReplacement {
    uint32_t va;             // address of the function in DKII-DX.exe
    const char *name;        // its decorated name
    void *replacement;
    void *previous;          // see FlameHost::previous
    uint32_t module;         // index into FlameModuleSeam::modules
} FlameReplacement;

// Exported by Flame.dll as `_flame_modules`. The first four fields identify the build of Flame.dll.
// The loader fills the lists. The functions are what Flame itself calls at start-up and at its markers;
// the offline test host calls them in Flame's place.
typedef struct FlameModuleSeam {
    uint32_t abi;
    uint32_t msc_ver;
    const char *flame_revision;
    const char *interface_hash;
    uint32_t module_count;
    const FlameLoadedModule *modules;        // in module order
    uint32_t replacement_count;
    const FlameReplacement *replacements;
    const FlameHost *host;
    void (__cdecl *init_modules)(void);
    void (__cdecl *fire)(uint32_t event, void *data);
    // The configuration part of Flame's start-up: registers the modules' options, reads the file, writes it.
    void (__cdecl *configure)(const char *file);
    void **(__cdecl *frontend_layout)(void);  // Flame's front-end window tables (dk2::WindowCfg**), made on first use
    void *(__cdecl *frontend_labels)(int32_t window, void *labels, uint32_t first_picture);
    int (__cdecl *keyboard)(uint32_t key, uint32_t pressed, uint32_t timestamp);  // 1: a module took the key
    void (__cdecl *shutdown)(void);
} FlameModuleSeam;

#pragma pack(pop)
#ifdef __cplusplus
}  // extern "C"

// ---- for the source of a module ----
#ifdef FLAME_MODULE_BUILD
#include <cstring>
#include <type_traits>

#if !defined(_MSC_VER) || defined(__clang__)
#error A Flame module is built with the Microsoft compiler (cl.exe) of Visual Studio 2022
#else
static_assert(_MSC_VER >= FLAME_MSC_VER_MIN && _MSC_VER <= FLAME_MSC_VER_MAX,
              "a Flame module is built with a toolset of Visual Studio 2022 (14.30 to 14.44); the loader refuses others");
#endif
static_assert(sizeof(void *) == 4, "a Flame module is 32-bit x86");
static_assert(std::is_same_v<void(), void __stdcall()>, "a Flame module is compiled with /Gz, as Flame is");

// The host table. Set by the loader before any code of the module runs.
extern "C" const FlameHost *flame_host;

// Defines the descriptor. Use one of the two once, at namespace scope.
// OPTIONS: a constant array of FlameOptionDecl defined before.
#define FLAME_MODULE_WITH_OPTIONS(ID, VERSION, INIT, OPTIONS, OPTION_COUNT) \
    extern "C" const FlameHost *flame_host = nullptr; \
    extern "C" __declspec(dllexport) const FlameModuleInfo flame_module = { \
        FLAME_MODULE_ABI, _MSC_VER, FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE, ID, VERSION, INIT, &flame_host, \
        OPTIONS, OPTION_COUNT}
#define FLAME_MODULE(ID, VERSION, INIT) FLAME_MODULE_WITH_OPTIONS(ID, VERSION, INIT, nullptr, 0)

// First statement of a function that replaces the game function of the same name:
//     int dk2::AABB::contains(AABB *other) { FLAME_REPLACES; ... }
// It exports the function under its decorated name, which is how the loader finds the claim.
#define FLAME_REPLACES __pragma(comment(linker, "/EXPORT:" __FUNCDNAME__))

namespace flame {
    template<typename F>
    inline F previous_as(const FlameHost *host, const char *decorated_name, F) {
        static_assert(sizeof(F) == sizeof(void *), "use a function of a completely defined class without multiple inheritance");
        void *address = host->previous(decorated_name);
        F function;
        memcpy(&function, &address, sizeof(function));
        return function;
    }
}
// Inside a replacement: the code it took over, with the type of the function.
//     static const auto previous = FLAME_PREVIOUS(&dk2::AABB::contains);
//     return (this->*previous)(other);
#define FLAME_PREVIOUS(FUNCTION) flame::previous_as(flame_host, __FUNCDNAME__, (FUNCTION))

#endif  // FLAME_MODULE_BUILD
#endif  // __cplusplus

#endif  // FLAME_MODULE_H
