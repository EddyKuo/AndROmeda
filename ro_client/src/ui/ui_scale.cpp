#include "ui/ui_scale.hpp"

#include <SDL3/SDL.h>

#include <algorithm>
#include <charconv>
#include <cmath>

namespace ui_scale {

namespace {
float current_scale = 1;
int current_setting = automatic;
} // namespace

std::optional<int> parse(std::string_view text) {
    if (text == "auto" || text == "0") return automatic;
    if (text.empty()) return std::nullopt;
    double value = 0;
    const auto* end = text.data() + text.size();
    const auto [ptr, error] = std::from_chars(text.data(), end, value);
    if (error != std::errc{}) return std::nullopt;
    if (ptr != end && !(ptr + 1 == end && *ptr == '%')) return std::nullopt;
    // "1.5" is a factor, "150" or "150%" a percentage.
    const int percent = int(std::lround(value <= 4.0 && *(end - 1) != '%' ? value * 100 : value));
    if (percent < 50 || percent > 400) return std::nullopt;
    return percent;
}

int next(int percent) {
    const auto* at = std::find(std::begin(choices), std::end(choices), percent);
    if (at == std::end(choices) || ++at == std::end(choices)) return choices[0];
    return *at;
}

std::string label(int percent, float scale) {
    const auto shown = std::to_string(int(std::lround(scale * 100))) + "%";
    return percent == automatic ? "自動（" + shown + "）" : std::to_string(percent) + "%";
}

float effective(int percent, float display_scale) {
    if (percent != automatic) return float(percent) / 100.f;
    if (!std::isfinite(display_scale) || display_scale <= 0) return 1;
    return std::clamp(std::round(display_scale * 20.f) / 20.f, 1.f, 4.f);
}

Size window_size(Size logical, float scale, Size usable) {
    Size result{int(std::lround(float(logical.w) * scale)), int(std::lround(float(logical.h) * scale))};
    // Room for the title bar and the frame (推論: about 40 logical pixels at
    // this scale; SDL_GetDisplayUsableBounds excludes only the task bar).
    if (usable.w > 0 && usable.h > 0) {
        const int margin = int(std::lround(40 * scale));
        const int max_w = std::max(320, usable.w - margin), max_h = std::max(240, usable.h - margin);
        if (result.w > max_w || result.h > max_h) {
            // Shrink keeping the aspect ratio.
            const double fit = std::min(double(max_w) / result.w, double(max_h) / result.h);
            result.w = int(result.w * fit);
            result.h = int(result.h * fit);
        }
    }
    return result;
}

Size usable_in_pixels(Size usable, float pixel_density) {
    if (!std::isfinite(pixel_density) || pixel_density <= 0) pixel_density = 1;
    return {int(std::lround(float(usable.w) * pixel_density)), int(std::lround(float(usable.h) * pixel_density))};
}

int logical(int pixels, float scale) {
    if (scale <= 0) return pixels;
    return std::max(1, int(std::lround(float(pixels) / scale)));
}

float current() { return current_scale; }
void set_current(float scale) { current_scale = scale > 0 ? scale : 1; }
int setting() { return current_setting; }
void set_setting(int percent) { current_setting = percent; }

bool update(SDL_Window* window) {
    if (!window) return false;
    // SDL_GetWindowDisplayScale: pixel density times the display's content
    // scale (README-highdpi.md); 0 on failure.
    const float scale = effective(current_setting, SDL_GetWindowDisplayScale(window));
    if (std::abs(scale - current_scale) < 0.001f) return false;
    current_scale = scale;
    return true;
}

namespace {

Size usable_size(SDL_DisplayID display) {
    SDL_Rect r{};
    if (!display || !SDL_GetDisplayUsableBounds(display, &r)) return {};
    return {r.w, r.h};
}

// review full A7: the usable area in the window's real pixels, as
// window_size() compares it with a size in real pixels.
// SDL_GetDisplayUsableBounds gives window coordinates (pixels divided by the
// pixel density: 1 on Windows, 2 on a Retina / Wayland 2x screen).
Size usable_pixels(SDL_Window* window) {
    return usable_in_pixels(usable_size(SDL_GetDisplayForWindow(window)), SDL_GetWindowPixelDensity(window));
}

// Sets the window's size in real pixels (window coordinates are pixels
// divided by the pixel density: 1 on Windows, README-highdpi.md).
void set_pixel_size(SDL_Window* window, Size pixels) {
    float density = SDL_GetWindowPixelDensity(window);
    if (density <= 0) density = 1;
    SDL_SetWindowSize(window, int(std::lround(float(pixels.w) / density)), int(std::lround(float(pixels.h) / density)));
}

} // namespace

SDL_Window* create_window(const char* title, int logical_w, int logical_h, unsigned long long flags) {
    // The game cursor (a colour cursor, main.cpp) follows the display scale
    // too (SDL_hints.h SDL_HINT_MOUSE_DPI_SCALE_CURSORS, SDL 3.4; Windows).
    SDL_SetHint(SDL_HINT_MOUSE_DPI_SCALE_CURSORS, "1");
    const SDL_DisplayID primary = SDL_GetPrimaryDisplay();
    const float display_scale = primary ? SDL_GetDisplayContentScale(primary) : 1.f;
    float scale = effective(current_setting, display_scale);
    Size size = window_size({logical_w, logical_h}, scale, usable_size(primary));
    auto* window = SDL_CreateWindow(title, size.w, size.h, SDL_WindowFlags(flags) | SDL_WINDOW_HIGH_PIXEL_DENSITY);
    if (!window) return nullptr;
    // The window's own display scale (another display, or a pixel density
    // above 1 on macOS / Wayland).
    current_scale = scale;
    if (update(window)) {
        size = window_size({logical_w, logical_h}, current_scale, usable_pixels(window));
        set_pixel_size(window, size);
        SDL_SetWindowPosition(window, SDL_WINDOWPOS_CENTERED, SDL_WINDOWPOS_CENTERED);
    } else if (std::abs(SDL_GetWindowPixelDensity(window) - 1) > 0.001f) {
        // review full A7: kept inside the usable area in real pixels too.
        set_pixel_size(window, window_size({logical_w, logical_h}, current_scale, usable_pixels(window)));
    }
    return window;
}

void apply_setting(SDL_Window* window, int percent) {
    if (percent == current_setting && window) return;
    const float before = current_scale;
    current_setting = percent;
    if (!window || !update(window)) return;
    if (SDL_GetWindowFlags(window) & (SDL_WINDOW_MAXIMIZED | SDL_WINDOW_FULLSCREEN)) return;
    int w = 0, h = 0;
    if (!SDL_GetWindowSizeInPixels(window, &w, &h)) return;
    const Size logical_size{logical(w, before), logical(h, before)};
    set_pixel_size(window, window_size(logical_size, current_scale, usable_pixels(window)));
}

void to_logical(SDL_Event& event, float density) {
    const float k = (density > 0 ? density : 1) / current_scale;
    if (std::abs(k - 1) < 1e-6f) return;
    switch (event.type) {
    case SDL_EVENT_MOUSE_MOTION:
        if (!event.motion.windowID) return;
        event.motion.x *= k;
        event.motion.y *= k;
        event.motion.xrel *= k;
        event.motion.yrel *= k;
        break;
    case SDL_EVENT_MOUSE_BUTTON_DOWN:
    case SDL_EVENT_MOUSE_BUTTON_UP:
        if (!event.button.windowID) return;
        event.button.x *= k;
        event.button.y *= k;
        break;
    case SDL_EVENT_MOUSE_WHEEL:
        if (!event.wheel.windowID) return;
        event.wheel.mouse_x *= k;
        event.wheel.mouse_y *= k;
        break;
    default: break;
    }
}

void to_logical(SDL_Event& event, SDL_Window* window) {
    to_logical(event, window ? SDL_GetWindowPixelDensity(window) : 1.f);
}

} // namespace ui_scale
