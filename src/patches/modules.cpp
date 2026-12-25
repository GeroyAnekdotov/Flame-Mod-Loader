//
// Module seam: Flame's side. The loader fills the list of modules; Flame starts them and calls
// their callbacks at its hook markers.
//

#include "modules.h"

#include <Windows.h>
#include <cstddef>
#include <cstdio>
#include <cstring>
#include <deque>
#include <string>
#include <vector>

#include <dk2/button/button_types.h>
#include <dk2/gui/ButtonCfg.h>
#include <dk2/gui/RenderButtonTextInfo.h>
#include <dk2/gui/WindowCfg.h>
#include <dk2/gui/main/main_layout.h>
#include <dk2_functions.h>
#include <patches/game_version_patch.h>
#include <patches/logging.h>
#include <patches/micro_patches.h>
#include <tools/flame_config.h>

// Read by the loader (PATCH.dll) from the file itself, before Flame.dll is there. It is declared here
// so that the file keeps it and explains it.
flame_config::define_flame_option<std::string> o_language(
    "flame:language", flame_config::OG_Config,
    "Language of the messages of Flame's loader: the name of a file of flame\\text without .toml (en, de, ru, ...)\n"
    "Empty: the language the game is set to. A text without a translation is shown in English\n"
    "The loader reads this from the file only, not from the command line",
    ""
);

namespace {

    struct Callback {
        uint32_t module;
        FlameEventFn fn;
        void *user;
    };
    // Each in module order, then in order of registration. Filled while the modules' init runs and never
    // changed afterwards, so an event can be fired from any thread.
    std::vector<Callback> g_callbacks[FLAME_EVENT_COUNT];
    bool g_initialized = false;
    bool g_shutDown = false;
    const FlameModuleInfo *g_inInit = nullptr;    // the module whose init runs: only it may register
    const FlameModuleInfo *g_inLayout = nullptr;  // the module whose FRONTEND_LAYOUT callback runs
    uint32_t g_loops = 0;

    struct Option {
        uint32_t module;
        const FlameOptionDecl *decl;
        std::string path;                 // Flame's registry keeps the pointer
        flame_config::flame_value value;  // Flame's cache of the current value
    };
    std::deque<Option> g_options;  // a deque: the registry keeps references to its elements
    bool g_optionsRegistered = false;

    struct Wrap {
        uint32_t module;
        int32_t window;
        uint32_t button, slot;
        void *fn, *previous;
    };
    std::vector<Wrap> g_wraps;
    dk2::WindowCfg **g_windows = nullptr;

    // The windows modules added buttons to. The game reads a window's table when it makes the front end, after
    // FRONTEND_LAYOUT; nothing but the window's description points to it.
    struct ExtendedWindow {
        int32_t window;
        std::vector<dk2::ButtonCfg> buttons;  // Flame's table with the added ones and the entry that ends it
        struct Added { uint32_t module, button; };
        std::vector<Added> added;
    };
    std::deque<ExtendedWindow> g_extended;

    const int kWindowPictures = 30;  // the pre-drawn labels one window can have (CFrontEndComponent::surf64_x16x30x6)
    dk2::RenderButtonTextInfo g_labels[kWindowPictures + 1];

    FlameBuild g_build = {sizeof(FlameBuild), FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE, _MSC_VER, ""};

    int __cdecl host_on(const FlameModuleInfo *self, uint32_t event, FlameEventFn fn, void *user);
    void *__cdecl host_previous(const char *decorated_name);
    void __cdecl host_log(const FlameModuleInfo *self, const char *text);
    void __cdecl host_log_at(const FlameModuleInfo *self, uint32_t level, const char *text);
    int __cdecl host_option_get(const FlameModuleInfo *self, const char *name, uint32_t type, void *out, uint32_t out_size);
    int __cdecl host_flame_switch(const char *name);
    const FlameBuild *__cdecl host_build();
    int __cdecl host_frontend_wrap(const FlameModuleInfo *self, int32_t window, uint32_t button, uint32_t slot,
                                   void *fn, void **previous);
    int __cdecl host_frontend_add(const FlameModuleInfo *self, int32_t window, uint32_t before, const void *description);
    void __cdecl seam_init();
    void __cdecl seam_fire(uint32_t event, void *data);
    void __cdecl seam_configure(const char *file);
    void **__cdecl seam_frontend_layout();
    void *__cdecl seam_frontend_labels(int32_t window, void *labels, uint32_t first_picture);
    int __cdecl seam_keyboard(uint32_t key, uint32_t pressed, uint32_t timestamp);
    void __cdecl seam_shutdown();

