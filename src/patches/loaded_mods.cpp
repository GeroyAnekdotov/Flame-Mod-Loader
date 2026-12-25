//
// The list "Loaded mods". See loaded_mods.h.
//

#include "loaded_mods.h"

#include <Windows.h>
#include <algorithm>
#include <cstdio>
#include <memory>
#include <string>
#include <vector>

#include <dk2/button/CButton.h>
#include <dk2/button/button_types.h>
#include <dk2/gui/main/main_layout.h>
#include <dk2/utils/Bgraf.h>
#include <dk2_functions.h>
#include <dk2_globals.h>
#include <flame_module.h>
#include <patches/alternative_resources.h>
#include <patches/big_resolution_fix/hires_menu.h>
#include <patches/gui/button_id.h>
#include <patches/logging.h>
#include <tools/flame_loader/logging.h>
#include <tools/flame_loader/text.h>

#define thread_local
#include "toml.hpp"

EXTERN_C FlameModuleSeam _flame_modules;

// The reader of flame\text is the loader's own, compiled into Flame.dll as well; this is where its warnings go.
void loader::log::warn(const char *format, ...) {
    char line[1024];
    va_list args;
    va_start(args, format);
    vsnprintf(line, sizeof(line), format, args);
    va_end(args);
    printf("%s\n", line);
}

namespace {

    enum Kind { MODULE, PACK, MODULE_AND_PACK, FILES };
    enum State {
        LOADED,          // the module is in the game and was started
        ACTIVE,          // the game looks its files up in this resource pack first
        INSTALLED,       // files of the game's folder: their use cannot be told
        DISABLED,        // installed, but not enabled in the Mod Manager
        NO_MODULE,       // enabled, but its module is not in the game
        NO_FOLDER,       // named in flame:alt-resources, but there is no such folder
        NOT_IN_USE,      // enabled, but not named in flame:alt-resources
    };

    struct Mod {
        std::string id, name, version;  // UTF-8
        Kind kind;
        State state;
    };

    std::vector<Mod> g_mods;
    unsigned g_running = 0;  // loaded or active
    bool g_ready = false;
    unsigned g_page = 0;

    const unsigned kRows = 14;
    const size_t kLongestName = 44, kLongestVersion = 16;

    // ---- what is loaded ----

    std::string gamePath(const std::string &relative) { return std::string(dk2::fs_getExeDir()) + relative; }

