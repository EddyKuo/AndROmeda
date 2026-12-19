// window-alpha (ui.hpp): window backgrounds see-through by the opacity
// setting; frames, the filled part of bars and blitted text stay opaque;
// images not started by canvas() are left alone; a changed setting makes
// cached window images stale.
#include "ui/ui.hpp"

#include <cstdlib>
#include <iostream>

namespace {

int failures = 0;

void require(bool condition, const char* message) {
    if (!condition) {
        std::cerr << "FAIL: " << message << '\n';
        ++failures;
    }
}

ro::Rgba at(const ro::TextureImage& image, int x, int y) { return image.pixels[std::size_t(y) * image.width + x]; }

void test_choices() {
    require(ui::next_opacity(100) == 90 && ui::next_opacity(70) == 60 && ui::next_opacity(50) == 100,
            "the settings button cycles 100 .. 50");
    require(ui::next_opacity(33) == 100, "an unknown value goes to the first choice");
    ui::set_window_opacity(5);
    require(ui::window_opacity() == 10, "kept to 10 at least");
    ui::set_window_opacity(200);
    require(ui::window_opacity() == 100, "kept to 100 at most");
}

void test_window() {
    ui::set_window_opacity(50);
    ro::TextureImage image;
    ui::canvas(image, 20, 10, ro::Rgba{10, 20, 30, 200});
    require(image.detail.opacity == 50, "canvas records the opacity");
    require(at(image, 5, 5) == ro::Rgba{10, 20, 30, 100}, "the background at half its alpha");
    ui::fill(image, 0, 0, 4, 4, ro::Rgba{1, 2, 3, 255});
    require(at(image, 1, 1)[3] == 127, "a fill at half alpha");
    ui::frame(image, 0, 0, 20, 10, ro::Rgba{9, 9, 9, 255});
    require(at(image, 0, 5)[3] == 255 && at(image, 19, 5)[3] == 255 && at(image, 10, 9)[3] == 255,
            "the frame stays opaque (the corners are cut: round_corners_test)");
    ui::bar(image, 2, 2, 12, 6, 1.0, ro::Rgba{0, 200, 0, 255});
    require(at(image, 7, 4) == ro::Rgba{0, 200, 0, 255}, "the bar's value stays opaque");
    ro::TextureImage dot;
    dot.width = dot.height = 1;
    dot.pixels = {ro::Rgba{255, 255, 255, 255}};
    ui::blit(image, dot, 10, 5);
    require(at(image, 10, 5)[3] == 255, "text and icons (blit) stay opaque");

    require(!ui::stale(image), "fresh at its own opacity");
    ui::set_window_opacity(80);
    require(ui::stale(image), "stale once the setting changes");
    ui::set_window_opacity(50);
    require(!ui::stale(image), "fresh again at the same setting");
}

void test_other_images() {
    ui::set_window_opacity(50);
    // A cast bar over a head (render_windows.cpp) is not a window: no canvas().
    ro::TextureImage bar;
    bar.width = 6, bar.height = 2;
    bar.pixels.assign(12, ro::Rgba{0, 0, 0, 0});
    ui::fill(bar, 0, 0, 6, 2, ro::Rgba{90, 200, 255, 255});
    require(at(bar, 3, 1)[3] == 255, "fills on other images stay as given");
    require(!ui::stale(bar), "other images never go stale by opacity");
    ui::set_window_opacity(100);
    ro::TextureImage solid;
    ui::canvas(solid, 4, 4, ro::Rgba{1, 1, 1, 255});
    require(at(solid, 0, 0)[3] == 255, "100% is opaque");
}

} // namespace

int main() {
    test_choices();
    test_window();
    test_other_images();
    if (failures) return EXIT_FAILURE;
    std::cout << "window_alpha ok\n";
    return EXIT_SUCCESS;
}
