// Interface scale (dpi-scale; docs/9-archive/94-client-features/dpi-scale.md): the
// setting, the window size, mouse coordinates and the sharper image copies,
// without a window.
#include "app/preferences.hpp"
#include "render/text.hpp"
#include "ui/ui.hpp"
#include "ui/ui_scale.hpp"

#include <SDL3/SDL.h>

#include <cmath>
#include <iostream>
#include <stdexcept>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

void test_setting() {
    require(ui_scale::parse("auto") == 0, "auto");
    require(ui_scale::parse("1.5") == 150, "a factor");
    require(ui_scale::parse("2") == 200, "a whole factor");
    require(ui_scale::parse("125") == 125, "a percentage");
    require(ui_scale::parse("175%") == 175, "a percentage with %");
    require(!ui_scale::parse("") && !ui_scale::parse("x") && !ui_scale::parse("1000") && !ui_scale::parse("0.2"),
            "bad values");
    require(ui_scale::next(0) == 100 && ui_scale::next(150) == 175 && ui_scale::next(200) == 0 &&
                ui_scale::next(130) == 0,
            "the settings button cycles auto, 100 .. 200");
    // Windows 150% (AppliedDPI 144): SDL_GetWindowDisplayScale 1.5.
    require(ui_scale::effective(0, 1.5f) == 1.5f, "automatic follows the display");
    require(ui_scale::effective(0, 0.75f) == 1.f, "never below 100%");
    require(ui_scale::effective(0, 1.4999f) == 1.5f, "snapped to 0.05");
    require(ui_scale::effective(125, 1.5f) == 1.25f, "a fixed percentage ignores the display");
    require(ui_scale::label(0, 1.5f) == "自動（150%）" && ui_scale::label(175, 1.75f) == "175%", "labels");
}

void test_window_size() {
    // 3840 x 2160 at 150%: 1280 x 800 -> 1920 x 1200, which fits.
    const auto fit = ui_scale::window_size({1280, 800}, 1.5f, {3840, 2112});
    require(fit.w == 1920 && fit.h == 1200, "1280 x 800 at 150%");
    // 1920 x 1080 at 150%: kept inside the usable area, aspect kept.
    const auto small = ui_scale::window_size({1280, 800}, 1.5f, {1920, 1032});
    require(small.h <= 1032 - 60 && small.w <= 1920 && std::abs(double(small.w) / small.h - 1.6) < 0.01,
            "shrunk into the work area");
    require(ui_scale::logical(1920, 1.5f) == 1280 && ui_scale::logical(1200, 1.5f) == 800, "pixels -> logical");
    require(ui_scale::logical(1280, 1.f) == 1280, "100%");
    // review full A7: the usable area (window coordinates) in real pixels:
    // unchanged at pixel density 1 (Windows), doubled at 2 (Retina / Wayland),
    // so a 2x window keeps 1280 x 800 logical instead of shrinking to half.
    const auto same = ui_scale::usable_in_pixels({1920, 1032}, 1.f);
    require(same.w == 1920 && same.h == 1032, "density 1: unchanged");
    require(ui_scale::usable_in_pixels({1440, 875}, 0.f).w == 1440, "density 0 (failure): unchanged");
    const auto retina = ui_scale::usable_in_pixels({1440, 875}, 2.f);
    require(retina.w == 2880 && retina.h == 1750, "density 2: doubled");
    const auto at2 = ui_scale::window_size({1280, 800}, 2.f, retina);
    require(at2.w == 2560 && at2.h == 1600, "1280 x 800 at 2x fits a 1440 x 875 point screen");
}

void test_mouse() {
    ui_scale::set_current(1.5f);
    SDL_Event e{};
    e.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
    e.button.windowID = 3;
    e.button.x = 960;
    e.button.y = 600;
    ui_scale::to_logical(e, 1.f);
    require(e.button.x == 640 && e.button.y == 400, "a click at 1.5 -> logical");
    SDL_Event pushed{};
    pushed.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
    pushed.button.x = 100;
    ui_scale::to_logical(pushed, 1.f);
    require(pushed.button.x == 100, "--ui-test clicks (windowID 0) are logical already");
    SDL_Event wheel{};
    wheel.type = SDL_EVENT_MOUSE_WHEEL;
    wheel.wheel.windowID = 3;
    wheel.wheel.mouse_x = 300;
    ui_scale::to_logical(wheel, 1.f);
    require(wheel.wheel.mouse_x == 200, "wheel position");
    SDL_Event motion{};
    motion.type = SDL_EVENT_MOUSE_MOTION;
    motion.motion.windowID = 3;
    motion.motion.x = 30;
    motion.motion.xrel = 3;
    ui_scale::to_logical(motion, 2.f); // a 2x pixel density (macOS) at 150%
    require(std::abs(motion.motion.x - 40) < 0.001f && std::abs(motion.motion.xrel - 4) < 0.001f, "density");
    ui_scale::set_current(1.f);
}

