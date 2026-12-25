// Match Log: writes the development of every keeper of a match into a table, for a spreadsheet.
//
// Each match gives one file, flame\match_log\<date>_<time>.csv: gold, mana, creatures and land of every keeper, taken
// every few world ticks. A key puts a mark into the table ("here the attack began"). Made for people who build maps,
// tune computer keepers or want to see how a match went.
//
// It only reads. It replaces no function of the game and changes nothing in it, so it runs beside any other module.
//
// What it shows a module author: options, telling a match from the main menu, world ticks, a key, saved games,
// reading the game's own data, and writing a file of one's own.

#include <cstdarg>
#include <cstdio>

#include <dk2/CWorld.h>
#include <dk2/entities/CPlayer.h>
#include <dk2_globals.h>

#include <flame_module.h>

#define WIN32_LEAN_AND_MEAN
#include <Windows.h>

namespace {

    const FlameOptionDecl kOptions[] = {
        // name, type, help (a comment in flame\config.toml), default as integer, as float, as text
        {"every_ticks", FLAME_OPTION_INT, "World ticks between two samples (1 to 10000)\n", 40, 0.0f, nullptr},
        {"mark_key", FLAME_OPTION_INT, "Key that puts a mark into the table, as a DirectInput key code. 87 is F11; 0: no key\n", 87, 0.0f, nullptr},
    };

    void __cdecl init(const FlameHost *host);

}

FLAME_MODULE_WITH_OPTIONS("match-log", "1.0", init, kOptions, 2);

namespace {

    int32_t g_everyTicks = 40, g_markKey = 87;
    FILE *g_table = nullptr;        // open while a match runs
    uint32_t g_lastSample = 0;
    int g_marks = 0;
    bool g_keyDown = false, g_markWanted = false;

    void say(uint32_t level, const char *format, ...) {
        char text[400];
        va_list arguments;
        va_start(arguments, format);
        vsnprintf(text, sizeof(text), format, arguments);
        va_end(arguments);
        flame_host->log_at(&flame_module, level, text);
    }

    // One line for every keeper. The game counts the neutral creatures and the heroes as keepers too.
    void sample(const char *event) {
        auto &world = dk2::CWorld_instance;
        if(!g_table || !world.pGameSession) return;  // no level is loaded
        const uint32_t tick = world.getGameTick();
        g_lastSample = tick;
        int guard = 0;  // the list is the game's; never trust it to end
        for(uint32_t index = world.playerList.allocatedList; index && index < 4096 && guard < 16; ++guard) {
            auto *keeper = static_cast<dk2::CPlayer *>(dk2::sceneObjects[index]);
            if(!keeper) break;
            fprintf(g_table, "%u,%s,%u,%d,%d,%d,%d,%d\n", (unsigned) tick, event, (unsigned) keeper->playerNumber,
                    keeper->computerPlayerOn && keeper->pComputerPlayer ? 1 : 0,
                    keeper->money, keeper->mana, keeper->totalNumberOfOwnedThings[0], keeper->dungeonArea);
            index = keeper->nextIdx;
        }
        fflush(g_table);  // what is written survives a crash
    }

    void finish(const char *event) {
        if(!g_table) return;
        sample(event);
        fclose(g_table);
        g_table = nullptr;
    }

    // The game loop also runs the 3D main menu, as a level of its own: look at `kind`.
    void __cdecl onLoopBegins(uint32_t, void *data, void *) {
        auto *loop = static_cast<const FlameLoopInfo *>(data);
        if(loop->kind != FLAME_LOOP_LEVEL) return;
        finish("end");
        CreateDirectoryA("flame\\match_log", nullptr);  // the current folder is the game's
        SYSTEMTIME now;
        GetLocalTime(&now);
        char path[MAX_PATH];
        snprintf(path, sizeof(path), "flame\\match_log\\%04d-%02d-%02d_%02d-%02d-%02d.csv", now.wYear, now.wMonth, now.wDay,
                 now.wHour, now.wMinute, now.wSecond);
        g_table = fopen(path, "w");
        if(!g_table) {
            say(FLAME_LOG_ERROR, "cannot write %s", path);
            return;
        }
        fprintf(g_table, "world_tick,event,keeper,computer,gold,mana,creatures,land\n");
        g_marks = 0;
        g_markWanted = false;
        say(FLAME_LOG_INFO, "writing %s", path);
        sample(loop->from_save ? "begin-from-save" : "begin");
    }