    const FlameHost g_host = {
        FLAME_MODULE_ABI, host_on, host_previous, host_log,
        host_log_at, host_option_get, host_flame_switch, host_build, host_frontend_wrap,
        host_frontend_add,
    };

}

// The loader checks the first four fields against its own build and fills the two lists.
EXTERN_C __declspec(dllexport) FlameModuleSeam _flame_modules = {
    FLAME_MODULE_ABI, _MSC_VER, FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE,
    0, nullptr, 0, nullptr,
    &g_host, seam_init, seam_fire,
    seam_configure, seam_frontend_layout, seam_frontend_labels, seam_keyboard, seam_shutdown,
};

namespace {

    // Index of a loaded module, or -1 for a pointer that is not the descriptor of one.
    int indexOf(const FlameModuleInfo *self) {
        for(uint32_t module = 0; module < _flame_modules.module_count; ++module) {
            if(_flame_modules.modules[module].info == self) return (int) module;
        }
        return -1;
    }

    const char *idOf(uint32_t module) { return _flame_modules.modules[module].info->id; }

    int __cdecl host_on(const FlameModuleInfo *self, uint32_t event, FlameEventFn fn, void *user) {
        if(event >= FLAME_EVENT_COUNT || fn == nullptr) return 0;
        if(self == nullptr || self != g_inInit) return 0;  // only during the module's own init
        int module = indexOf(self);
        if(module < 0) return 0;
        g_callbacks[event].push_back(Callback{(uint32_t) module, fn, user});  // init runs in module order
        return 1;
    }

    void *__cdecl host_previous(const char *decorated_name) {
        for(uint32_t i = 0; i < _flame_modules.replacement_count; ++i) {
            const FlameReplacement &r = _flame_modules.replacements[i];
            if(strcmp(r.name, decorated_name) == 0) return r.previous;
        }
        return nullptr;
    }

    void __cdecl host_log_at(const FlameModuleInfo *self, uint32_t level, const char *text) {
        if(indexOf(self) < 0 || text == nullptr) return;
        switch(level) {
        case FLAME_LOG_DEBUG:
            if(!patch::log::debugEnabled()) return;
            printf("[module %s] [d] %s\n", self->id, text);
            break;
        case FLAME_LOG_ERROR: printf("[module %s] ERROR: %s\n", self->id, text); break;
        default: printf("[module %s] %s\n", self->id, text); break;
        }
        fflush(stdout);
    }

    void __cdecl host_log(const FlameModuleInfo *self, const char *text) { host_log_at(self, FLAME_LOG_INFO, text); }

    int __cdecl host_option_get(const FlameModuleInfo *self, const char *name, uint32_t type, void *out, uint32_t out_size) {
        int module = indexOf(self);
        if(module < 0 || name == nullptr || out == nullptr) return 0;
        for(const Option &o : g_options) {
            if(o.module != (uint32_t) module || strcmp(o.decl->name, name) != 0) continue;
            if(o.decl->type != type) return 0;
            const flame_config::flame_value &v = o.value;  // of another type until the configuration is read
            switch(type) {
            case FLAME_OPTION_BOOL:
            case FLAME_OPTION_INT: {
                if(out_size < sizeof(int32_t)) return 0;
                int32_t value = o.decl->default_int;
                if(type == FLAME_OPTION_BOOL && v.ty == flame_config::VT_Boolean) value = v.bool_value ? 1 : 0;
                if(type == FLAME_OPTION_INT && v.ty == flame_config::VT_Int) value = v.int_value;
                memcpy(out, &value, sizeof(value));
                return 1;
            }
            case FLAME_OPTION_FLOAT: {
                if(out_size < sizeof(float)) return 0;
                float value = v.ty == flame_config::VT_Float ? v.float_value : o.decl->default_float;
                memcpy(out, &value, sizeof(value));
                return 1;
            }
            case FLAME_OPTION_TEXT: {
                const char *value = v.ty == flame_config::VT_String ? v.str_value.c_str() : o.decl->default_text;
                size_t size = strlen(value) + 1;
                if(out_size < size) return 0;
                memcpy(out, value, size);
                return 1;
            }
            }
            return 0;
        }
        return 0;
    }

