#pragma once

#include "windows/inventory_window.hpp"
#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// The equipment window (Alt+Q), laid out as the original: two pages (gear;
// costumes and shadow gear), five slots a side and the character in the
// middle, the ammo under it; a double-click takes an item off.
class EquipWindow {
public:
    ui::Placement place{false, 600, 140};

    // Every inventory entry; only worn ones (wear_state != 0) are shown.
    void set_entries(const std::vector<InventoryWindow::Entry>& entries);
    // The character drawn in the middle (EquipMiscData::render_doll).
    void set_doll(ro::RasterImage doll);
    // The page: 0 gear, 1 costumes and shadow gear.
    void set_tab(int tab);
    [[nodiscard]] int tab() const { return tab_; }
    [[nodiscard]] std::optional<int> tab_at(float mx, float my) const;
    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] bool contains(float mx, float my) const;
    [[nodiscard]] bool on_title(float mx, float my) const;
    // The inventory index of the item in the row under the mouse.
    [[nodiscard]] std::optional<std::uint16_t> item_at(float mx, float my) const;
    [[nodiscard]] std::optional<std::array<float, 2>> row_centre(std::uint16_t index) const;
    // entity-fx: the "off" button on the title bar (roBrowserLegacy
    // EquipmentCommon.js .removeOption), shown with a cart, falcon, Peco,
    // dragon or Madogear; a click sends CZ_REQ_CARTOFF.
    void set_off_button(bool shown);
    [[nodiscard]] bool on_off_button(float mx, float my) const;
    [[nodiscard]] std::optional<std::array<float, 2>> off_button_centre() const;
    const ro::RasterImage& image(const TextRenderer& text);

private:
    [[nodiscard]] const InventoryWindow::Entry* worn(std::uint32_t mask) const;
    std::vector<InventoryWindow::Entry> worn_;
    ro::RasterImage doll_;
    int tab_ = 0;
    bool dirty_ = true;
    bool off_button_ = false; // entity-fx
    ro::RasterImage image_;
};
