#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/appearance.hpp"
#include "ro/protocol.hpp"
#include "ro/sprite_raster.hpp"

#include <map>
#include <memory>
#include <optional>
#include <string>
#include <tuple>
#include <vector>

namespace ro {
class Vfs;
}

// Widgets of the login, server list and character screens (login_screen.cpp).
// Each panel is composed into one RGBA image on the CPU like the game's
// windows (ui.hpp); the look is this project's own.
namespace login_ui {

inline constexpr ro::Rgba field_bg{20, 23, 31, 255}, field_edge{96, 108, 134, 255}, focus_edge{255, 214, 90, 255},
    hover_face{92, 132, 186, 255}, disabled_face{58, 62, 74, 255}, danger_face{150, 64, 70, 255},
    ok_face{56, 128, 96, 255}, selected_edge{255, 214, 90, 255}, warn_text{255, 150, 120, 255};

// A one-line text input.
struct Field {
    std::string value;
    bool secret = false;      // drawn as '*'
    std::size_t max_bytes = 23; // NAME_LENGTH - 1 (rathena)
    bool digits_only = false;
    // Appends typed UTF-8 text within the limits.
    void type(std::string_view text);
    // Removes the last UTF-8 character.
    void erase();
};

void button(ro::TextureImage& out, const TextRenderer& text, const ui::Rect& r, const std::string& label, bool hover,
            bool enabled = true, ro::Rgba face = ui::button);
void field(ro::TextureImage& out, const TextRenderer& text, const ui::Rect& r, const Field& value, bool focused,
           bool caret);
void centred(ro::TextureImage& out, const TextRenderer& text, const std::string& s, float size, ro::Rgba color,
             const ui::Rect& r);
// Text wrapped to width (by UTF-8 character), one image line per entry.
std::vector<std::string> wrap(const TextRenderer& text, const std::string& s, float size, int width);

// A composed panel placed on screen, with its clickable controls in screen
// coordinates and character sprites drawn over it.
struct Panel {
    ro::RasterImage image;
    int x = 0, y = 0;
    struct Control {
        std::string id;
        ui::Rect rect; // screen
        bool enabled = true;
    };
    std::vector<Control> controls;
    struct Sprite {
        const ro::RasterImage* image = nullptr;
        int feet_x = 0, feet_y = 0; // screen
        int scale = 1;
    };
    std::vector<Sprite> sprites;

    // A new panel image (ui::window) at (x, y).
    Panel(const TextRenderer& text, int x, int y, int w, int h, const std::string& title, const std::string& hint = {});
    Panel() = default;
    // Records a control at a rectangle relative to the panel and returns that rectangle.
    const ui::Rect& control(const std::string& id, ui::Rect local, bool enabled = true);
    [[nodiscard]] bool hovered(const std::string& id, std::optional<ui::Rect> mouse) const;
    [[nodiscard]] const Control* find(const std::string& id) const;
    [[nodiscard]] const Control* at(int sx, int sy) const;

private:
    ui::Rect local_; // scratch for control()
};

// Paper dolls of characters on the select and create screens, resolved once
// per look (ro::AppearanceDb::resolve) and rasterized per frame.
class Dolls {
public:
    Dolls(const ro::AppearanceDb* db, const ro::Vfs* files) : db_(db), files_(files) {}
    // The doll for look in the player action (0 stand, 2 sit, 4 ready to
    // fight, 8 dead; roBrowserLegacy EntityAction.js) facing direction
    // (0 south, counting clockwise), elapsed_ms into the animation; nullptr
    // when there is no appearance table or the look cannot be resolved.
    const ro::RasterImage* image(const ro::protocol::Look& look, std::size_t action, unsigned direction,
                                 double elapsed_ms);

private:
    struct Key {
        ro::protocol::Look look;
        bool operator<(const Key& other) const;
    };
    const ro::AppearanceDb* db_;
    const ro::Vfs* files_;
    std::map<Key, std::shared_ptr<const ro::ResolvedAppearance>> resolved_;
    std::map<std::tuple<Key, std::size_t, unsigned, std::size_t>, ro::RasterImage> frames_;
};

} // namespace login_ui
