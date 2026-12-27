#include "app/window_view.hpp"

#include <SDL3/SDL_properties.h>
#include <SDL3/SDL_timer.h>
#include <SDL3/SDL_video.h>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <dwmapi.h>

namespace {

frame_pace::Rect rect_of(const RECT& r) { return {r.left, r.top, r.right, r.bottom}; }

// Without the shadow that GetWindowRect() counts in.
frame_pace::Rect frame_of(HWND window) {
    RECT r{};
    if (FAILED(DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof r))) GetWindowRect(window, &r);
    return rect_of(r);
}

// Hides what lies under it, as far as another program can tell. In doubt no:
// then the game is only drawn more often than it need be.
bool solid(HWND window) {
    if (!IsWindowVisible(window) || IsIconic(window)) return false;
    DWORD cloaked = 0; // on another virtual desktop, or an app that is only kept ready
    if (SUCCEEDED(DwmGetWindowAttribute(window, DWMWA_CLOAKED, &cloaked, sizeof cloaked)) && cloaked) return false;
    const auto style = GetWindowLongPtrW(window, GWL_EXSTYLE);
    if (style & WS_EX_TRANSPARENT) return false;
    // Overlays (frame counters, screen recorders) lie over everything and are see-through.
    if ((style & WS_EX_NOREDIRECTIONBITMAP) && (style & WS_EX_TOPMOST)) return false;
    if (style & WS_EX_LAYERED) {
        BYTE alpha = 0;
        DWORD flags = 0;
        COLORREF key = 0;
        if (!GetLayeredWindowAttributes(window, &key, &alpha, &flags)) return false;
        if ((flags & LWA_COLORKEY) || ((flags & LWA_ALPHA) && alpha < 255)) return false;
    }
    HRGN shape = CreateRectRgn(0, 0, 0, 0);
    const bool shaped = GetWindowRgn(window, shape) != ERROR;
    DeleteObject(shape);
    return !shaped;
}

struct Above {
    HWND own;
    std::vector<frame_pace::Rect> windows;
};

BOOL CALLBACK add_window(HWND window, LPARAM to) { // from the front to the back
    auto& above = *reinterpret_cast<Above*>(to);
    if (window == above.own) return FALSE;
    if (solid(window)) above.windows.push_back(frame_of(window));
    return TRUE;
}

BOOL CALLBACK add_screen(HMONITOR, HDC, LPRECT area, LPARAM to) {
    reinterpret_cast<std::vector<frame_pace::Rect>*>(to)->push_back(rect_of(*area));
    return TRUE;
}

// Locked, or Windows asks for a permission: the desktop with our window is not the one on the screen.
bool desktop_away() {
    const HDESK shown = OpenInputDesktop(0, FALSE, DESKTOP_READOBJECTS);
    if (!shown) return true;
    CloseDesktop(shown);
    return false;
}

bool out_of_sight(SDL_Window* window, bool focused) {
    if (desktop_away()) return true;
    if (focused) return false;
    const auto own = static_cast<HWND>(
        SDL_GetPointerProperty(SDL_GetWindowProperties(window), SDL_PROP_WINDOW_WIN32_HWND_POINTER, nullptr));
    if (!own) return false;
    Above above{own, {}};
    EnumWindows(add_window, reinterpret_cast<LPARAM>(&above));
    std::vector<frame_pace::Rect> screens;
    EnumDisplayMonitors(nullptr, nullptr, add_screen, reinterpret_cast<LPARAM>(&screens));
    return !screens.empty() && frame_pace::covered(frame_of(own), screens, above.windows);
}

} // namespace
#else
namespace {
bool out_of_sight(SDL_Window*, bool) { return false; } // SDL says so itself: SDL_WINDOW_OCCLUDED
} // namespace
#endif

frame_pace::View WindowView::look(SDL_Window* window) {
    const auto flags = SDL_GetWindowFlags(window);
    const bool focused = (flags & SDL_WINDOW_INPUT_FOCUS) != 0;
    if (const auto now = SDL_GetTicksNS(); !looked_ns_ || now - looked_ns_ >= 500'000'000ull) {
        looked_ns_ = now;
        hidden_ = out_of_sight(window, focused);
        const auto* mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(window));
        refresh_ = mode ? mode->refresh_rate : 0;
    }
    if (flags & (SDL_WINDOW_MINIMIZED | SDL_WINDOW_HIDDEN | SDL_WINDOW_OCCLUDED)) return frame_pace::View::hidden;
    if (hidden_) return frame_pace::View::hidden;
    return focused ? frame_pace::View::played : frame_pace::View::beside;
}
