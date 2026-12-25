//
// The list "Loaded mods" of the Flame Mod Loader. A button of the main menu opens it, and nothing else does: a running
// game shows nothing about mods (the owner's decision, 2026-12-24).
//
// It shows what is in the game now, taken from what the running game itself holds: the modules the loader started and
// the resource packs Flame looks files up in. The list of the Flame Mod Manager (flame\manager\installed.toml) only
// gives names and versions, and the mods that are not active. It works without that file, and without any mod.
//

#ifndef FLAME_LOADED_MODS_H
#define FLAME_LOADED_MODS_H

#include <dk2/gui/ButtonCfg.h>
#include <dk2/gui/WindowCfg.h>

namespace patch::loaded_mods {

    // Writes the list to the log. After the resource packs and the modules have started.
    void init();

    dk2::ButtonCfg Main_btn();             // the button of the main menu
    dk2::WindowCfg *Main_LoadedMods_layout();  // the front-end window with the list

}

#endif  // FLAME_LOADED_MODS_H
