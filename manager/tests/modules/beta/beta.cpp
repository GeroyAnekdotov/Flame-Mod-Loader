//
// Test module "beta" of the module seam.
//
// - replaces an original function of DKII-DX.exe (0052D3A0) and calls the original from the replacement
// - listens to the same four events as "alpha"
// - calls a function that Flame implements and that "alpha" has taken over
//
// It observes and counts; it does not change what the game does.
//

#include <cstdarg>
#include <cstdio>
#include <cstring>

#include <dk2/utils/AABB.h>
#include <dk2/MyManufactureList.h>

#include <flame_module.h>

namespace {

    int g_ticks = 0;
    int g_containsCalls = 0;

    void __cdecl init(const FlameHost *host);

}

FLAME_MODULE("beta", "1.0", init);

namespace {

    void say(const char *format, ...) {
        char text[256];
        va_list args;
        va_start(args, format);
        vsnprintf(text, sizeof(text), format, args);
        va_end(args);
        flame_host->log(&flame_module, text);
    }

    void __cdecl onEvent(uint32_t event, void *, void *) {
        switch(event) {
        case FLAME_EVENT_ALL_READY_TO_START:
            say("event ALL_READY_TO_START");
            break;
        case FLAME_EVENT_BEFORE_GAME_LOOP:
            g_ticks = 0;
            say("event BEFORE_GAME_LOOP");
            break;
        case FLAME_EVENT_TICK_GAME_LOOP:
            if(++g_ticks <= 3) say("event TICK_GAME_LOOP %d", g_ticks);
            break;
        case FLAME_EVENT_AFTER_GAME_LOOP:
            say("event AFTER_GAME_LOOP: %d ticks, contains called %d times", g_ticks, g_containsCalls);
            break;
        }
    }

    dk2::MyManufactureList g_list;

    void __cdecl init(const FlameHost *host) {
        say("init");
        // a function Flame implements; "alpha" has taken it over, and this call must reach alpha
        memset(&g_list, 0, sizeof(g_list));
        g_list.numberOfUsedItems = 1;
        g_list.startIndex = 2;
        g_list.items[0].manufactureRequired = 50;
        g_list.items[2].manufactureRequired = 200;
        say("getPercentCompleted = %d", g_list.getPercentCompleted(50));
        for(uint32_t event = 0; event < FLAME_EVENT_COUNT; ++event) {
            host->on(&flame_module, event, onEvent, nullptr);
        }
    }

}

// 0052D3A0. Original game code: the replacement counts the call and hands it to the original.
BOOL dk2::AABB::contains(AABB *other) {
    FLAME_REPLACES;
    static const auto previous = FLAME_PREVIOUS(&dk2::AABB::contains);
    ++g_containsCalls;
    return (this->*previous)(other);
}