    bool folder(const std::string &path) {
        DWORD attributes = GetFileAttributesA(path.c_str());
        return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY);
    }

    std::string textOf(const toml::value &table, const char *key) {
        if(!table.contains(key) || !table.at(key).is_string()) return {};
        return table.at(key).as_string();
    }
    bool isTrue(const toml::value &table, const char *key) {
        return table.contains(key) && table.at(key).is_boolean() && table.at(key).as_boolean();
    }

    bool readToml(const std::string &path, toml::value &out) {
        if(GetFileAttributesA(path.c_str()) == INVALID_FILE_ATTRIBUTES) return false;
        try {
            out = toml::parse(path);
            return out.is_table();
        } catch (const std::exception &e) {
            printf("[mods] %s cannot be read: %s\n", path.c_str(), e.what());
            return false;
        }
    }

    struct Listed {
        std::string id, name, version;
        bool enabled, resources;
        std::vector<std::string> modules;
    };

    std::vector<Listed> managersList() {
        std::vector<Listed> out;
        toml::value file;
        if(!readToml(gamePath("flame\\manager\\installed.toml"), file)) return out;
        if(!file.contains("mod") || !file.at("mod").is_array()) return out;
        for(const toml::value &mod : file.at("mod").as_array()) {
            if(!mod.is_table()) continue;
            Listed &l = out.emplace_back();
            l.id = textOf(mod, "id");
            l.name = textOf(mod, "name");
            l.version = textOf(mod, "version");
            l.enabled = isTrue(mod, "enabled");
            l.resources = isTrue(mod, "resources");
            if(mod.contains("modules") && mod.at("modules").is_array()) {
                for(const toml::value &id : mod.at("modules").as_array()) if(id.is_string()) l.modules.push_back(id.as_string());
            }
        }
        return out;
    }

    void collect() {
        struct Runs { std::string id, version; bool shown = false; };
        std::vector<Runs> modules, packs;
        for(uint32_t i = 0; i < _flame_modules.module_count; ++i) {
            const FlameModuleInfo *info = _flame_modules.modules[i].info;
            modules.push_back({info->id, info->version ? info->version : ""});
        }
        for(const std::string &name : patch::alternative_resources::packs()) if(!name.empty()) packs.push_back({name, ""});

        const auto find = [](std::vector<Runs> &list, const std::string &id) -> Runs * {
            for(Runs &r : list) if(_stricmp(r.id.c_str(), id.c_str()) == 0) return &r;
            return nullptr;
        };
        for(const Listed &l : managersList()) {
            Mod mod {l.id, l.name.empty() ? l.id : l.name, l.version, FILES, INSTALLED};
            if(!l.modules.empty()) mod.kind = l.resources ? MODULE_AND_PACK : MODULE;
            else if(l.resources) mod.kind = PACK;
            // what runs decides, not what the manager wrote
            unsigned running = 0;
            for(const std::string &id : l.modules) {
                Runs *r = find(modules, id);
                if(!r) continue;
                r->shown = true;
                ++running;
            }
            Runs *pack = l.resources ? find(packs, l.id) : nullptr;
            if(pack) pack->shown = true;
            if(!l.enabled && !running && !pack) mod.state = DISABLED;
            else if(running < l.modules.size()) mod.state = NO_MODULE;
            else if(l.resources && !pack) mod.state = NOT_IN_USE;
            else if(pack && !folder(gamePath("flame\\resources\\" + pack->id))) mod.state = NO_FOLDER;
            else if(running) mod.state = LOADED;
            else if(pack) mod.state = ACTIVE;
            g_mods.push_back(mod);
        }
        // what was put into the game's folder by hand
        for(const Runs &r : modules) if(!r.shown) g_mods.push_back({r.id, r.id, r.version, MODULE, LOADED});
        for(const Runs &r : packs) {
            if(r.shown) continue;
            std::string dir = gamePath("flame\\resources\\" + r.id);
            bool there = folder(dir);
            if(!there && patch::alternative_resources::suggested(r.id)) continue;  // Flame's own default names packs nobody installed
            Mod mod {r.id, text::fromSystem(r.id.c_str()), "", PACK, there ? ACTIVE : NO_FOLDER};
            toml::value info;
            if(there && readToml(dir + "\\resource.toml", info) && info.contains("resource") && info.at("resource").is_table()) {
                const toml::value &resource = info.at("resource");
                if(std::string name = textOf(resource, "name"); !name.empty()) mod.name = name;
                mod.version = textOf(resource, "version");
            }
            g_mods.push_back(mod);
        }
        // what runs or should run first, each part in the order it had
        std::stable_sort(g_mods.begin(), g_mods.end(), [](const Mod &a, const Mod &b) { return (a.state != DISABLED) > (b.state != DISABLED); });
        for(const Mod &mod : g_mods) if(mod.state == LOADED || mod.state == ACTIVE) ++g_running;
    }

    const char *key(Kind kind) {
        switch(kind) {
        case MODULE: return "mods.kind_module";
        case PACK: return "mods.kind_resources";
        case MODULE_AND_PACK: return "mods.kind_both";
        default: return "mods.kind_files";
        }
    }
    const char *key(State state) {
        switch(state) {
        case LOADED: return "mods.loaded";
        case ACTIVE: return "mods.active";
        case INSTALLED: return "mods.installed";
        case DISABLED: return "mods.disabled";
        case NO_MODULE: return "mods.failed_module";
        case NO_FOLDER: return "mods.failed_folder";
        default: return "mods.failed_not_in_use";
        }
    }
    bool failed(State state) { return state == NO_MODULE || state == NO_FOLDER || state == NOT_IN_USE; }

    std::vector<Mod> &mods() {
        if(!g_ready) {
            g_ready = true;
            collect();
        }
        return g_mods;
    }

    unsigned pages() { return std::max(1u, (unsigned) (mods().size() + kRows - 1) / kRows); }

    // ---- drawing ----

    std::wstring shortened(const std::string &utf8, size_t longest) {
        std::wstring text = text::wide(utf8);
        if(text.size() > longest) text = text.substr(0, longest - 3) + L"...";
        return text;
    }

    // a text as the game's fonts take it
    struct GameText {
        uint8_t bytes[512];
        explicit GameText(const std::wstring &text) {
            memset(bytes, 0, sizeof(bytes));
            // The game ends a text at the first character its fonts do not have; such a one is shown as a plain one.
            std::wstring copy = text.substr(0, 200);
            for(wchar_t &c : copy) {
                wchar_t one[2] = {c, 0};
                uint8_t shown[16] = {};
                if(dk2::UniToMb_convert(one, shown, sizeof(shown)) && shown[0]) continue;
                c = c == 0x2013 || c == 0x2014 ? L'-' : c == 0x2018 || c == 0x2019 ? L'\'' : L'?';
            }
            if(!dk2::UniToMb_convert(copy.data(), bytes, sizeof(bytes))) bytes[0] = 0;
        }
        explicit GameText(const char *key, const std::vector<text::Arg> &args = {}) : GameText(text::wide(text::line(key, args).shown)) {}
    };

    dk2::AABB onScreen(dk2::CFrontEndComponent *front, int x, int y, int width, int height) {
        dk2::AABB area {x, y, x + width, y + height}, scaled;
        return *front->cgui_manager.scaleAabb_2560_1920(&scaled, &area);
    }

    enum Align { LEFT = 0, RIGHT = 1, CENTRE = 2 };
    const dk2::Bgraf kPlain {0xBF, 0xBF, 0xBF, 0xFF, 0}, kBright {0xFF, 0xFF, 0xFF, 0xFF, 0}, kGold {0x40, 0xB0, 0xE0, 0xFF, 0},
        kGrey {0x80, 0x80, 0x80, 0xFF, 0}, kGreen {0x70, 0xD0, 0x70, 0xFF, 0}, kRed {0x50, 0x60, 0xF0, 0xFF, 0};

    void draw(const GameText &text, dk2::AABB area, const dk2::FontObj &font, const dk2::Bgraf &colour, Align align) {
        int status = 0;
        uint8_t storage[sizeof(dk2::MyTextRenderer)];
        auto &renderer = *(dk2::MyTextRenderer *) storage;
        renderer.constructor();
        // the game's own spare font object, as its button texts use it: a copy, so that the colour stays here
        dk2::g_FontObj1_instance.assign_constructor((dk2::FontObj *) &font);
        // Blend the half-covered pixels at the edges of the letters with what is on the screen, as loadFonts sets it for every
        // font. The game's button texts switch that off (reset_f10): they are drawn into a texture of their own first.
        dk2::g_FontObj1_instance.checkFlag8(&status);
        dk2::Bgraf copy = colour;
        dk2::g_FontObj1_instance.setColor(&status, &copy);
        renderer.selectMyCR(&status, align);
        renderer.selectMyTR(&status, 2);
        renderer.renderText(&status, &area, (uint8_t *) text.bytes, &dk2::g_FontObj1_instance, NULL);
        renderer.destructor();
    }

    // Darkens a part of the surface the front end draws its texts on, so that they can be read above the dungeon.
    void darken(const dk2::AABB &layout) {
        // the texts find their way to a larger menu by themselves, these pixels are written directly
        const RECT screen = patch::hires_menu::guiToScreen({layout.minX, layout.minY, layout.maxX, layout.maxY});
        const dk2::AABB area {screen.left, screen.top, screen.right, screen.bottom};
        dk2::MySurface *surface = dk2::g_myRenderSurface;
        if(!surface || !surface->lpSurface || surface->lPitch <= 0) return;
        const dk2::MySurfDesc &d = surface->desc;
        const unsigned bytes = d.dwRGBBitCount / 8;
        if(bytes != 2 && bytes != 4) return;
        // a quarter of every colour: each channel without its two lowest bits, moved down by two
        const uint32_t colours = d.dwRBitMask | d.dwGBitMask | d.dwBBitMask;
        uint32_t keep = 0;
        for(uint32_t mask : {d.dwRBitMask, d.dwGBitMask, d.dwBBitMask}) keep |= mask & (mask >> 2);
        const int left = std::max(0, area.minX), right = std::min(surface->size.w, area.maxX);
        for(int y = std::max(0, area.minY); y < std::min(surface->size.h, area.maxY); ++y) {
            uint8_t *row = (uint8_t *) surface->lpSurface + y * surface->lPitch;
            for(int x = left; x < right; ++x) {
                if(bytes == 2) {
                    uint16_t &pixel = ((uint16_t *) row)[x];
                    pixel = (uint16_t) ((pixel & ~colours) | ((pixel >> 2) & keep));
                } else {
                    uint32_t &pixel = ((uint32_t *) row)[x];
                    pixel = (pixel & ~colours) | ((pixel >> 2) & keep);
                }
            }
        }
    }

    // ---- the main menu ----

    const int kLeft = 200, kWidth = 2160, kTop = 400, kRow = 76;

    void __cdecl renderWindow(dk2::CButton *btn, dk2::CFrontEndComponent *front) {
        darken(onScreen(front, kLeft - 60, 200, kWidth + 120, kTop + kRow * (int) kRows + 60 - 200));
        draw(GameText("mods.title"), onScreen(front, kLeft, 220, kWidth, 150), dk2::g_FontObj6_instance, kGold, CENTRE);
        const std::vector<Mod> &list = mods();
        if(list.empty()) {
            draw(GameText("mods.none"), onScreen(front, kLeft, kTop + 2 * kRow, kWidth, kRow), dk2::g_FontObj2_instance, kPlain, CENTRE);
            return;
        }
        int y = kTop;
        for(size_t i = g_page * kRows; i < list.size() && i < (g_page + 1) * kRows; ++i, y += kRow) {
            const Mod &mod = list[i];
            const bool off = mod.state == DISABLED;
            const dk2::FontObj &font = dk2::g_FontObj2_instance;
            draw(GameText(shortened(mod.name, kLongestName)), onScreen(front, kLeft, y, 860, kRow), font, off ? kGrey : kBright, LEFT);
            draw(GameText(shortened(mod.version, kLongestVersion)), onScreen(front, kLeft + 880, y, 260, kRow), font, off ? kGrey : kPlain, LEFT);
            draw(GameText(key(mod.kind)), onScreen(front, kLeft + 1160, y, 460, kRow), font, off ? kGrey : kPlain, LEFT);
            draw(GameText(key(mod.state)), onScreen(front, kLeft + 1640, y, 520, kRow), font,
                 off ? kGrey : failed(mod.state) ? kRed : kGreen, LEFT);
        }
    }

    void renderTextButton(dk2::CButton *btn, dk2::CFrontEndComponent *front, const GameText &text, Align align) {
        dk2::AABB scaled, screen = *btn->getScreenAABB(&scaled);
        dk2::AABB area = *front->cgui_manager.scaleAabb_2560_1920(&scaled, &screen);
        draw(text, area, dk2::g_FontObj2_instance, btn->f45_containsCursor ? kGold : kBright, align);
    }

    void __cdecl renderOpen(dk2::CButton *btn, dk2::CFrontEndComponent *front) {
        if(btn->f5D_isVisible != 1) return;
        mods();
        renderTextButton(btn, front, GameText("mods.button", {{"count", text::number(g_running)}}), RIGHT);
    }

    void __cdecl renderNext(dk2::CButton *btn, dk2::CFrontEndComponent *front) {
        if(pages() < 2) return;
        renderTextButton(btn, front, GameText("mods.next_page", {{"page", text::number(g_page + 1)}, {"pages", text::number(pages())}}), CENTRE);
    }

    void change(int from, int to, dk2::CFrontEndComponent *front) {
        dk2::changeGui(0, from, front);
        dk2::changeGui(1, to, front);
        memset(front->arr_x16x30_hovered, 0, sizeof(front->arr_x16x30_hovered));
    }
    void __cdecl open(uint32_t, int, dk2::CFrontEndComponent *front) {
        g_page = 0;
        change(MWID_Main, MWID_LoadedMods, front);
    }
    void __cdecl close(uint32_t, int, dk2::CFrontEndComponent *front) { change(MWID_LoadedMods, MWID_Main, front); }
    void __cdecl nextPage(uint32_t, int, dk2::CFrontEndComponent *) { g_page = (g_page + 1) % pages(); }

    std::vector<dk2::ButtonCfg> g_buttons;
    std::unique_ptr<dk2::WindowCfg> g_window;

}

