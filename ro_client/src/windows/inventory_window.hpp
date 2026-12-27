#pragma once

#include "render/text.hpp"
#include "ui/scroll_bar.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <functional>
#include <array>
#include <optional>
#include <string>
#include <vector>

// The inventory window: three tabs of item icons with their amounts, the
// weight at the bottom. It is drawn into one image on the CPU and rebuilt
// only when something in it changes; the caller puts that image on screen.
// Tabs follow roBrowserLegacy src/UI/Components/Inventory/InventoryCommon.js
// getItemTab; the look is this client's own.
class InventoryWindow {
public:
    enum class Tab { usable, equip, etc, favorite }; // favorite: shops-inv (InventoryCommon.js TAB.FAV)
    struct Entry {
        ro::protocol::InventoryItem item;
        std::string name;
        const ro::TextureImage* icon = nullptr; // 24 x 24 inventory icon; nullptr draws a placeholder
    };
    // What is under a window pixel.
    struct Pick {
        enum class Part { none, frame, title, tab, slot, expand } part = Part::none; // expand: shops-inv
        Tab tab = Tab::usable;
        std::uint16_t index = 0; // inventory index for a slot
    };

    bool visible = false;
    float x = 40, y = 90; // top-left corner on screen
    // The same window shows the storage: another title, and a footer line
    // instead of the weight when footer is set.
    std::string title = "背包", hint = "Alt+E";
    void set_footer(std::string footer);
    // shops-inv: the bag's fourth tab for items with PlaceETCTab set
    // (InventoryCommon.js favoriteTab), the item count against the slot limit
    // and the expansion button (inventoryExpansion: .ncnt / .mcnt / .item_expansion).
    bool favorites = false;
    void set_capacity(int count, int limit);

    [[nodiscard]] static Tab tab_of(const ro::protocol::InventoryItem& item);

    void set_entries(std::vector<Entry> entries);
    // Weight in the server's units (tenths, rathena SP_WEIGHT / SP_MAXWEIGHT).
    void set_weight(std::int64_t weight, std::int64_t max_weight);
    // entity-fx: the weight shows in red from this percentage on
    // (ZC_RECOVER_PENALTY_OVERWEIGHT; rathena natural_heal_weight_rate, 50 by default).
    void set_heavy_percent(int percent);
    void set_tab(Tab tab);
    [[nodiscard]] Tab tab() const { return tab_; }
    // Mouse wheel over the grid: positive scrolls up.
    void scroll(int rows);
    // scrollbar-drag (ui/scroll_bar.hpp): the grid's bar in window pixels
    // (inactive when one page holds the tab), and a jump to a first row.
    [[nodiscard]] ui::ScrollBar scroll_bar() const;
    void scroll_to(int first_row);

    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    // mx, my are screen pixels.
    [[nodiscard]] Pick pick(float mx, float my) const;
    [[nodiscard]] const Entry* entry(std::uint16_t index) const;
    // The item under a screen point, on the shown tab and scroll position
    // (hover box and right click); nullptr elsewhere.
    [[nodiscard]] const Entry* item_at(float mx, float my) const;
    // Screen centre of a slot on the current tab, when it is scrolled into view.
    [[nodiscard]] std::optional<std::array<float, 2>> slot_centre(std::uint16_t index) const;

    // A dark box with one line of text per entry, origin at its top-left.
    [[nodiscard]] static ro::RasterImage tooltip(const TextRenderer& text, const std::vector<std::string>& lines);

    // The cooldown fan (cooldowns.hpp): how much of an ID's cooldown has
    // passed (0..1, nullopt: not cooling); the window draws itself again when
    // `key` changes (a fan moved a step).
    void set_cooldowns(std::function<std::optional<float>(std::uint32_t)> share, std::uint64_t key) {
        cooldown_ = std::move(share);
        if (key != cooldown_key_) {
            cooldown_key_ = key;
            dirty_ = true;
        }
    }
    // The window image, origin at its top-left corner.
    [[nodiscard]] const ro::RasterImage& image(const TextRenderer& text);

private:
    [[nodiscard]] std::vector<const Entry*> shown() const;
    [[nodiscard]] int rows_total() const;

    std::vector<Entry> entries_;
    std::int64_t weight_ = 0, max_weight_ = 0;
    int heavy_percent_ = 50; // entity-fx
    std::string footer_;
    int count_ = 0, limit_ = 0; // shops-inv: set_capacity
    Tab tab_ = Tab::usable;
    int scroll_ = 0;
    std::function<std::optional<float>(std::uint32_t)> cooldown_;
    std::uint64_t cooldown_key_ = 0;
    bool dirty_ = true;
    ro::RasterImage image_;
};
