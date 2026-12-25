// The smallest module that does something: copy this folder and start here.
//
// It calls a function of the game, listens to an event, and replaces a function of the game with one that counts
// its calls and passes them on to the original.

#include <cstdio>

#include <dk2/utils/AABB.h>       // Flame's headers for the game, as Flame's own code uses them
#include <dk2_functions.h>
#include <flame_module.h>

static void __cdecl init(const FlameHost *host);
FLAME_MODULE("my-mod", "1.0", init);    // id (a-z 0-9 _ - .), version, start function

static unsigned g_calls = 0;

static void __cdecl onLoopEnded(uint32_t, void *data, void *) {
    auto *loop = (const FlameLoopInfo *) data;
    if(loop->kind != FLAME_LOOP_LEVEL) return;                       // the main menu runs in the same loop
    char text[80];
    snprintf(text, sizeof(text), "a match ended; contains() was called %u times", g_calls);
    flame_host->log(&flame_module, text);
}

static void __cdecl init(const FlameHost *host) {
    if(dk2::_wcslen(L"keeper") != 6) return;                         // a function of the game
    host->on(&flame_module, FLAME_EVENT_AFTER_GAME_LOOP, onLoopEnded, nullptr);
    host->log(&flame_module, "ready");
}

// Replaces 0052D3A0 for the whole game. The first statement declares the replacement to the loader.
// Only one installed module can replace a function: prefer an event where there is one.
BOOL dk2::AABB::contains(AABB *other) {
    FLAME_REPLACES;
    static const auto previous = FLAME_PREVIOUS(&dk2::AABB::contains);   // the original code
    ++g_calls;
    return (this->*previous)(other);
}
