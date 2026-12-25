// The configurator of the mod "Welcome": a window with two fields and a button.
//
// The Mod Manager starts it when the player clicks "Configure", and tells it in the environment where to work:
//
//   FLAME_MOD_SETTINGS   the player's settings of this mod, <game>\flame\settings\welcome. Write only there.
//
// There are also FLAME_MOD_ID, FLAME_MOD_VERSION, FLAME_MOD_FOLDER (the installed mod, to be read only) and
// FLAME_GAME_FOLDER. How it looks, what it checks and what kind of file it writes is the author's own affair.

#define WIN32_LEAN_AND_MEAN
#include <Windows.h>
#include <string>

#pragma comment(lib, "user32")
#pragma comment(lib, "gdi32")

namespace {

    std::wstring g_file;
    HWND g_text, g_seconds;

    HWND add(HWND window, const wchar_t *kind, const wchar_t *text, DWORD style, int x, int y, int width, int height, int id) {
        HWND control = CreateWindowExW(style & WS_TABSTOP && style & ES_AUTOHSCROLL ? WS_EX_CLIENTEDGE : 0, kind, text, WS_CHILD | WS_VISIBLE | style,
                                       x, y, width, height, window, (HMENU) (INT_PTR) id, nullptr, nullptr);
        SendMessageW(control, WM_SETFONT, (WPARAM) GetStockObject(DEFAULT_GUI_FONT), TRUE);
        return control;
    }

    void save(HWND window) {
        wchar_t text[100];
        GetWindowTextW(g_text, text, 100);
        BOOL number = FALSE;
        const UINT seconds = GetDlgItemInt(window, GetDlgCtrlID(g_seconds), &number, FALSE);
        if(!number || seconds < 1 || seconds > 60) {
            MessageBoxW(window, L"The time is a number from 1 to 60.", L"Welcome", MB_ICONWARNING);
            return;
        }
        if(WritePrivateProfileStringW(L"welcome", L"text", text, g_file.c_str())
           && WritePrivateProfileStringW(L"welcome", L"seconds", std::to_wstring(seconds).c_str(), g_file.c_str())) DestroyWindow(window);
        else MessageBoxW(window, (L"Windows did not let me write\n" + g_file).c_str(), L"Welcome", MB_ICONERROR);
    }

    LRESULT CALLBACK onMessage(HWND window, UINT message, WPARAM w, LPARAM l) {
        switch(message) {
        case WM_CREATE: {
            wchar_t text[100];
            GetPrivateProfileStringW(L"welcome", L"text", L"Welcome, Keeper!", text, 100, g_file.c_str());
            add(window, L"STATIC", L"Text at the beginning of a match:", 0, 16, 16, 360, 18, 0);
            g_text = add(window, L"EDIT", text, WS_TABSTOP | ES_AUTOHSCROLL, 16, 36, 360, 22, 10);
            add(window, L"STATIC", L"Seconds on the screen:", 0, 16, 74, 160, 18, 0);
            g_seconds = add(window, L"EDIT", std::to_wstring(GetPrivateProfileIntW(L"welcome", L"seconds", 10, g_file.c_str())).c_str(),
                            WS_TABSTOP | ES_AUTOHSCROLL | ES_NUMBER, 180, 70, 60, 22, 11);
            add(window, L"BUTTON", L"Save", WS_TABSTOP | BS_DEFPUSHBUTTON, 276, 108, 100, 28, IDOK);
            return 0;
        }
        case WM_COMMAND:
            if(LOWORD(w) == IDOK) save(window);
            if(LOWORD(w) == IDCANCEL) DestroyWindow(window);
            return 0;
        case WM_DESTROY:
            PostQuitMessage(0);
            return 0;
        }
        return DefWindowProcW(window, message, w, l);
    }

}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int) {
    wchar_t folder[MAX_PATH];
    const DWORD length = GetEnvironmentVariableW(L"FLAME_MOD_SETTINGS", folder, MAX_PATH);
    if(length == 0 || length >= MAX_PATH) {
        MessageBoxW(nullptr, L"Please open this program with \"Configure\" in the Flame Mod Manager.", L"Welcome", MB_ICONINFORMATION);
        return 1;
    }
    g_file = std::wstring(folder) + L"\\settings.ini";
    WNDCLASSW kind = {};
    kind.lpfnWndProc = onMessage;
    kind.hInstance = instance;
    kind.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    kind.hbrBackground = (HBRUSH) (COLOR_BTNFACE + 1);
    kind.lpszClassName = L"WelcomeSettings";
    RegisterClassW(&kind);
    RECT area = {0, 0, 392, 152};
    const DWORD style = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
    AdjustWindowRect(&area, style, FALSE);
    HWND window = CreateWindowW(kind.lpszClassName, L"Welcome - settings", style | WS_VISIBLE, CW_USEDEFAULT, CW_USEDEFAULT,
                                area.right - area.left, area.bottom - area.top, nullptr, nullptr, instance, nullptr);
    MSG message;
    while(GetMessageW(&message, nullptr, 0, 0) > 0) {
        if(IsDialogMessageW(window, &message)) continue;
        TranslateMessage(&message);
        DispatchMessageW(&message);
    }
    return 0;
}
