#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <array>
#include <string>
#include <vector>

// A centred box with a few lines of text and one button, e.g. the death
// notice with "back to the save point", or two (a party invitation's accept
// and decline). The look is this project's own.
class NoticeWindow {
public:
    bool visible = false;
    float x = 0, y = 0;

    // second empty = one button.
    void show(std::string title, std::vector<std::string> lines, std::string button, std::string second = {});
    void hide() { visible = false; }
    // Centres the window on a screen of this size.
    void centre(int screen_w, int screen_h);
    [[nodiscard]] bool contains(float mx, float my) const;
    [[nodiscard]] bool on_button(float mx, float my) const;
    [[nodiscard]] std::array<float, 2> button_centre() const;
    [[nodiscard]] bool on_second(float mx, float my) const;
    [[nodiscard]] std::array<float, 2> second_centre() const;
    const ro::RasterImage& image(const TextRenderer& text);

private:
    [[nodiscard]] int height() const;
    std::string title_, button_, second_;
    std::vector<std::string> lines_;
    bool dirty_ = true;
    ro::RasterImage image_;
};
