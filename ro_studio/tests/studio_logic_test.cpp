// ro_studio/src/studio_logic.hpp: the parts of the studio window's fixes that
// do not need Qt (927-ro-studio-review.md #1, #2, #5, #6).

#include "studio_logic.hpp"

#include <cmath>
#include <iostream>
#include <limits>
#include <stdexcept>

namespace {

void require(bool passed, const char* message) {
    if (!passed) throw std::runtime_error(message);
}

void intervals() {
    require(studio::frame_interval_ms(4.0f) == 96, "4 units of 24 ms");
    require(studio::frame_interval_ms(0.1f) == 2, "short interval rounds, not 1 ms");
    // Used to become int(NaN * 24) (undefined) or max(1, ...) = a 1 ms timer.
    require(studio::frame_interval_ms(std::numeric_limits<float>::quiet_NaN()) == 150, "NaN falls back");
    require(studio::frame_interval_ms(std::numeric_limits<float>::infinity()) == 150, "inf falls back");
    require(studio::frame_interval_ms(0.0f) == 150, "zero falls back");
    require(studio::frame_interval_ms(-3.0f) == 150, "negative falls back");
    require(studio::frame_interval_ms(1e30f) == 60000, "huge interval is capped");
    require(!studio::animates(0) && !studio::animates(1) && studio::animates(2), "one-frame poses do not animate");
}

void sprite_images() {
    ro::Sprite sprite;
    sprite.indexed.resize(2);
    sprite.true_color.resize(3);
    // Was indexed.size() only: true-colour images could not be previewed.
    require(studio::sprite_image_count(sprite) == 5, "count includes true-colour images");
    require(studio::sprite_image_at(sprite, 1) == studio::SpriteImageRef{false, 1}, "indexed image");
    require(studio::sprite_image_at(sprite, 2) == studio::SpriteImageRef{true, 0}, "first true-colour image");
    require(studio::sprite_image_at(sprite, 4) == studio::SpriteImageRef{true, 2}, "last true-colour image");
    require(!studio::sprite_image_at(sprite, 5), "past the end");
    ro::Sprite only_true_color;
    only_true_color.true_color.resize(1);
    require(studio::sprite_image_count(only_true_color) == 1, "true-colour-only sprite has an image");
    require(studio::sprite_image_at(only_true_color, 0) == studio::SpriteImageRef{true, 0}, "true-colour-only");
}

void worn_items() {
    // A top+middle headgear (fills slots 0 and 1) and a weapon (slot 3).
    studio::WornItems worn{5000u, 5000u, std::nullopt, 1101u, std::nullopt, std::nullopt};
    const auto freed = studio::take_off(worn, 5000);
    require(freed.size() == 2 && freed[0] == 0 && freed[1] == 1, "every slot of the headgear is freed");
    require(!worn[0] && !worn[1] && worn[3] == 1101u, "other items stay");
    require(studio::take_off(worn, 5000).empty(), "taking off again frees nothing");
}

void rows() {
    // An invalid proxy index maps to row -1 (was size_t(-1) into rows_.at).
    require(!studio::checked_row(-1, 10), "invalid index");
    require(!studio::checked_row(10, 10), "past the end");
    require(studio::checked_row(9, 10) == 9u, "last row");
    require(!studio::checked_row(0, 0), "empty model");
}

} // namespace

int main() try {
    intervals();
    sprite_images();
    worn_items();
    rows();
    std::cout << "studio_logic tests passed\n";
    return 0;
} catch (const std::exception& error) {
    std::cerr << "FAILED: " << error.what() << '\n';
    return 1;
}