    int __cdecl host_flame_switch(const char *name) { return name ? patch::switchByName(name) : -1; }

    const FlameBuild *__cdecl host_build() {
        if(const char *version = patch::game_version_patch::getFileVersion()) g_build.version_text = version;
        return &g_build;
    }

    // ---- front end ----

    size_t slotOffset(uint32_t slot) {
        switch(slot) {
        case FLAME_BUTTON_LEFT_CLICK: return offsetof(dk2::ButtonCfg, leftClickHandler);
        case FLAME_BUTTON_RIGHT_CLICK: return offsetof(dk2::ButtonCfg, rightClickHandler);
        case FLAME_BUTTON_ARG1: return offsetof(dk2::ButtonCfg, clickHandler_arg1);
        case FLAME_BUTTON_ARG2: return offsetof(dk2::ButtonCfg, clickHandler_arg2);
        case FLAME_BUTTON_TICK: return offsetof(dk2::ButtonCfg, tickFun);
        case FLAME_BUTTON_RENDER: return offsetof(dk2::ButtonCfg, renderFun);
        default: return 0;
        }
    }

    bool isCode(void *address) {
        MEMORY_BASIC_INFORMATION info;
        if(!VirtualQuery(address, &info, sizeof(info)) || info.State != MEM_COMMIT) return false;
        return (info.Protect & (PAGE_EXECUTE | PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY)) != 0;
    }

    // Whether Flame's table of that front-end window has a button with this id.
    bool windowHasButton(int32_t window, uint32_t button) {
        if(g_windows == nullptr || button == 0xFFFFFFFF) return false;
        for(dk2::WindowCfg **w = g_windows; (*w)->idx != -1; ++w) {
            if((*w)->idx != window || (*w)->pButtonCfg_list == nullptr) continue;
            for(dk2::ButtonCfg *b = (*w)->pButtonCfg_list; b->idx != 0xFFFFFFFF; ++b) {
                if(b->idx == button) return true;
            }
        }
        return false;
    }

    const char *slotName(uint32_t slot) {
        static const char *const names[FLAME_BUTTON_SLOT_COUNT] = {"left click", "right click", "argument 1", "argument 2", "tick", "render"};
        return slot < FLAME_BUTTON_SLOT_COUNT ? names[slot] : "?";
    }

    int __cdecl host_frontend_wrap(const FlameModuleInfo *self, int32_t window, uint32_t button, uint32_t slot,
                                   void *fn, void **previous) {
        int module = indexOf(self);
        if(module < 0 || self != g_inLayout || g_windows == nullptr) return 0;  // only inside its FRONTEND_LAYOUT callback
        if(slot >= FLAME_BUTTON_SLOT_COUNT || fn == nullptr || previous == nullptr || button == 0xFFFFFFFF) return 0;
        const FlameLoadedModule &loaded = _flame_modules.modules[module];
        if((uint8_t *) fn < (uint8_t *) loaded.base || (uint8_t *) fn >= (uint8_t *) loaded.base + loaded.size) return 0;
        dk2::ButtonCfg *found = nullptr;
        for(dk2::WindowCfg **w = g_windows; (*w)->idx != -1; ++w) {
            if((*w)->idx != window || (*w)->pButtonCfg_list == nullptr) continue;
            for(dk2::ButtonCfg *b = (*w)->pButtonCfg_list; b->idx != 0xFFFFFFFF; ++b) {
                if(b->idx != button) continue;
                if(found) return 0;  // two buttons of the window have this id
                found = b;
            }
        }
        if(found == nullptr) return 0;
        void *field = (uint8_t *) found + slotOffset(slot), *old;
        memcpy(&old, field, sizeof(old));
        bool mayBeEmpty = slot != FLAME_BUTTON_ARG1 && slot != FLAME_BUTTON_ARG2;
        if(old == nullptr ? !mayBeEmpty : !isCode(old)) return 0;
        memcpy(field, &fn, sizeof(fn));
        *previous = old;
        // who is behind this wrapper: an earlier module, or the game
        const char *behind = "the game";
        for(const ExtendedWindow &e : g_extended) {
            for(const auto &a : e.added) {
                if(e.window == window && a.button == button) behind = idOf(a.module);
            }
        }
        for(const Wrap &w : g_wraps) {
            if(w.window == window && w.button == button && w.slot == slot) behind = idOf(w.module);
        }
        printf("[module %s] wraps front-end window %d button %u %s; behind it: %s\n",
               self->id, (int) window, (unsigned) button, slotName(slot), behind);
        g_wraps.push_back({(uint32_t) module, window, button, slot, fn, old});
        return 1;
    }

