#pragma once

#include "app/frame_pace.hpp"

#include <SDL3/SDL_stdinc.h>

struct SDL_Window;

// What the player sees of the window, and the refresh rate of its screen.
// Asked twice a second: Windows tells no program that others cover its window.
class WindowView {
public:
    // focused as the player's keyboard has it, at once; the rest up to half a second late.
    [[nodiscard]] frame_pace::View look(SDL_Window* window);
    [[nodiscard]] float refresh() const { return refresh_; } // 0: not known

private:
    Uint64 looked_ns_ = 0;
    bool hidden_ = false;
    float refresh_ = 0;
};
