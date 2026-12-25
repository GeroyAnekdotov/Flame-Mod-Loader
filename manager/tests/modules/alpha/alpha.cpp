//
// Test module "alpha" of the module seam.
//
// - calls original functions of DKII-DX.exe through Flame's headers and import mechanism
// - listens to the four events
// - takes over a function that Flame itself implements (00506B70)
//
// It observes and counts; it does not change what the game does.
//

#include <cstdarg>
#include <cstdio>

#include <dk2_functions.h>
#include <dk2/utils/AABB.h>
#include <dk2/MyManufactureList.h>

#include <flame_module.h>

namespace {

    int g_ticks = 0;
    int g_percentCalls = 0;

    void __cdecl init(const FlameHost *host);

}

FLAME_MODULE("alpha", "1.0", init);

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
            say("event AFTER_GAME_LOOP: %d ticks, getPercentCompleted called %d times", g_ticks, g_percentCalls);
            break;
        }
    }

    void __cdecl init(const FlameHost *host) {
        say("init");
        // original game code, reached through the import slots the loader bound
        say("wcslen = %u", (unsigned) dk2::_wcslen(L"keeper"));
        dk2::AABB room{0, 0, 10, 10}, overlapping{5, 5, 20, 20}, apart{50, 50, 60, 60}, inner{2, 2, 4, 4};
        say("isIntersects = %d %d", room.isIntersects(&overlapping), room.isIntersects(&apart));
        // the same kind of call, but module "beta" replaces this function
        say("contains = %d %d", room.contains(&inner), room.contains(&apart));
        for(uint32_t event = 0; event < FLAME_EVENT_COUNT; ++event) {
            host->on(&flame_module, event, onEvent, nullptr);
        }
    }

}

// 00506B70. Flame implements this function itself, so the module takes it over whole.
int dk2::MyManufactureList::getPercentCompleted(uint16_t completed) {
    FLAME_REPLACES;
    ++g_percentCalls;
    if(!this->numberOfUsedItems) return 0;
    return 100 * completed / (uint16_t) this->items[this->startIndex].manufactureRequired;
}