    // A function of the game named in a module's source (or in Flame's) is a jump through the import table there.
    // The function behind that jump, or the address itself.
    void *behindImport(void *address) {
        auto *code = (const uint8_t *) address;
        if(!isCode(address) || !isCode((void *) (code + 5)) || code[0] != 0xFF || code[1] != 0x25) return address;
        void **slot;
        memcpy(&slot, code + 2, sizeof(slot));
        MEMORY_BASIC_INFORMATION info;
        if(!VirtualQuery(slot, &info, sizeof(info)) || info.State != MEM_COMMIT || (info.Protect & (PAGE_NOACCESS | PAGE_GUARD))) return address;
        return isCode(*slot) ? *slot : address;
    }

    int __cdecl host_frontend_add(const FlameModuleInfo *self, int32_t window, uint32_t before, const void *description) {
        int module = indexOf(self);
        if(module < 0 || self != g_inLayout || g_windows == nullptr || description == nullptr) return 0;
        dk2::ButtonCfg added;
        memcpy(&added, description, sizeof(added));
        if(added.idx == 0 || added.idx == 0xFFFFFFFF) return 0;  // 0 ends a list of labels, -1 a list of buttons
        if(added.kind < BT_CClickButton || added.kind > BT_CClickTextButton) return 0;
        for(void **field : {&added.leftClickHandler, &added.rightClickHandler, &added.tickFun, &added.renderFun}) {
            void *fn;
            memcpy(&fn, field, sizeof(fn));
            if(fn == nullptr) continue;
            if(!isCode(fn)) return 0;
            fn = behindImport(fn);
            // Flame knows a button with a text by these two render functions (button_render.cpp)
            for(auto *known : {dk2::CClickButton_render_532670, dk2::CButton_render_541F50}) {
                if(behindImport((void *) known) == fn) fn = (void *) known;
            }
            memcpy(field, &fn, sizeof(fn));
        }
        dk2::WindowCfg *cfg = nullptr;
        for(dk2::WindowCfg **w = g_windows; (*w)->idx != -1; ++w) {
            if((*w)->idx != window) continue;
            if(cfg) return 0;  // two windows have this id
            cfg = *w;
        }
        if(cfg == nullptr || cfg->pButtonCfg_list == nullptr) return 0;
        size_t count = 0, at = 0;
        int places = 0, texts = 0;
        auto hasText = [](const dk2::ButtonCfg &b) { return b.kind == BT_CTextBox || b.kind == BT_CClickButton ? b.textId != 0 : false; };
        for(const dk2::ButtonCfg *b = cfg->pButtonCfg_list; b->idx != 0xFFFFFFFF; ++b, ++count) {
            if(b->idx == added.idx) return 0;
            if(b->idx == before) {
                at = count;
                ++places;
            }
            if(hasText(*b)) ++texts;
        }
        if(before == FLAME_BUTTON_AT_END) {
            if((cfg->flags & 1) != 0) return 0;  // the game repeats the last button of such a window
            at = count;
        } else if(places != 1) return 0;
        if(hasText(added) && texts >= kWindowPictures) return 0;
        ExtendedWindow *extended = nullptr;
        for(ExtendedWindow &e : g_extended) {
            if(e.window == window) extended = &e;
        }
        if(extended && extended->added.size() >= FLAME_ADDED_BUTTON_MAX) return 0;
        if(extended == nullptr) {
            extended = &g_extended.emplace_back();
            extended->window = window;
            extended->buttons.assign(cfg->pButtonCfg_list, cfg->pButtonCfg_list + count + 1);  // with its end
        }
        extended->buttons.insert(extended->buttons.begin() + at, added);
        extended->added.push_back({(uint32_t) module, added.idx});
        cfg->pButtonCfg_list = extended->buttons.data();
        char place[32] = "at the end";
        if(before != FLAME_BUTTON_AT_END) snprintf(place, sizeof(place), "before button %u", (unsigned) before);
        printf("[module %s] adds button %u to front-end window %d %s\n", self->id, (unsigned) added.idx, (int) window, place);
        return 1;
    }

