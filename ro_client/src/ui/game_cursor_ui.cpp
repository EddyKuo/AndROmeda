// cursor: the clickable parts of ui::Panel windows for the game cursor
// (CursorManager.js CLICKABLE_SELECTOR: buttons, fields, links).
#include "ui/game_cursor.hpp"
#include "ui/ui_panel.hpp"

namespace {

bool panel_clickable(const ro::RasterImage& image, float x, float y) {
    // Only the panel whose image is being drawn right now (its image() was the
    // last one asked for): that panel is alive while its image is drawn.
    if (&image != ui::last_image || !ui::last_image_panel) return false;
    return ui::last_image_panel->hot_at(x, y).has_value();
}

[[maybe_unused]] const bool registered = (game_cursor::probe::panel_clickable = &panel_clickable, true);

} // namespace