    void __cdecl onLoopEnded(uint32_t, void *data, void *) {
        if(static_cast<const FlameLoopInfo *>(data)->kind != FLAME_LOOP_LEVEL || !g_table) return;
        finish("end");
        say(FLAME_LOG_INFO, "table finished, %d marks", g_marks);
    }

    // Comes in the main menu's world too; there no table is open.
    void __cdecl onWorldTick(uint32_t, void *data, void *) {
        if(!g_table) return;
        const uint32_t tick = static_cast<const FlameWorldTick *>(data)->game_tick;
        if(g_markWanted) {
            g_markWanted = false;
            char event[24];
            snprintf(event, sizeof(event), "mark-%d", ++g_marks);
            sample(event);
        } else if(tick - g_lastSample >= (uint32_t) g_everyTicks) {
            sample("tick");
        }
    }

    // Only note the key here and act at the next tick. Whoever takes the press takes the release as well.
    void __cdecl onKey(uint32_t, void *data, void *) {
        auto *key = static_cast<FlameKey *>(data);
        if(g_markKey == 0 || key->key != (uint32_t) g_markKey) return;
        if(key->pressed) {
            if(key->handled || !g_table) return;  // taken by another module, or not in a match
            if(!g_keyDown) g_markWanted = true;
            g_keyDown = true;
            key->handled = 1;
        } else if(g_keyDown) {
            g_keyDown = false;
            key->handled = 1;
        }
    }

    void __cdecl onSaved(uint32_t, void *data, void *) {
        if(static_cast<const FlameSaveResult *>(data)->ok) sample("saved");
    }

    // Loading inside a match exchanges the world and turns the tick counter back; no loop event tells about it.
    void __cdecl onLoaded(uint32_t, void *data, void *) {
        auto *load = static_cast<const FlameLoadResult *>(data);
        if(load->ok && load->in_place) sample("loaded");
    }

    void __cdecl onShutdown(uint32_t, void *, void *) { finish("end"); }

    void __cdecl init(const FlameHost *host) {
        host->option_get(&flame_module, "every_ticks", FLAME_OPTION_INT, &g_everyTicks, sizeof(g_everyTicks));
        host->option_get(&flame_module, "mark_key", FLAME_OPTION_INT, &g_markKey, sizeof(g_markKey));
        if(g_everyTicks < 1) g_everyTicks = 1;
        if(g_everyTicks > 10000) g_everyTicks = 10000;
        host->on(&flame_module, FLAME_EVENT_BEFORE_GAME_LOOP, onLoopBegins, nullptr);
        host->on(&flame_module, FLAME_EVENT_AFTER_GAME_LOOP, onLoopEnded, nullptr);
        host->on(&flame_module, FLAME_EVENT_WORLD_TICK, onWorldTick, nullptr);
        host->on(&flame_module, FLAME_EVENT_KEYBOARD, onKey, nullptr);
        host->on(&flame_module, FLAME_EVENT_SAVE_RESULT, onSaved, nullptr);
        host->on(&flame_module, FLAME_EVENT_LOAD_RESULT, onLoaded, nullptr);
        host->on(&flame_module, FLAME_EVENT_SHUTDOWN, onShutdown, nullptr);
        say(FLAME_LOG_INFO, "ready: a sample every %d world ticks, mark key %d", g_everyTicks, g_markKey);
    }

}
