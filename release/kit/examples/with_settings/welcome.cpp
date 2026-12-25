// Welcome: greets the player with a line of text at the beginning of every match.
//
// What it shows a module author: settings the player changes with a program of the mod ("Configure" in the Mod Manager).
// The two parts know only the file between them:
//
//   settings\settings.ini in the archive          the supplied settings
//   flame\settings\welcome\settings.ini           the player's own. The Mod Manager puts the supplied file there if there is
//                                                 none, and never touches it again: not at an update, not at a removal
//   configurator.cpp                              reads and writes that file
//   this module                                   reads it at the beginning of a match
//
// The mod works without the program, and even without the file. For a few plain values the options of a module are
// simpler (see match_log): they need neither a program nor a file.

#include <algorithm>
#include <cstdio>

#include <dk2/MyDdSurfaceEx.h>
#include <dk2/MyGameSession.h>
#include <dk2_globals.h>
#include <flame_module.h>

#define WIN32_LEAN_AND_MEAN
#include <Windows.h>

static void __cdecl init(const FlameHost *host);
FLAME_MODULE("welcome", "1.0", init);

static wchar_t g_text[100];
static int g_seconds;
static bool g_wanted = false;       // a match has begun and its text is not shown yet
static ULONGLONG g_until = 0;       // the text is on the screen until then

// Writes one line onto the finished picture, with the text functions of Windows: any language, no font of the game.
static void drawLine(const wchar_t *text) {
    if(dk2::MyWindow_instance.f48) return;                           // the game itself is drawing on the picture
    dk2::MyDdSurfaceEx *picture = dk2::MyWindow_instance.getCurOffScreenSurf();
    HDC dc;
    if(!picture || !picture->dd_surf.dd_surface || picture->dd_surf.dd_surface->GetDC(&dc) != DD_OK) return;
    RECT area;
    GetClipBox(dc, &area);                                           // the size of the picture, not of the monitor
    HFONT font = CreateFontW(-area.bottom / 28, 0, 0, 0, FW_BOLD, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, L"Georgia");
    HGDIOBJ before = SelectObject(dc, font);
    SetBkMode(dc, TRANSPARENT);
    area.top = area.bottom / 8;                                      // below the bar at the top
    for(int shadow = 1; shadow >= 0; --shadow) {                     // black first, the colour one step up and left of it
        RECT at = area;
        OffsetRect(&at, shadow * 2, shadow * 2);
        SetTextColor(dc, shadow ? RGB(0, 0, 0) : RGB(255, 208, 96));
        DrawTextW(dc, text, -1, &at, DT_CENTER | DT_TOP | DT_SINGLELINE | DT_NOPREFIX);
    }
    DeleteObject(SelectObject(dc, before));
    picture->dd_surf.dd_surface->ReleaseDC(dc);
}

static void __cdecl onLoopBegins(uint32_t, void *data, void *) {
    g_until = 0;
    g_wanted = ((const FlameLoopInfo *) data)->kind == FLAME_LOOP_LEVEL;  // the main menu runs in the same loop
    if(!g_wanted) return;
    wchar_t file[MAX_PATH];                                          // Windows wants the whole path; the current folder is the game's
    if(!GetFullPathNameW(L"flame\\settings\\welcome\\settings.ini", MAX_PATH, file, nullptr)) return;
    GetPrivateProfileStringW(L"welcome", L"text", L"Welcome, Keeper!", g_text, 100, file);
    g_seconds = std::clamp((int) GetPrivateProfileIntW(L"welcome", L"seconds", 10, file), 1, 60);  // never trust a file
    char line[200];
    snprintf(line, sizeof(line), "\"%ls\" for %d seconds", g_text, g_seconds);
    flame_host->log(&flame_module, line);
}

static void __cdecl onFrameDrawn(uint32_t, void *data, void *) {
    const auto *frame = (const FlameFrame *) data;
    const auto *session = (const dk2::MyGameSession *) frame->game_session;
    if(!session || !session->pPlayer) return;                        // no level is loaded
    if(g_wanted) {
        g_wanted = false;
        g_until = GetTickCount64() + g_seconds * 1000;
    }
    if(frame->will_present && !session->inMenu && GetTickCount64() < g_until) drawLine(g_text);
}

static void __cdecl init(const FlameHost *host) {
    host->on(&flame_module, FLAME_EVENT_BEFORE_GAME_LOOP, onLoopBegins, nullptr);
    host->on(&flame_module, FLAME_EVENT_FRAME_DRAWN, onFrameDrawn, nullptr);
    host->log(&flame_module, "ready");
}
