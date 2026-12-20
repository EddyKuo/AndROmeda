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
