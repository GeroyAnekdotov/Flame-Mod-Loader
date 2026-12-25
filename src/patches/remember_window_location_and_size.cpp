//
// Created by DiaLight on 10/5/2025.
//

#include "remember_window_location_and_size.h"
#include "tools/flame_config.h"
#include "window_size.h"


flame_config::define_flame_option<bool> o_no_initial_size(
    "flame:no-initial-size", flame_config::OG_Config,
    "Disable autoresize window\n"
    "Used only in windowed mode\n",
    false
);

// The size of the window; the rules are in window_size.h.
flame_config::define_flame_option<std::string> o_window_size(
    "flame:window-size", flame_config::OG_Config,
    "Size of the game window, used only in windowed mode:\n"
    "original, 50, 75 (percent of the usable desktop area), fit, last\n"
    "Empty: no-initial-size decides\n",
    ""
);
flame_config::define_flame_option<std::string> o_window_last(
    "flame:window-last", flame_config::OG_HiddenState,
    "Last size and position of the game window: left,top,width,height\n",
    ""
);

namespace {
    POINT window_pos = {50, 50};
    POINT window_size = {0, 0};
    bool ignore_size = true;

    // The player moved (moved_by_hand) or resized (sized_by_hand) the window in this session; from then the
    // player's placement is kept. last_applied: flame:window-last was used once at the first window of the session.
    bool moved_by_hand = false;
    bool sized_by_hand = false;
    bool last_applied = false;
    RECT size_move_start {};

    patch::window_placement::Choice windowChoice() { return patch::window_placement::parse(o_window_size.get()); }

    // Records the window's outer rectangle as flame:window-last; Flame saves its configuration when it changes.
    void rememberLast(HWND hWnd) {
        if (windowChoice() == patch::window_placement::Choice::Flame) return;
        if (IsIconic(hWnd) || IsZoomed(hWnd)) return;
        RECT r;
        if (!GetWindowRect(hWnd, &r)) return;
        std::string text = patch::window_placement::format({r.left, r.top, r.right, r.bottom});
        if (o_window_last.get() != text) o_window_last.set(text);
    }

    void initWindowSize(uint32_t w, uint32_t h) {
        if(window_size.x != 0 || window_size.y != 0) return;
        if(o_no_initial_size.get()) return;
        int screenWidth = GetSystemMetrics(SM_CXSCREEN);
        int screenHeight = GetSystemMetrics(SM_CYSCREEN);

        int height;
        int width;
        if(screenHeight < screenWidth) {
            height = screenHeight * 5 / 6;
            width = height * 12 / 9;
        } else {
            width = screenWidth * 5 / 6;
            height = width * 9 / 12;
        }
        window_size = {width, height};
    }
}

bool patch::remember_window_location_and_size::window_proc(HWND hWnd, UINT Msg, WPARAM wParam, LPARAM lParam) {
    switch(Msg) {
    case WM_DESTROY: {
        rememberLast(hWnd);
        ignore_size = true;
        break;
    }
    case WM_ENTERSIZEMOVE: {  // The player starts to drag or resize the window
        GetWindowRect(hWnd, &size_move_start);
        break;
    }
    case WM_EXITSIZEMOVE: {
        RECT r;
        GetWindowRect(hWnd, &r);
        if (r.left != size_move_start.left || r.top != size_move_start.top) moved_by_hand = true;
        if (r.right - r.left != size_move_start.right - size_move_start.left ||
            r.bottom - r.top != size_move_start.bottom - size_move_start.top) {
            sized_by_hand = true;
            moved_by_hand = true;
        }
        rememberLast(hWnd);
        break;
    }
    case WM_MOVE: {
        // A minimized window stands at (-32000, -32000); a window recreated with that stored
        // position would open off the screen and could not be restored.
        if (IsIconic(hWnd)) break;
        RECT winRect;
        GetWindowRect(hWnd, &winRect);
        window_pos = {winRect.left, winRect.top};

        break;
    }
    case WM_SIZE: {
        if(!ignore_size && wParam != SIZE_MINIMIZED && !IsIconic(hWnd)) {  // as WM_MOVE
            RECT winRect;
            GetWindowRect(hWnd, &winRect);
            window_size = {winRect.right - winRect.left, winRect.bottom - winRect.top};
        }
        break;
    }
    }
    return false;
}
void patch::remember_window_location_and_size::patchWinLoc(int &xPos, int &yPos) {
    // A position on no monitor (one that was switched off) falls back to Flame's default.
    const RECT corner {window_pos.x, window_pos.y, window_pos.x + 200, window_pos.y + 100};
    if (!MonitorFromRect(&corner, MONITOR_DEFAULTTONULL)) window_pos = {50, 50};
    xPos = window_pos.x;
    yPos = window_pos.y;
}
void patch::remember_window_location_and_size::resizeWindow(HWND hWnd, uint32_t w, uint32_t h) {
    // The chosen size (flame:window-size); without one, Flame's own code below.
    using namespace patch::window_placement;
    const Choice choice = windowChoice();
    if (choice != Choice::Flame) {
        Rect last;
        if (choice == Choice::Last && !last_applied && parseLast(o_window_last.get(), last)) {
            const RECT r {last.left, last.top, last.right, last.bottom};
            if (MonitorFromRect(&r, MONITOR_DEFAULTTONULL)) {
                // The player's last placement, kept like a placement by hand for the rest of the session.
                window_pos = {last.left, last.top};
                window_size = {last.width(), last.height()};
                moved_by_hand = sized_by_hand = true;
            }
        }
        last_applied = true;
        if (sized_by_hand && window_size.x != 0 && window_size.y != 0) {
            SetWindowPos(hWnd, NULL, window_pos.x, window_pos.y, window_size.x, window_size.y, SWP_NOZORDER);
        } else {
            MONITORINFO monitor {sizeof(MONITORINFO)};
            GetMonitorInfoW(MonitorFromWindow(hWnd, MONITOR_DEFAULTTOPRIMARY), &monitor);
            RECT frame {0, 0, 0, 0};
            AdjustWindowRectEx(&frame, DWORD(GetWindowLongW(hWnd, GWL_STYLE)), FALSE,
                               DWORD(GetWindowLongW(hWnd, GWL_EXSTYLE)));
            const Rect work {monitor.rcWork.left, monitor.rcWork.top, monitor.rcWork.right, monitor.rcWork.bottom};
            Rect r = place(choice, int(w), int(h), work, frame.right - frame.left, frame.bottom - frame.top);
            if (moved_by_hand) r = {window_pos.x, window_pos.y, window_pos.x + r.width(), window_pos.y + r.height()};
            SetWindowPos(hWnd, NULL, r.left, r.top, r.width(), r.height(), SWP_NOZORDER);
        }
        ignore_size = false;
        return;
    }
    initWindowSize(w, h);
    if(window_size.x != 0 && window_size.y != 0) {
        SetWindowPos(hWnd, NULL, 0, 0, window_size.x, window_size.y, SWP_NOMOVE | SWP_NOZORDER);
    }
    ignore_size = false;
}

