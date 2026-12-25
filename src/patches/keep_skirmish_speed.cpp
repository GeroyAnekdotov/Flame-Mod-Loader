//
// The Game Speed of the Skirmish lobby: see keep_skirmish_speed.h.
//

#include "keep_skirmish_speed.h"

#include <dk2/resources/MyResources.h>
#include <dk2_globals.h>
#include <tools/flame_config.h>

namespace {

    flame_config::define_flame_option<bool> o_keepSkirmishSpeed(
        "flame:keep-skirmish-speed", flame_config::OG_Config,
        "The Game Speed chosen in the Skirmish lobby is remembered, as the speed of the in-game options is\n"
        "false - the original game: the lobby starts at the stored speed again after every match",
        true
    );

}

bool patch::keep_skirmish_speed::isEnabled() { return *o_keepSkirmishSpeed; }

void patch::keep_skirmish_speed::matchStarts() {
    if(!*o_keepSkirmishSpeed) return;
    dk2::GameCfg &cfg = dk2::MyResources_instance.gameCfg;
    cfg.saveGameSpeed(cfg.gameSpeed);
}