void patch::loaded_mods::init() {
    for(const Mod &mod : mods()) {
        printf("[mods] %s \"%s\"%s%s: %s, %s\n", mod.id.c_str(), mod.name.c_str(), mod.version.empty() ? "" : " ", mod.version.c_str(),
               text::line(key(mod.kind)).english.c_str(), text::line(key(mod.state)).english.c_str());
    }
    fflush(stdout);
}

dk2::ButtonCfg patch::loaded_mods::Main_btn() {
    return {
        BT_CClickButton, dk2::BID_Main_LoadedMods, 0, open, NULL, 0, 0, 0, 0, 0,
        1760, 1770, 740, 90, 0, 0, 740, 90, 0, NULL, renderOpen, 0, 0, 0, 0, 0
    };
}

dk2::WindowCfg *patch::loaded_mods::Main_LoadedMods_layout() {
    if(g_window) return g_window.get();
    g_buttons.push_back({
        BT_CTextBox, dk2::BID_LoadedMods_List, 0, NULL, NULL, 0, 0, 0, 0, 0,
        0, 0, 2560, 1600, 0, 0, 0, 0, 0, NULL, renderWindow, 0, 0, 0, 0, 0
    });
    g_buttons.push_back({
        BT_CClickButton, dk2::BID_LoadedMods_Next, 0, nextPage, NULL, 0, 0, 0, 0, 0,
        880, 1600, 800, 90, 0, 0, 800, 90, 0, NULL, renderNext, 0, 0, 0, 0, 0
    });
    g_buttons.push_back({  // the tick of the game's other windows
        BT_CClickButton, dk2::BID_LoadedMods_Back, 0, close, NULL, 0, 1, 0, 0, 0,
        2336, 1688, 192, 192, 0, 0, 192, 192, 0, NULL, dk2::CClickButton_renderApplyBtn, 0, 0, 0, 0, 35
    });
    g_buttons.push_back(EngOfButtonList);
    g_window = std::make_unique<dk2::WindowCfg>();
    *g_window = {
        MWID_LoadedMods, 0, 0, 0, 0, 2560, 1920, 0, 0, 2560, 1920, 0, NULL, NULL, 0,
        0, 0, 0, 0, 0, g_buttons.data(), 1
    };
    return g_window.get();
}
