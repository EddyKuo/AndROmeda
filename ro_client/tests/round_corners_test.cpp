// round-corners (ui.hpp, window_chrome.hpp): a frame round a whole window
// image cuts its corners like twRO's window pieces (2 transparent pixels on
// the outer row, 1 on the next, the outline drawn along the cut), in the
// sharper copy too; a frame inside the image cuts nothing; the neon outline
// goes round the cut.
#include "ui/ui.hpp"
#include "ui/ui_scale.hpp"
#include "ui/window_chrome.hpp"

#include <cmath>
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

constexpr ro::Rgba border{10, 20, 30, 255};
constexpr ro::Rgba clear{0, 0, 0, 0};

ro::Rgba at(const ro::TextureImage& image, int x, int y) { return image.pixels[std::size_t(y) * image.width + x]; }

void test_window_corners() {
    ui::set_window_opacity(100);
    ui_scale::set_current(1.f);
    ro::TextureImage image;
    ui::canvas(image, 20, 12, ui::panel);
    ui::frame(image, 0, 0, 20, 12, border);
    // Top-left, as in titlebar_left.bmp: "..##", ".###", "####".
    require(at(image, 0, 0) == clear && at(image, 1, 0) == clear && at(image, 0, 1) == clear, "cut pixels");
    require(at(image, 2, 0) == border && at(image, 1, 1) == border && at(image, 0, 2) == border, "outline on the cut");
    require(at(image, 2, 1) == ui::panel && at(image, 1, 2) == ui::panel && at(image, 2, 2) == ui::panel,
            "inside untouched");
    // The other three corners, mirrored.
    require(at(image, 19, 0) == clear && at(image, 18, 0) == clear && at(image, 19, 1) == clear, "top-right cut");
    require(at(image, 18, 1) == border, "top-right outline");
    require(at(image, 0, 11) == clear && at(image, 1, 11) == clear && at(image, 0, 10) == clear, "bottom-left cut");
    require(at(image, 19, 11) == clear && at(image, 18, 11) == clear && at(image, 19, 10) == clear,
            "bottom-right cut");
    require(at(image, 18, 10) == border, "bottom-right outline");
    // Straight edges keep the plain outline.
    require(at(image, 3, 0) == border && at(image, 0, 3) == border && at(image, 10, 11) == border, "edges");
}

void test_inner_frame() {
    ro::TextureImage image;
    ui::canvas(image, 20, 12, ui::panel);
    ui::frame(image, 2, 2, 10, 6, border); // a slot or a box inside a window
    require(at(image, 2, 2) == border && at(image, 0, 0) == ui::panel, "an inner frame cuts nothing");
    ro::TextureImage tiny;
    ui::canvas(tiny, 5, 5, ui::panel);
    ui::frame(tiny, 0, 0, 5, 5, border);
    require(at(tiny, 0, 0) == border, "too small to cut");
}

void test_sharper_copy() {
    ui_scale::set_current(1.5f);
    ro::TextureImage image;
    ui::canvas(image, 20, 12, ui::panel);
    ui::frame(image, 0, 0, 20, 12, border);
    const auto& d = image.detail;
    require(d.scale == 1.5f && d.width == 30 && d.height == 18, "copy size");
    const auto px = [&](int x, int y) { return d.pixels[std::size_t(y) * d.width + x]; };
    // Logical centre sums below 2.5 are cut, below 3.5 outlined.
    require(px(0, 0) == clear && px(2, 0) == clear && px(0, 2) == clear, "copy cut");
    require(px(3, 0) == border && px(4, 0) == border && px(2, 2) == border, "copy outline");
    require(px(4, 1) == ui::panel || px(4, 1) == border, "copy inside");
    require(px(3, 3) == ui::panel, "copy inside untouched");
    require(px(29, 17) == clear && px(29, 0) == clear && px(0, 17) == clear, "copy corners mirrored");
    ui_scale::set_current(1.f);
}

void test_neon_follows_cut() {
    using namespace window_chrome;
    // The line's inner edge (1 px inside the window) passes through the
    // cut: a vertex near the top-left corner lies on the diagonal x + y = cut
    // or beyond it, never in the cut-off triangle's corner.
    const auto line = neon_outline(10, 20, 120, 80, 0, Part::line);
    bool on_previous = false, on_this = false;
    for (const auto& v : line) {
        if (std::abs(v.x - 10) < 3 && std::abs(v.y - 20) < 3) {
            require((v.x - 10) + (v.y - 20) > -0.01f || v.x < 10 || v.y < 20, "inner vertex past the cut");
        }
        on_previous = on_previous || (v.x < 10 && v.y > 20.5f && v.y < 23);
        on_this = on_this || (v.y < 20 && v.x > 10.5f && v.x < 13);
    }
    require(on_previous && on_this, "the line turns the corner on both sides of the cut");
}

} // namespace

int main() {
    test_window_corners();
    test_inner_frame();
    test_sharper_copy();
    test_neon_follows_cut();
    if (failures) return EXIT_FAILURE;
    std::cout << "round_corners_test: ok\n";
    return EXIT_SUCCESS;
}
