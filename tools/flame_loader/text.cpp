//
// The texts the loader shows to the player. See text.h.
//

#include "text.h"

#include <Windows.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <map>

#include "logging.h"

namespace {

    // text\en.toml as it was when PATCH.dll was built
    const unsigned char kBuiltIn[] = {
#include "text_en.inc"
    };

    const char kDir[] = "flame\\text\\";
    const char kConfig[] = "flame\\config.toml";
    const char kEnglish[] = "en";
    const LONGLONG kLargestFile = 1 << 20;

    typedef std::map<std::string, std::string> Catalog;

    struct Translation {
        std::string language;
        Catalog texts;
    };

    bool g_ready = false;
    Catalog g_builtIn;
    std::vector<Translation> g_translations;  // the player's language first, then the English file

    void trim(std::string &s) {
        size_t begin = s.find_first_not_of(" \t\r"), end = s.find_last_not_of(" \t\r");
        s = begin == std::string::npos ? std::string() : s.substr(begin, end - begin + 1);
    }

    // a-z A-Z 0-9 _ - and dots between the parts
    bool plainName(const std::string &name) {
        if(name.empty() || name.front() == '.' || name.back() == '.' || name.find("..") != std::string::npos) return false;
        for(char c : name) {
            if(!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.')) return false;
        }
        return true;
    }

    void appendUtf8(std::string &out, uint32_t c) {
        if(c < 0x80) {
            out += (char) c;
        } else if(c < 0x800) {
            out += (char) (0xC0 | (c >> 6));
            out += (char) (0x80 | (c & 0x3F));
        } else if(c < 0x10000) {
            out += (char) (0xE0 | (c >> 12));
            out += (char) (0x80 | ((c >> 6) & 0x3F));
            out += (char) (0x80 | (c & 0x3F));
        } else {
            out += (char) (0xF0 | (c >> 18));
            out += (char) (0x80 | ((c >> 12) & 0x3F));
            out += (char) (0x80 | ((c >> 6) & 0x3F));
            out += (char) (0x80 | (c & 0x3F));
        }
    }

    // A text in quotation marks that begins at value[0], and nothing but a note behind it.
    bool quotedText(const std::string &value, std::string &out) {
        const char quote = value[0];
        out.clear();
        for(size_t at = 1; at < value.size(); ++at) {
            char c = value[at];
            if(c == quote) {
                std::string rest = value.substr(at + 1);
                trim(rest);
                return rest.empty() || rest[0] == '#';
            }
            if(quote == '\'' || c != '\\') {
                out += c;
                continue;
            }
            if(++at == value.size()) return false;
            switch(value[at]) {
            case 'n': out += '\n'; break;
            case 't': out += '\t'; break;
            case 'r': break;
            case '"': out += '"'; break;
            case '\\': out += '\\'; break;
            case 'u':
            case 'U': {
                size_t digits = value[at] == 'u' ? 4 : 8;
                if(at + digits >= value.size()) return false;
                uint32_t code = 0;
                for(size_t i = 1; i <= digits; ++i) {
                    char h = value[at + i];
                    uint32_t d = h >= '0' && h <= '9' ? h - '0' : h >= 'a' && h <= 'f' ? h - 'a' + 10 : h >= 'A' && h <= 'F' ? h - 'A' + 10 : 16;
                    if(d == 16) return false;
                    code = code * 16 + d;
                }
                if(code == 0 || code > 0x10FFFF || (code >= 0xD800 && code < 0xE000)) return false;
                appendUtf8(out, code);
                at += digits;
                break;
            }
            default: return false;
            }
        }
        return false;
    }

    // Reads the lines  name = "text"  of a file in the TOML format, with the tables they stand in:
    // [a] and b = "..." give "a.b". A whole number is taken as its digits. Everything else of the
    // format is passed over; `unread` counts those lines, `firstUnread` is the first of them.
    void parse(const char *data, size_t size, Catalog &out, unsigned &unread, unsigned &firstUnread) {
        unread = firstUnread = 0;
        if(size >= 3 && memcmp(data, "\xEF\xBB\xBF", 3) == 0) {  // the mark some editors put first
            data += 3;
            size -= 3;
        }
        std::string prefix, until;  // until: the end of a text of several lines, which is passed over
        bool table = true;          // false inside a table this reader does not take
        unsigned number = 0;
        for(size_t begin = 0; begin < size;) {
            size_t end = begin;
            while(end < size && data[end] != '\n') ++end;
            std::string line(data + begin, end - begin);
            begin = end + 1;
            ++number;
            auto pass = [&] {
                if(unread++ == 0) firstUnread = number;
            };
            if(!until.empty()) {
                if(line.find(until) != std::string::npos) until.clear();
                continue;
            }
            trim(line);
            if(line.empty() || line[0] == '#') continue;
            if(line[0] == '[') {
                size_t close = line.find(']');
                std::string name = close == std::string::npos ? std::string() : line.substr(1, close - 1);
                trim(name);
                table = plainName(name);
                prefix = table ? name + "." : std::string();
                if(!table) pass();
                continue;
            }
            size_t equals = line.find('=');
            std::string name = equals == std::string::npos ? std::string() : line.substr(0, equals);
            std::string value = equals == std::string::npos ? std::string() : line.substr(equals + 1);
            trim(name);
            trim(value);
            if(value.compare(0, 3, "\"\"\"") == 0 || value.compare(0, 3, "'''") == 0) {
                if(value.find(value.substr(0, 3), 3) == std::string::npos) until = value.substr(0, 3);
                pass();
                continue;
            }
            std::string text;
            bool taken = false;
            if(table && plainName(name) && !value.empty()) {
                if(value[0] == '"' || value[0] == '\'') {
                    taken = quotedText(value, text);
                } else {
                    std::string digits = value.substr(0, value.find('#'));
                    trim(digits);
                    taken = !digits.empty() && digits.find_first_not_of("0123456789") == std::string::npos;
                    text = digits;
                }
            }
            if(!taken || !out.emplace(prefix + name, text).second) pass();
        }
    }

    enum Read { READ_OK, READ_NONE, READ_UNUSABLE };

    // The whole file, if it is one this reader can use. `why` says what is wrong with it.
    Read readFile(const std::string &path, std::vector<char> &data, const char *&why) {
        HANDLE file = CreateFileA(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
        if(file == INVALID_HANDLE_VALUE) {
            DWORD error = GetLastError();
            why = "it cannot be opened";
            return error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND ? READ_NONE : READ_UNUSABLE;
        }
        Read result = READ_UNUSABLE;
        LARGE_INTEGER size;
        DWORD got = 0;
        if(!GetFileSizeEx(file, &size)) {
            why = "it cannot be read";
        } else if(size.QuadPart > kLargestFile) {
            why = "it is larger than 1 MB";
        } else {
            data.resize((size_t) size.QuadPart);
            if(!data.empty() && (!ReadFile(file, data.data(), (DWORD) data.size(), &got, NULL) || got != data.size())) {
                why = "it cannot be read";
            } else if(!data.empty() && !MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, data.data(), (int) data.size(), NULL, 0)) {
                why = "it is not saved as UTF-8";
            } else {
                result = READ_OK;
            }
        }
        CloseHandle(file);
        return result;
    }

    // a name of a file of flame\text without .toml
    bool languageName(const std::string &name) {
        if(name.empty() || name.size() > 16) return false;
        for(char c : name) {
            if(!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return false;
        }
        return true;
    }

    std::string lower(std::string text) {
        for(char &c : text) {
            if(c >= 'A' && c <= 'Z') c = (char) (c - 'A' + 'a');
        }
        return text;
    }

    // The player's language. Flame.dll is not loaded yet, so the configuration file is read here.
    std::string chosenLanguage() {
        std::vector<char> data;
        const char *why = "";
        Catalog config;
        unsigned unread, first;
        if(readFile(kConfig, data, why) == READ_OK) parse(data.data(), data.size(), config, unread, first);
        std::string language = lower(config["flame.language"]);
        if(!language.empty() && !languageName(language)) {
            loader::log::warn("the option flame:language is not the name of a language (a-z 0-9 _ -, up to 16 characters): ignored");
            language.clear();
        }
        if(language.empty()) {
            // The game's own setting. Its value for English is 9, the number Windows gives that
            // language; other values are taken as numbers of Windows too.
            int id = atoi(config["registry.Language"].c_str());
            char iso[16] = "";
            if(id > 0 && id < 0x400
               && GetLocaleInfoA(MAKELCID(MAKELANGID(id, SUBLANG_DEFAULT), SORT_DEFAULT), LOCALE_SISO639LANGNAME, iso, sizeof(iso))) {
                language = lower(iso);
            }
            if(!languageName(language)) language.clear();
        }
        return language.empty() ? std::string(kEnglish) : language;
    }

    void load(const std::string &language) {
        std::string path = std::string(kDir) + language + ".toml";
        std::vector<char> data;
        const char *why = "";
        switch(readFile(path, data, why)) {
        case READ_NONE: return;
        case READ_UNUSABLE:
            loader::log::warn("%s is not used: %s", path.c_str(), why);
            return;
        case READ_OK: break;
        }
        Translation &t = g_translations.emplace_back();
        t.language = language;
        unsigned unread, first;
        parse(data.data(), data.size(), t.texts, unread, first);
        if(unread) loader::log::warn("%s: %u lines are not understood and not used, the first is line %u", path.c_str(), unread, first);
    }

    void ready() {
        if(g_ready) return;
        g_ready = true;
        unsigned unread, first;
        parse((const char *) kBuiltIn, sizeof(kBuiltIn), g_builtIn, unread, first);
        std::string language = chosenLanguage();
        if(language != kEnglish) load(language);
        load(kEnglish);
    }

    bool blank(const std::string &text) { return text.find_first_not_of(" \t\r\n") == std::string::npos; }

    // every {name} of the English text must be in a translation, or the player would lose what it stands for
    bool keepsNames(const std::string &translated, const std::string &english) {
        for(size_t open = english.find('{'); open != std::string::npos; open = english.find('{', open + 1)) {
            size_t close = english.find('}', open);
            if(close == std::string::npos) break;
            if(translated.find(english.substr(open, close - open + 1)) == std::string::npos) return false;
        }
        return true;
    }

    std::string fill(const std::string &pattern, const std::vector<text::Arg> &args) {
        std::string out;
        for(size_t at = 0; at < pattern.size();) {
            size_t close = pattern[at] == '{' ? pattern.find('}', at) : std::string::npos;
            const text::Arg *found = nullptr;
            if(close != std::string::npos) {
                for(const text::Arg &arg : args) {
                    if(pattern.compare(at + 1, close - at - 1, arg.name) == 0) found = &arg;
                }
            }
            if(found) {
                out += found->value;
                at = close + 1;
            } else {
                out += pattern[at++];
            }
        }
        return out;
    }

}

text::Line text::line(const char *key, const std::vector<Arg> &args) {
    ready();
    auto builtIn = g_builtIn.find(key);
    const std::string english = builtIn == g_builtIn.end() ? std::string(key) : builtIn->second;
    const std::string *shown = &english;
    for(const Translation &t : g_translations) {
        auto it = t.texts.find(key);
        if(it == t.texts.end() || blank(it->second)) continue;
        if(!keepsNames(it->second, english)) {
            loader::log::warn("%s%s.toml: the text \"%s\" leaves out a {name} of the English text and is not used",
                              kDir, t.language.c_str(), key);
            continue;
        }
        shown = &it->second;
        break;
    }
    return {fill(*shown, args), fill(english, args)};
}

std::string text::number(unsigned long long value) { return std::to_string(value); }

std::string text::hex8(uint32_t value) {
    char out[16];
    snprintf(out, sizeof(out), "%08X", (unsigned) value);
    return out;
}

std::wstring text::wide(const std::string &utf8) {
    std::wstring out(utf8.size() + 1, L'\0');
    int length = utf8.empty() ? 0 : MultiByteToWideChar(CP_UTF8, 0, utf8.data(), (int) utf8.size(), out.data(), (int) out.size());
    out.resize(length > 0 ? length : 0);
    return out;
}

std::string text::fromSystem(const char *text) {
    if(text == nullptr) return {};
    std::wstring w(strlen(text) + 1, L'\0');
    int length = MultiByteToWideChar(CP_ACP, 0, text, -1, w.data(), (int) w.size());
    std::string out(length > 0 ? (size_t) length * 3 + 1 : 1, '\0');
    int bytes = length > 0 ? WideCharToMultiByte(CP_UTF8, 0, w.data(), -1, out.data(), (int) out.size(), NULL, NULL) : 0;
    out.resize(bytes > 0 ? bytes - 1 : 0);
    return out;
}
