//
// Test module "recorder" of module interface 2.
//
// - declares four options and reads them
// - uses every service of the host table, and tries what the host must refuse
// - prints every event with the data it carries
// - takes one key (F12) away from the game
//
// It observes; it does not change what the game does, apart from that key.
//

#include <cstdarg>
#include <cstdio>
#include <cstring>

#include <flame_module.h>

namespace {

    const FlameOptionDecl kOptions[] = {
        {"verbose", FLAME_OPTION_BOOL, "Print more\n", 1, 0.0f, nullptr},
        {"number", FLAME_OPTION_INT, "A number\n", 5, 0.0f, nullptr},
        {"ratio", FLAME_OPTION_FLOAT, "A ratio\n", 0, 1.5f, nullptr},
        {"label", FLAME_OPTION_TEXT, "A text\n", 0, 0.0f, "keeper"},
    };

    void __cdecl init(const FlameHost *host);

}

FLAME_MODULE_WITH_OPTIONS("recorder", "2.0", init, kOptions, 4);

namespace {

    const uint32_t kF12 = 0x58;  // DIK_F12
    int g_passes = 0, g_worldTicks = 0, g_frames = 0;

    void say(const char *format, ...) {
        char text[320];
        va_list args;
        va_start(args, format);
        vsnprintf(text, sizeof(text), format, args);
        va_end(args);
        flame_host->log(&flame_module, text);
    }

    void __cdecl late(uint32_t, void *, void *) {}

    void __cdecl onEvent(uint32_t event, void *data, void *user) {
        switch(event) {
        case FLAME_EVENT_ALL_READY_TO_START: {
            void *previous = nullptr;
            say("ALL_READY_TO_START: data %s, user %d; registering now is %s; wrapping a button now is %s",
                data ? "set" : "null", (int) (intptr_t) user,
                flame_host->on(&flame_module, FLAME_EVENT_SHUTDOWN, late, nullptr) ? "accepted" : "refused",
                flame_host->frontend_wrap(&flame_module, 47, 1, FLAME_BUTTON_RENDER, (void *) late, &previous) ? "accepted" : "refused");
            break;
        }
        case FLAME_EVENT_BEFORE_GAME_LOOP:
        case FLAME_EVENT_AFTER_GAME_LOOP: {
            auto *loop = (const FlameLoopInfo *) data;
            say("%s: size %u, kind %u, play mode %u, from save %u, serial %u%s", event == FLAME_EVENT_BEFORE_GAME_LOOP ? "BEFORE_GAME_LOOP" : "AFTER_GAME_LOOP",
                loop->size, loop->kind, loop->play_mode, loop->from_save, loop->serial, loop->size == sizeof(FlameLoopInfo) ? "" : " SIZE?");
            if(event == FLAME_EVENT_AFTER_GAME_LOOP) say("counted: %d passes, %d world ticks, %d frames", g_passes, g_worldTicks, g_frames);
            break;
        }
        case FLAME_EVENT_TICK_GAME_LOOP:
            if(++g_passes == 1) say("TICK_GAME_LOOP: serial %u", ((const FlameLoopInfo *) data)->serial);
            break;
        case FLAME_EVENT_WORLD_TICK: {
            auto *tick = (const FlameWorldTick *) data;
            ++g_worldTicks;
            say("WORLD_TICK: size %u, game tick %u, session %s", tick->size, tick->game_tick, tick->game_session ? "set" : "null");
            break;
        }
        case FLAME_EVENT_FRAME_DRAWN: {
            auto *frame = (const FlameFrame *) data;
            ++g_frames;
            say("FRAME_DRAWN: size %u, loop serial %u, will present %u", frame->size, frame->loop->serial, frame->will_present);
            break;
        }
        case FLAME_EVENT_SAVE_RESULT: {
            auto *save = (const FlameSaveResult *) data;
            say("SAVE_RESULT: ok %u, path %s", save->ok, save->path);
            break;
        }
        case FLAME_EVENT_LOAD_RESULT: {
            auto *load = (const FlameLoadResult *) data;
            say("LOAD_RESULT: ok %u, in place %u, tick before %u, path %s", load->ok, load->in_place, load->game_tick_before, load->path);
            break;
        }
        case FLAME_EVENT_KEYBOARD: {
            auto *key = (FlameKey *) data;
            say("KEYBOARD: key %02X %s, handled before me %u", key->key, key->pressed ? "down" : "up", key->handled);
            if(key->key == kF12) key->handled = 1;
            break;
        }
        case FLAME_EVENT_SHUTDOWN:
            say("SHUTDOWN");
            break;
        default: break;
        }
    }

    void __cdecl init(const FlameHost *host) {
        int32_t verbose = -1, number = -1, wrong = 77;
        float ratio = -1;
        char label[64] = "?", tiny[2] = "?";
        int a = host->option_get(&flame_module, "verbose", FLAME_OPTION_BOOL, &verbose, sizeof(verbose));
        int b = host->option_get(&flame_module, "number", FLAME_OPTION_INT, &number, sizeof(number));
        int c = host->option_get(&flame_module, "ratio", FLAME_OPTION_FLOAT, &ratio, sizeof(ratio));
        int d = host->option_get(&flame_module, "label", FLAME_OPTION_TEXT, label, sizeof(label));
        say("options read %d%d%d%d: verbose %d, number %d, ratio %.2f, label %s", a, b, c, d, verbose, number, ratio, label);
        say("options refused: another type %d, unknown name %d, small buffer %d, value untouched %d",
            host->option_get(&flame_module, "number", FLAME_OPTION_TEXT, label, sizeof(label)),
            host->option_get(&flame_module, "nothing", FLAME_OPTION_INT, &wrong, sizeof(wrong)),
            host->option_get(&flame_module, "label", FLAME_OPTION_TEXT, tiny, sizeof(tiny)), wrong == 77);
        say("switches: response_to_threat_fix %d, backstab_fix %d, no_such_switch %d",
            host->flame_switch("response_to_threat_fix"), host->flame_switch("backstab_fix"), host->flame_switch("no_such_switch"));
        const FlameBuild *build = host->build();
        say("build: size %u, revision %s, interface %s, compiler %s", build->size,
            strcmp(build->revision, FLAME_BUILD_REVISION) == 0 ? "mine" : "ANOTHER",
            strcmp(build->interface_hash, FLAME_BUILD_INTERFACE) == 0 ? "mine" : "ANOTHER", build->msc_ver == _MSC_VER ? "mine" : "ANOTHER");
        host->log_at(&flame_module, FLAME_LOG_ERROR, "an error line");
        host->log_at(&flame_module, FLAME_LOG_DEBUG, "a debug line");
        int accepted = 0;
        for(uint32_t event = 0; event < FLAME_EVENT_COUNT; ++event) {
            if(event == FLAME_EVENT_FRONTEND_LAYOUT || event == FLAME_EVENT_FRONTEND_LABELS) continue;
            accepted += host->on(&flame_module, event, onEvent, (void *) 7);
        }
        say("registered %d events; an unknown event is %s; a null function is %s", accepted,
            host->on(&flame_module, FLAME_EVENT_COUNT, onEvent, nullptr) ? "accepted" : "refused",
            host->on(&flame_module, FLAME_EVENT_SHUTDOWN, nullptr, nullptr) ? "accepted" : "refused");
    }

}
