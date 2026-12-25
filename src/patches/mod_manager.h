//
// The Flame Mod Manager at the start of the game. A plain start of DKII-DX.exe - a double click, a shortcut, Steam, GOG -
// opens the manager with this game chosen, in place of Flame's launcher. "Start Game" there starts the game with -skip-launcher
// and "Configure Flame" with -settings: neither comes here, so the two programs cannot start each other in a circle.
//
// The manager writes where it is into <game>\flame\manager\program.txt, whenever it opens a game that has the loader. Without that
// file - a loader installed by hand - and without the program it names, Flame's launcher opens as it always did.
//

#ifndef FLAME_MOD_MANAGER_H
#define FLAME_MOD_MANAGER_H

#include <string>

namespace patch::mod_manager {

    // True: the manager has been started, and this process should end. Otherwise "notice" is what the launcher tells the player, or empty.
    bool open(std::string &notice);

}

#endif  // FLAME_MOD_MANAGER_H
