#pragma once

// target-snap: which unit a left click or a unit-targeted skill takes when the
// mouse is near a unit but not on its picture, the cursor snap that shows it
// first, the steady click box and the /snap, /itemsnap commands.
//
// roBrowserLegacy (read for behaviour only, GPL-3.0):
//  - src/Controls/ProcessCommand.js snap / itemsnap: each toggles
//    Preferences.Controls.snap / itemsnap, saves it and prints
//    DB.getMessage(271 + snap) / DB.getMessage(276 + itemsnap) taken before
//    the toggle (271 "on" when it was off, 272 "off" when it was on).
//  - src/Preferences/Controls.js: both default false there; this client turns
//    them on by default (user request 2026-12-18).
//  - src/UI/CursorManager.js render: with snap the cursor is drawn at the
//    centre of the monster's bounding rectangle (TYPE_MOB, NPC_ABR,
//    NPC_BIONIC); with itemsnap at the item's centre.
// roBrowser snaps only while the mouse is on the unit's picture; the magnet
// around it (magnet_px, magnet_cells) is this client's own, so that a
// moving monster can be hit by clicking just beside it (user request
// 2026-12-18). Both distances are 推論 (no source gives the original
// client's numbers).

#include <array>
#include <cstddef>
#include <cstdint>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <vector>

namespace target_snap {

// 推論: how far from a unit's click box the mouse may be, in logical pixels.
inline constexpr float magnet_px = 40;
// 推論: a unit standing this many cells (Chebyshev) from the cell under the
// mouse is taken too, whatever the box distance (far camera, small sprites).
inline constexpr int magnet_cells = 1;
// render_world.cpp: a click box is at least 24 x 24 pixels so small sprites
// can be hit (this project's earlier choice, kept).
inline constexpr float min_box_px = 24;

// A unit's click box in window pixels, as render_units collects them.
struct Box {
    std::uint32_t id = 0;
    float left = 0, top = 0, right = 0, bottom = 0;
    float depth = 0;           // eye-space z: larger is nearer the camera
    bool item = false;
    bool player = false;       // other players and the hero
    bool npc = false;          // clicking talks to it
    bool self = false;         // the hero
    bool attackable = false;   // a player a plain click attacks (pvp_target click_attacks)
    int cell_x = 0, cell_y = 0; // the cell under the feet
};

// What the click is for.
enum class Aim {
    none,    // a plain left click: attack a monster, pick an item, talk
    enemy,   // a skill with inf_attack (or a companion order / skill)
    support, // a skill with inf_support and not inf_attack
};

struct Options {
    Aim aim = Aim::none;
    bool snap = true;      // /snap: monsters (and skill targets)
    bool item_snap = true; // /itemsnap: items on the ground
};

struct Choice {
    std::size_t index = 0; // into the boxes
    bool snapped = false;  // taken by the magnet, not under the mouse
};

struct Cell {
    int x = 0, y = 0;
};

// Pixels from (x, y) to the box's edge; 0 inside.
[[nodiscard]] float distance(const Box& box, float x, float y);
[[nodiscard]] std::array<float, 2> centre(const Box& box);
// The box grown around its centre to at least min_box_px each way.
[[nodiscard]] Box widen(Box box);

// The unit a click at (x, y) takes. A box under the mouse wins, the one
// nearest the camera first (unchanged from before). Otherwise, with the
// matching snap option, the valid unit whose box is nearest the mouse within
// magnet_px, or standing within magnet_cells of mouse_cell. Valid:
//  - aiming: no items or NPCs; with Aim::enemy no hero and no player a plain
//    click would not attack (SkillTargetSelection.js intersectEntity: ENEMY
//    skills skip Session.Entity and need Shift / PvP for players); with
//    Aim::support only players (FRIEND), the hero included. Under the mouse
//    any unit but items and NPCs, as before.
//  - plain click: no player the click would not attack (clientfix D); the
//    magnet takes monsters (snap) and items (itemsnap) only.
[[nodiscard]] std::optional<Choice> choose(std::span<const Box> boxes, float x, float y,
                                           std::optional<Cell> mouse_cell, const Options& options);

// The sprite frame a click box is built from, in sprite pixels (ClientApp::Drawn).
struct Frame {
    int origin_x = 0, origin_y = 0;
    unsigned width = 0, height = 0;
    friend bool operator==(const Frame&, const Frame&) = default;
};

// The standing frame of each unit, kept while the unit's look and facing stay
// the same, so the click box does not follow the walk / attack frames.
class IdleFrames {
public:
    // The frame for unit id with look `look` facing `direction`; `make` draws
    // the standing frame when the cache has none for these.
    template <class Make>
    Frame get(std::uint32_t id, const void* look, unsigned direction, Make&& make) {
        auto& slot = units_[id];
        slot.seen = true;
        if (!slot.valid || slot.look != look || slot.direction != direction) {
            slot.frame = make();
            slot.look = look;
            slot.direction = direction;
            slot.valid = true;
            ++made_;
        }
        return slot.frame;
    }
    // Forgets the units not asked for since the last sweep.
    void sweep();
    [[nodiscard]] std::size_t size() const { return units_.size(); }
    [[nodiscard]] std::size_t made() const { return made_; }

private:
    struct Slot {
        Frame frame;
        const void* look = nullptr;
        unsigned direction = 0;
        bool valid = false;
        bool seen = false;
    };
    std::map<std::uint32_t, Slot> units_;
    std::size_t made_ = 0;
};

// msgstringtable IDs (ProcessCommand.js) and the twRO text of those rows
// (data/msgstringtable.csv in data.grf, read 2026-12-18), used when the table
// is not loaded.
inline constexpr std::size_t msg_snap_on = 271, msg_item_snap_on = 276;

// "/snap" and "/itemsnap": flips the option and returns the chat line;
// nothing for other lines. messages: msgstringtable rows (may be null).
[[nodiscard]] std::optional<std::string> command(std::string_view line, bool& snap, bool& item_snap,
                                                 const std::vector<std::string>* messages);

} // namespace target_snap
