//
// The Game Speed of the Skirmish lobby is kept, as the game keeps the speed of its in-game options.
//
// The original stores the speed when the player changes it in the game's options (0042AECD), in the front end's
// options (0054BB60) and for the other kinds of match (00549FF2). For a Skirmish it only sets it for the running
// match (0054A0C4). So the lobby shows 100% again after a match, and a game loaded after a new start of the
// program runs at the stored speed, not at the one it was played with.
//

#ifndef FLAME_PATCH_KEEP_SKIRMISH_SPEED_H
#define FLAME_PATCH_KEEP_SKIRMISH_SPEED_H

namespace patch::keep_skirmish_speed {

    // The option flame:keep-skirmish-speed.
    bool isEnabled();

    // A Skirmish starts and its settings are applied: stores its speed with the game's own function.
    void matchStarts();

}

#endif  // FLAME_PATCH_KEEP_SKIRMISH_SPEED_H