    void __cdecl seam_init() { patch::modules::init(); }
    void __cdecl seam_fire(uint32_t event, void *data) { patch::modules::fire(event, data); }
    void __cdecl seam_configure(const char *file) {
        patch::modules::registerOptions();
        std::string path = file;
        flame_config::load(path);
        flame_config::save();
    }
    void **__cdecl seam_frontend_layout() { return (void **) main_layout(); }
    void *__cdecl seam_frontend_labels(int32_t window, void *labels, uint32_t first_picture) {
        return patch::modules::frontendLabels(window, labels, first_picture);
    }
    int __cdecl seam_keyboard(uint32_t key, uint32_t pressed, uint32_t timestamp) {
        return patch::modules::keyboard(key, pressed != 0, timestamp) ? 1 : 0;
    }
    void __cdecl seam_shutdown() { patch::modules::shutdown(); }

}

void patch::modules::registerOptions() {
    if(g_optionsRegistered) return;
    g_optionsRegistered = true;
    for(uint32_t module = 0; module < _flame_modules.module_count; ++module) {
        const FlameModuleInfo *info = _flame_modules.modules[module].info;
        for(uint32_t i = 0; i < info->option_count; ++i) {
            const FlameOptionDecl &decl = info->options[i];
            // the id is unique among the modules, and Flame has no option below this root of its own
            Option &o = g_options.emplace_back();
            o.module = module;
            o.decl = &decl;
            o.path = std::string(flame_config::modules_root) + ":" + info->id + ":" + decl.name;
            flame_config::flame_value preset;
            switch(decl.type) {
            case FLAME_OPTION_BOOL: preset = flame_config::flame_value(decl.default_int != 0); break;
            case FLAME_OPTION_INT: preset = flame_config::flame_value((int) decl.default_int); break;
            case FLAME_OPTION_FLOAT: preset = flame_config::flame_value(decl.default_float); break;
            default: preset = flame_config::flame_value(decl.default_text); break;
            }
            flame_config::_register_flame_option(o.path.c_str(), flame_config::OG_Config, decl.help ? decl.help : "",
                                                 std::move(preset), o.value);
        }
    }
}

void patch::modules::init() {
    if(g_initialized || _flame_modules.module_count == 0) return;
    g_initialized = true;
    registerOptions();  // no-op when Flame's start-up did it before reading the configuration
    for(uint32_t i = 0; i < _flame_modules.module_count; ++i) {
        const FlameModuleInfo *info = _flame_modules.modules[i].info;
        printf("[module %s] %s, %s\n", info->id, info->version, _flame_modules.modules[i].file);
        g_inInit = info;
        if(info->init) info->init(&g_host);
        g_inInit = nullptr;
    }
    fflush(stdout);
}

bool patch::modules::listening(uint32_t event) {
    return event < FLAME_EVENT_COUNT && !g_callbacks[event].empty();
}

void patch::modules::fire(uint32_t event, void *data) {
    if(event >= FLAME_EVENT_COUNT) return;
    const auto &list = g_callbacks[event];
    if(event == FLAME_EVENT_SHUTDOWN) {
        for(size_t i = list.size(); i-- > 0;) list[i].fn(event, data, list[i].user);
        return;
    }
    for(const Callback &callback : list) callback.fn(event, data, callback.user);
}

FlameLoopInfo patch::modules::beginLoop(uint32_t kind, uint32_t playMode, bool fromSave) {
    return {sizeof(FlameLoopInfo), kind, playMode, fromSave ? 1u : 0u, ++g_loops};
}

void patch::modules::saveResult(const char *path, bool ok) {
    if(!listening(FLAME_EVENT_SAVE_RESULT)) return;
    FlameSaveResult data = {sizeof(FlameSaveResult), ok ? 1u : 0u, path};
    fire(FLAME_EVENT_SAVE_RESULT, &data);
}

void patch::modules::loadResult(const char *path, bool ok, bool inPlace, uint32_t tickBefore) {
    if(!listening(FLAME_EVENT_LOAD_RESULT)) return;
    FlameLoadResult data = {sizeof(FlameLoadResult), ok ? 1u : 0u, inPlace ? 1u : 0u, tickBefore, path};
    fire(FLAME_EVENT_LOAD_RESULT, &data);
}