void test_detail() {
    ui::set_window_opacity(100); // window-alpha: exact colours here (window_alpha_test covers the alpha)
    ui_scale::set_current(1.5f);
    ro::TextureImage image;
    ui::canvas(image, 100, 40, ui::panel);
    require(image.detail.scale == 1.5f && image.detail.width == 150 && image.detail.height == 60, "sharper copy size");
    ui::fill(image, 10, 10, 20, 10, ui::white);
    const auto at = [&](int x, int y) { return image.detail.pixels[std::size_t(y) * image.detail.width + x]; };
    require(at(15, 15) == ui::white && at(44, 29) == ui::white && at(45, 15) == ui::panel && at(14, 15) == ui::panel,
            "fill covers [15, 45) x [15, 30)");
    // A one-pixel frame line stays one thickness (2 real pixels at 150%).
    ui::frame(image, 0, 0, 100, 40, ui::border);
    require(at(0, 30) == ui::border && at(1, 30) == ui::border && at(2, 30) == ui::panel, "left edge");
    require(at(149, 30) == ui::border && at(147, 30) == ui::panel, "right edge");
    // An icon without a sharper copy is enlarged into the copy.
    ro::TextureImage icon;
    icon.width = icon.height = 2;
    icon.pixels.assign(4, ui::gold);
    ui::blit(image, icon, 50, 20);
    require(at(75, 30) == ui::gold && at(77, 32) == ui::gold && at(78, 33) == ui::panel, "icon enlarged to 3 x 3");
    require(!ui::stale(image), "drawn at the current scale");
    ui_scale::set_current(2.f);
    require(ui::stale(image), "stale after a scale change");
    ui_scale::set_current(1.f);
    require(ui::stale(image), "stale at 100% too (it has a copy)");
    ro::TextureImage plain;
    ui::canvas(plain, 10, 10, ui::panel);
    require(plain.detail.scale == 0 && plain.detail.pixels.empty() && !ui::stale(plain), "no copy at 100%");
}

void test_text() {
    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::cout << "no system font: text detail skipped\n";
        return;
    }
    const TextRenderer text(*font);
    ui_scale::set_current(1.5f);
    const auto label = text.render("Prontera 普隆德拉", 13, ui::white);
    require(label.image.detail.scale == 1.5f, "text carries a sharper copy");
    // Rasterized at 19.5 px rather than enlarged: about 1.5 times as large.
    const double kx = double(label.image.detail.width) / label.image.width;
    const double ky = double(label.image.detail.height) / label.image.height;
    std::cout << "text " << label.image.width << "x" << label.image.height << " -> " << label.image.detail.width << "x" << label.image.detail.height << '\n';
    require(kx > 1.35 && kx < 1.65 && ky > 1.35 && ky < 1.65, "copy size about 1.5x");
    ro::TextureImage box;
    ui::canvas(box, 200, 30, ui::panel);
    ui::text_left(box, label, 4, 24);
    std::size_t lit = 0;
    for (const auto& p : box.detail.pixels) lit += p[0] > 200 && p[1] > 200 && p[2] > 200;
    require(lit > 50, "the text landed in the box's sharper copy");
    ui_scale::set_current(1.f);
    require(text.render("abc", 13, ui::white).image.detail.pixels.empty(), "no copy at 100%");
}

void test_prefs() {
    Preferences prefs;
    prefs.parse("Client.uiScale=150\n");
    require(read_ui_scale(prefs) == 150, "stored percentage");
    prefs.parse("Client.uiScale=133\n");
    require(read_ui_scale(prefs) == 0, "unknown value -> automatic");
    ClientSettings s;
    s.ui_scale = 175;
    store_settings(prefs, s, {});
    require(prefs.get("Client.uiScale") == "175", "written");
    s.ui_scale = 100;
    store_settings(prefs, s, {"--ui-scale"});
    require(prefs.get("Client.uiScale") == "175", "--ui-scale is not written back");
    ClientSettings loaded;
    loaded.ui_scale = 125;
    load_settings(prefs, loaded, {"--ui-scale"});
    require(loaded.ui_scale == 125, "--ui-scale wins over the file");
    load_settings(prefs, loaded, {});
    require(loaded.ui_scale == 175, "read from the file");
}

} // namespace

int main() {
    try {
        test_setting();
        test_window_size();
        test_mouse();
        test_detail();
        test_text();
        test_prefs();
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "dpi_scale_test: ok\n";
    return 0;
}
