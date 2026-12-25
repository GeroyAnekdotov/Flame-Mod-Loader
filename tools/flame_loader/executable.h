//
// Which game executable is this? Flame rewrites the game by addresses from a map made for one
// executable, so the loader looks before it writes.
//
// Two tests with two jobs:
//   - the reference map against the loaded image decides whether Flame may patch at all: every
//     place the map names must hold what the map says;
//   - the SHA-256 of the file names it: a file of the list below was tested, any other file that
//     passes the first test is accepted and reported as untested.
//

#ifndef FLAME_LOADER_EXECUTABLE_H
#define FLAME_LOADER_EXECUTABLE_H

#include <Windows.h>
#include <cstdint>
#include <string>
#include <vector>

#include "VaReloc.h"
#include "text.h"

namespace executable {

    struct Identity {
        std::string path;             // the file of the process, UTF-8
        std::string sha256;           // of that file, lower-case hex; empty if it could not be read
        const char *known = nullptr;  // the tested executable this hash belongs to, or null
        size_t references = 0;        // references of the map that were compared
        size_t different = 0;         // of them: not holding what the map says
        uint32_t firstDifferent = 0;  // address of the first of those
        const char *layout = nullptr; // a difference of the image as a whole, found before any reference: the key of its text
    };

    // Reads only. True: the image has the layout the map was made for and every reference holds
    // what the map says, so the addresses of the map are valid in this process.
    bool verify(HMODULE game, const std::vector<VaReloc> &relocs, Identity &identity);

    // What the player is told when verify() is false.
    text::Line refusal(const Identity &identity);

    std::string sha256(const uint8_t *data, size_t size);

}

#endif  // FLAME_LOADER_EXECUTABLE_H