bool patch::modules::keyboard(uint32_t key, bool pressed, uint32_t timestamp) {
    const auto &list = g_callbacks[FLAME_EVENT_KEYBOARD];
    if(list.empty()) return false;
    FlameKey data = {sizeof(FlameKey), key, pressed ? 1u : 0u, timestamp, 0};
    bool handled = false;
    for(const Callback &callback : list) {  // every module is called; what one took stays taken
        data.handled = handled ? 1 : 0;
        callback.fn(FLAME_EVENT_KEYBOARD, &data, callback.user);
        handled = handled || data.handled != 0;
    }
    return handled;
}

void patch::modules::frontendLayout(void **windows) {
    const auto &list = g_callbacks[FLAME_EVENT_FRONTEND_LAYOUT];
    g_windows = (dk2::WindowCfg **) windows;  // also asked when the labels are checked
    if(list.empty()) return;
    for(const Callback &callback : list) {
        g_inLayout = _flame_modules.modules[callback.module].info;
        callback.fn(FLAME_EVENT_FRONTEND_LAYOUT, nullptr, callback.user);
    }
    g_inLayout = nullptr;
    fflush(stdout);
}

void *patch::modules::frontendLabels(int32_t window, void *labels, uint32_t firstPicture) {
    const auto &list = g_callbacks[FLAME_EVENT_FRONTEND_LABELS];
    if(list.empty() || firstPicture >= (uint32_t) kWindowPictures) return labels;
    // Flame's copy of the game's list; the room is what the window's pictures leave
    uint32_t capacity = kWindowPictures - firstPicture, count = 0;
    auto *game = (const dk2::RenderButtonTextInfo *) labels;
    for(; game && game[count].btnId; ++count) {
        if(count == capacity) return labels;  // already full: nothing can be added
        g_labels[count] = game[count];
    }
    static dk2::RenderButtonTextInfo before[kWindowPictures + 1];
    for(const Callback &callback : list) {
        memset(&g_labels[count], 0, (kWindowPictures + 1 - count) * sizeof(g_labels[0]));
        memcpy(before, g_labels, sizeof(before));
        FlameFrontendLabels data = {sizeof(FlameFrontendLabels), window, g_labels, count, capacity, firstPicture};
        callback.fn(FLAME_EVENT_FRONTEND_LABELS, &data, callback.user);
        // a module appends; it does not touch what is there and does not exceed the room
        bool ok = data.count >= count && data.count <= capacity
                  && memcmp(before, g_labels, count * sizeof(g_labels[0])) == 0;
        for(uint32_t i = count; ok && i < data.count; ++i) {
            ok = g_labels[i].btnId != 0 && memchr(g_labels[i].mbstr, 0, sizeof(g_labels[i].mbstr)) != nullptr;
        }
        if(!ok) {
            memcpy(g_labels, before, sizeof(before));
            printf("[module %s] ERROR: its change of the labels of front-end window %d was undone: a module only "
                   "appends complete entries, up to the capacity\n", idOf(callback.module), (int) window);
            fflush(stdout);
            continue;
        }
        // The game looks for the button of every label and never stops looking for one the window does not have:
        // such a label would hang the game in its front end (seen in the game, 2026-12-24).
        uint32_t stray = 0;
        for(uint32_t i = count; i < data.count && !stray; ++i) {
            if(!windowHasButton(window, (uint32_t) g_labels[i].btnId)) stray = (uint32_t) g_labels[i].btnId;
        }
        if(stray) {
            memcpy(g_labels, before, sizeof(before));
            printf("[module %s] ERROR: its change of the labels of front-end window %d was undone: button %u is not "
                   "a button of that window\n", idOf(callback.module), (int) window, (unsigned) stray);
            fflush(stdout);
            continue;
        }
        count = data.count;
    }
    memset(&g_labels[count], 0, (kWindowPictures + 1 - count) * sizeof(g_labels[0]));  // the entry that ends the list
    return count ? g_labels : labels;
}

void *patch::modules::frontendOriginal(int32_t window, uint32_t button, void *fn) {
    // from the outermost wrapper of this button inwards; one function may wrap several buttons
    for(size_t i = g_wraps.size(); i-- > 0;) {
        const Wrap &w = g_wraps[i];
        if(w.window == window && w.button == button && w.slot == FLAME_BUTTON_RENDER && w.fn == fn) fn = w.previous;
    }
    return fn;
}

void patch::modules::shutdown() {
    if(!g_initialized || g_shutDown) return;
    g_shutDown = true;
    fire(FLAME_EVENT_SHUTDOWN, nullptr);
    fflush(stdout);
}
