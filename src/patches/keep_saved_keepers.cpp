//
// The correction for loaded games: see keep_saved_keepers.h.
//

#include "keep_saved_keepers.h"

#include <dk2/resources/MyResources.h>
#include <dk2_globals.h>
#include <patches/logging.h>
#include <tools/flame_config.h>

namespace {

    // On since the correction was seen working in the game (2026-12-24).
    flame_config::define_flame_option<bool> o_keepSavedKeepers(
        "flame:keep-saved-keepers", flame_config::OG_Config,
        "A loaded Skirmish game keeps its computer keepers as they were saved: plans, personality, mana\n"
        "false - the original game: every load starts them anew from the settings of the last lobby\n"
        "Never applied in network play",
        true
    );

    constexpr int savedKeeper = 0xFF;  // the game's own value for a row its set-up must leave alone
    constexpr int networkPlay = 3;     // gameCfg.useFe_playMode

}

bool patch::keep_saved_keepers::isEnabled() { return *o_keepSavedKeepers; }

patch::keep_saved_keepers::Hold::Hold() {
    dk2::GameCfg &cfg = dk2::MyResources_instance.gameCfg;
    static_assert(sizeof(cfg.aiType) == sizeof(lobby));
    if(!*o_keepSavedKeepers || cfg.useFe_playMode == networkPlay) return;
    for(int i = 0; i < rows; ++i) {
        lobby[i] = cfg.aiType[i];
        cfg.aiType[i] = savedKeeper;
    }
    held = true;
}

patch::keep_saved_keepers::Hold::~Hold() {
    if(!held) return;
    dk2::GameCfg &cfg = dk2::MyResources_instance.gameCfg;
    for(int i = 0; i < rows; ++i) cfg.aiType[i] = lobby[i];
    patch::log::dbg("[keep-saved-keepers] the lobby's rows %d %d %d %d %d %d %d were kept away from the load",
                    lobby[0], lobby[1], lobby[2], lobby[3], lobby[4], lobby[5], lobby[6]);
}
