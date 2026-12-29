#pragma once

#include "render/text.hpp"

#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <string>
#include <string_view>

// A small "how many?" window, used for dropping part of a stack. Enter or
// the OK button confirms, Esc or Cancel closes it.
class AmountPrompt {
public:
    bool visible = false;
    float x = 0, y = 0;

    // purpose tells the caller what the amount is for (0 drop, 1 shop cart).
    // start is the amount shown first, 0 for max. It is selected, as in
    // roBrowserLegacy InputBox.js setType: the first digit typed replaces it.
    void open(std::uint16_t index, int max, std::string title, float at_x, float at_y, int purpose = 0,
              int start = 0);
    [[nodiscard]] int purpose() const { return purpose_; }
    // Counts open() calls, so a caller can tell a new question from the
    // last one (review cr-1205 P1, ClientApp::note_amount_item).
    [[nodiscard]] unsigned serial() const { return serial_; }
    void close() { visible = false; }
    // It opens beside the bag, which may stand at the edge of the screen.
    void keep_inside(int screen_w, int screen_h);
    [[nodiscard]] std::uint16_t index() const { return index_; }
    // The typed amount clamped to 1..max.
    [[nodiscard]] int value() const;
    void type(std::string_view utf8);
    void backspace();
    enum class Part { none, frame, ok, cancel };
    [[nodiscard]] Part pick(float mx, float my) const;
    [[nodiscard]] std::array<float, 2> ok_centre() const;
    const ro::RasterImage& image(const TextRenderer& text);

private:
    std::uint16_t index_ = 0;
    int max_ = 1, purpose_ = 0;
    unsigned serial_ = 0;
    std::string title_, input_;
    bool selected_ = false; // input_ is still the start amount
    bool dirty_ = true;
    ro::RasterImage image_;
};
