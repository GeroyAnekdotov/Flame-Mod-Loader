//
// The texts the loader shows to the player.
//
// They are not in the code. text\en.toml holds them in English; it is built into PATCH.dll and
// installed as flame\text\en.toml. A file flame\text\<language>.toml replaces any of them, text by
// text. Whatever is missing, damaged or unreadable there, the built-in English text is shown: the
// loader shows these texts when it refuses to start the game, and a refusal must always be readable.
//
// The language is the option flame:language of flame\config.toml, or else the language the game is
// set to, or else English. Nothing is read before the first text is asked for, so a start without
// a message does not touch these files.
//
// What goes to the log stays in English.
//

#ifndef FLAME_LOADER_TEXT_H
#define FLAME_LOADER_TEXT_H

#include <cstdint>
#include <string>
#include <vector>

namespace text {

    // What fills {name} in a text. Values are UTF-8.
    struct Arg {
        const char *name;
        std::string value;
        Arg(const char *name, const std::string &value) : name(name), value(value) {}
        Arg(const char *name, const char *value) : name(name), value(value ? value : "") {}
    };

    // One text twice: for the player, and in the built-in English for the log. UTF-8.
    struct Line {
        std::string shown;
        std::string english;
        bool empty() const { return shown.empty(); }
        Line &operator+=(const Line &other) {
            shown += other.shown;
            english += other.english;
            return *this;
        }
        Line &operator+=(const char *both) {
            shown += both;
            english += both;
            return *this;
        }
    };

    // The text of a key, for example "modules.same_id". Never fails: a key nobody knows gives the key.
    Line line(const char *key, const std::vector<Arg> &args = {});

    std::string number(unsigned long long value);
    std::string hex8(uint32_t value);              // 0040A000
    std::string fromSystem(const char *text);      // a file name as the system's "A" functions give it
    std::wstring wide(const std::string &utf8);

}

#endif  // FLAME_LOADER_TEXT_H
