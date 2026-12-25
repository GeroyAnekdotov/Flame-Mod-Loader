//
// Starts the Flame Mod Manager. See mod_manager.h.
//

#include "mod_manager.h"

#include <Windows.h>
#include <patches/logging.h>

namespace {

    const wchar_t *kProgram = L"FlameModManager.exe";  // nothing else is started, whatever the file says

    std::wstring fileOf(HMODULE module) {
        std::wstring path(32768, L'\0');
        path.resize(GetModuleFileNameW(module, path.data(), (DWORD) path.size()));
        return path;
    }
    std::wstring folderOf(const std::wstring &path) { return path.substr(0, path.find_last_of(L'\\')); }

    bool isFile(const std::wstring &path) {
        DWORD attributes = GetFileAttributesW(path.c_str());
        return attributes != INVALID_FILE_ATTRIBUTES && !(attributes & FILE_ATTRIBUTE_DIRECTORY);
    }

    // one line, UTF-8: the full path of the manager
    std::wstring readPath(const std::wstring &file) {
        HANDLE handle = CreateFileW(file.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if(handle == INVALID_HANDLE_VALUE) return {};
        char text[4096];
        DWORD size = 0;
        if(!ReadFile(handle, text, sizeof(text), &size, nullptr)) size = 0;
        CloseHandle(handle);
        DWORD length = 0;
        while(length < size && (unsigned char) text[length] >= ' ') ++length;
        std::wstring path(length, L'\0');
        if(length) path.resize(MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text, (int) length, path.data(), (int) length));
        return path;
    }

    // What follows the name of the program on the command line, as it was typed: options of a shortcut or of a shop
    std::wstring ownArguments() {
        const wchar_t *at = GetCommandLineW();
        bool quoted = false;
        for(; *at && (quoted || (*at != L' ' && *at != L'\t')); ++at) if(*at == L'"') quoted = !quoted;
        while(*at == L' ' || *at == L'\t') ++at;
        return at;
    }

    std::string narrow(const std::wstring &text) {
        std::string out(text.size() * 3 + 1, '\0');
        out.resize(WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int) text.size(), out.data(), (int) out.size(), nullptr, nullptr));
        return out;
    }

}  // namespace

bool patch::mod_manager::open(std::string &notice) {
    const std::wstring game = folderOf(fileOf(nullptr));
    const std::wstring program = readPath(game + L"\\flame\\manager\\program.txt");
    if(program.empty()) return false;
    const size_t name = program.find_last_of(L'\\');
    if(name == std::wstring::npos || _wcsicmp(program.c_str() + name + 1, kProgram) != 0) return false;
    if(!isFile(program)) {
        patch::log::dbg("mod manager: not found: %s", narrow(program).c_str());
        notice = "The Mod Manager was not found. Has it been moved or deleted? Your mods stay active, and Play starts the game.\n\n"
                 "It opens here again after you have started FlameModManager.exe once from its new place.";
        return false;
    }

    // a folder that ends with a backslash, the root of a drive, would take the quotation mark behind it along
    const std::wstring folder = game.back() == L':' ? game + L"\\." : game;
    std::wstring command = L"\"" + program + L"\" -from-game " + std::to_wstring(GetCurrentProcessId()) + L" \"" + folder + L"\"";
    const std::wstring arguments = ownArguments();
    if(!arguments.empty()) command += L" " + arguments;

    // The shops have Windows run the game in a compatibility mode, which a started program would inherit
    SetEnvironmentVariableW(L"__COMPAT_LAYER", nullptr);
    STARTUPINFOW startup {};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process {};
    if(!CreateProcessW(program.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr, folderOf(program).c_str(), &startup, &process)) {
        patch::log::dbg("mod manager: error %u: %s", GetLastError(), narrow(program).c_str());
        notice = "The Mod Manager could not be started. Your mods stay active, and Play starts the game.";
        return false;
    }
    AllowSetForegroundWindow(process.dwProcessId);
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return true;
}
