//
// The correction for loaded games: a saved Skirmish game keeps its computer keepers.
//
// The game's loader of saved games (CWorld::_loadSaveFile, 0050E920) reads every keeper back from
// the file and then runs the level's set-up, which starts each computer keeper anew from the rows
// the lobby left in memory (gameCfg.aiType, read at 0050CBA4 in CWorld::sub_50C800): its plans and
// its personality are replaced, its mana is lost, and a keeper whose row the lobby holds empty is
// destroyed. A saved game holds no rows of its own.
//
// The set-up leaves a keeper alone whose row holds 0xFF (0050CBB0). So for the time of the loader's
// call Flame holds all seven rows at 0xFF and puts the lobby's values back when the call returns,
// whether it loaded or failed. No code of the game is replaced, and a new game never comes here.
//
// Not in network play: there every computer must do the same, also one without this correction.
//

#ifndef FLAME_PATCH_KEEP_SAVED_KEEPERS_H
#define FLAME_PATCH_KEEP_SAVED_KEEPERS_H

namespace patch::keep_saved_keepers {

    // The option flame:keep-saved-keepers.
    bool isEnabled();

    // Lives around one call of the game's loader of saved games, and around nothing else:
    //     { patch::keep_saved_keepers::Hold hold; result = world._loadSaveFile(path); }
    // The lobby's rows are back when the block ends, before anybody hears of the load (LOAD_RESULT).
    class Hold {
    public:
        Hold();
        ~Hold();
        Hold(const Hold &) = delete;
        Hold &operator=(const Hold &) = delete;

    private:
        static constexpr int rows = 7;  // gameCfg.aiType
        bool held = false;
        int lobby[rows];
    };

}

#endif  // FLAME_PATCH_KEEP_SAVED_KEEPERS_H
