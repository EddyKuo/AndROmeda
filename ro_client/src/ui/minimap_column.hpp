#pragma once

#include "render/text.hpp"
#include "ui/minimap.hpp"
#include "ui/ui_panel.hpp"

#include <string>
#include <vector>

// gps: the column of small buttons left of the minimap (商城, 輪盤, GPS, 指令),
// in logical pixels like every window (ui_scale.hpp scales them). The
// minimap is drawn at (screen_w - its width - 8, 8) (render_windows.cpp);
// the column hugs its left edge with a 4 px gap, top aligned with it.
// Sizes are this project's own (the user asked for smaller buttons closer to
// the map than the old 64 x 28 ones at screen_w - 260).
namespace minimap_column {

inline constexpr int button_w = 40, button_h = 18, spacing = 4, gap = 4, top = 8, margin = 8;
// Slots from the top. minimap-markers: "NPC" switches the NPC and warp marks.
inline constexpr int cash_slot = 0, roulette_slot = 1, gps_slot = 2, command_slot = 3, npc_slot = 4,
                     plugin_slot = 5; // only while there is a plugin host

[[nodiscard]] inline int left(int screen_w) { return screen_w - margin - (Minimap::side + 2) - gap - button_w; }
[[nodiscard]] inline int slot_y(int slot) { return top + slot * (button_h + spacing); }

// One rounded button (ui::frame round the whole small image cuts the
// corners) blitted into the panel's image at (x, y), with a hot area.
// lit: drawn highlighted (GPS running).
void button(ui::Panel& panel, const TextRenderer& text, int x, int y, const std::string& label, int action,
            bool lit = false);

// For the MCP state (client_control.cpp "minimap_buttons"): what was drawn
// this frame, screen rectangles in logical pixels.
struct Drawn {
    std::string name;
    float x = 0, y = 0, w = 0, h = 0;
    bool lit = false;
};
std::vector<Drawn>& drawn();
void note(const std::string& name, float x, float y, bool lit);

} // namespace minimap_column
