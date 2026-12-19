#pragma once

// Colours that come from data (rathena ^RRGGBB codes in NPC scripts and item
// descriptions, <font color>, coloured announcements and msgstringtable
// colours) were picked for the official client's white or light boxes; this
// client draws them on dark panels, where ^0000FF or ^FF0000 is hard to read.
// Own choice: lift a dark colour toward white until its brightness reaches
// min_luma, keeping its hue (blue stays blue, red becomes a light red).

#include "ro/texture.hpp"

#include <algorithm>
#include <cstdint>

namespace text_colour {

inline constexpr int min_luma = 150; // 0..255, Rec. 601 weights

[[nodiscard]] constexpr int luma(ro::Rgba c) { return (c[0] * 299 + c[1] * 587 + c[2] * 114) / 1000; }

// The base text colour of a panel tells whether the panel is dark (light text).
[[nodiscard]] constexpr bool dark_panel(ro::Rgba base) { return luma(base) >= 128; }

[[nodiscard]] constexpr ro::Rgba readable_on_dark(ro::Rgba c) {
    const int y = luma(c);
    if (y >= min_luma) return c;
    // Mixing with white by t raises luma to y + t * (255 - y).
    const int num = min_luma - y, den = 255 - y;
    const auto mix = [&](std::uint8_t v) {
        return std::uint8_t(std::min(255, v + ((255 - v) * num + den - 1) / den));
    };
    return {mix(c[0]), mix(c[1]), mix(c[2]), c[3]};
}

} // namespace text_colour
