#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <array>
#include <optional>
#include <string>

// The hotkey bar at the bottom of the screen, after roBrowserLegacy
// src/UI/Components/ShortCut/ShortCut.js: four rows of nine slots stacked
// top to bottom (ShortCut.html data-index 0..35, the server's hotkey list
// ZC_SHORTCUT_KEY_LIST read in that order), of which the first `size` rows
// are shown (_preferences.size, 1 by default; F12 "SkillBarSize" EXTEND
// cycles 0..rows, the close box sets 0). Each row has its own keys
// (ShortCutControls.js F1_* F1..F9, F2_* 1..9, F3_* Q..O, F4_* A..L). The
// caller fills each slot with an icon, a corner label and the key it
// answers to. The look is this project's own.
class HotkeyBar {
public:
    static constexpr int slots = 9, rows = 4, total = slots * rows;
    struct Slot {
        const ro::TextureImage* icon = nullptr;
        std::string corner; // an item's amount or a skill's level
        bool empty = true;
        std::string key;    // the key shown under the slot (the current binding)
        int cooldown = -1;  // cooldown fan step 0..Cooldowns::steps (cooldowns.hpp), -1: not cooling
        std::string name;   // the skill's or item's name, for the tooltip
    };
    float x = 0, y = 0;
    // Moved by the player (dragged by an empty slot or the frame); until
    // then render_windows.cpp centres it at the bottom. Saved in the
    // preferences as ShortCut.x / ShortCut.y (-1: not moved). The user asked
    // for a movable bar (2026-12-09); roBrowserLegacy ShortCut.js is fixed.
    bool placed = false;
    std::optional<std::array<float, 2>> grab; // pointer offset while dragging
    [[nodiscard]] bool empty_slot(int slot) const {
        return slot < 0 || slot >= total || shown_[std::size_t(slot)].empty;
    }
    // Keeps the bar on a w x h screen.
    void clamp_to(int w, int h);

    void set_slots(const std::array<Slot, total>& shown);
    // Rows shown, 0..rows (0: hidden until F12).
    [[nodiscard]] int size() const { return size_; }
    void set_size(int size);
    // ShortCut.onShortCut EXTEND: (size + 1) % (rows + 1).
    void extend() { set_size((size_ + 1) % (rows + 1)); }

    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] bool contains(float mx, float my) const;
    // The slot (0..35, as in the server list) under the mouse.
    [[nodiscard]] std::optional<int> slot_at(float mx, float my) const;
    // The extend button on the left (ShortCut.html .resize).
    [[nodiscard]] bool on_extend(float mx, float my) const;
    // The close box (ShortCut.html .close, onClose: size 0).
    [[nodiscard]] bool on_close(float mx, float my) const;
    [[nodiscard]] std::array<float, 2> slot_centre(int slot) const;
    // The text shown while the mouse is on a slot (ShortCut.js
    // onContainerMouseEnter / updateAllTooltips: "[ key ] name"); empty for
    // an empty slot.
    [[nodiscard]] std::string tooltip(int slot) const;
    const ro::RasterImage& image(const TextRenderer& text);

    // An icon pressed on the bar, for dragging it to another slot
    // (ShortCut.js onDragStart / onDrop) or using it on release.
    std::optional<int> pressed;
    float press_x = 0, press_y = 0;

private:
    std::array<Slot, total> shown_{};
    int size_ = 1;
    bool dirty_ = true;
    ro::RasterImage image_;
};
