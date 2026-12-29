#pragma once

#include "render/text.hpp"
#include "ui/scroll_bar.hpp"
#include "ui/ui.hpp"

#include "windows/item_tooltip.hpp"

#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// The NPC shop window: first "buy or sell", then a list of items with their
// prices. Clicking a row asks how many and puts them in the cart; the
// button at the bottom sends the whole cart. The look is this project's own.
class ShopWindow {
public:
    enum class Mode { none, choose, buy, sell };
    struct Row {
        std::uint32_t item_id = 0;
        std::uint16_t index = 0; // sell: inventory index
        std::string name;
        const ro::TextureImage* icon = nullptr;
        std::int64_t price = 0;
        int max = 0;             // sell: how many are owned; buy: a cap per purchase
        int cart = 0;            // how many are in the cart
        // shoptip56: what the packet tells of the item, for its tooltip
        // (vending: ZC_PC_PURCHASE_ITEMLIST_FROMMC; selling: the bag or cart row).
        int refine = 0;
        bool identified = true;
        std::array<std::uint32_t, 4> cards{};
        ro::protocol::ItemOptions options{};
        int grade = 0;
    };
    struct Pick {
        enum class Part { none, frame, title, row, buy, sell, ok, cancel } part = Part::none;
        int row = -1;
    };

    ui::Placement place{false, 0, 0};
    bool placed = false;
    // Set after show() to reuse the window for vending: the title and the
    // main button's label (empty: the NPC shop's own).
    std::string heading, ok_label;

    [[nodiscard]] Mode mode() const { return mode_; }
    [[nodiscard]] std::uint32_t npc() const { return npc_; }
    void choose(std::uint32_t npc);
    void show(Mode mode, std::vector<Row> rows);
    void close();
    void set_zeny(std::int64_t zeny);
    void set_cart(int row, int amount);
    void set_price(int row, std::int64_t price);
    [[nodiscard]] const std::vector<Row>& rows() const { return rows_; }
    [[nodiscard]] std::int64_t total() const;
    void scroll(int rows);
    // scrollbar-drag (ui/scroll_bar.hpp): the list's bar in window pixels.
    [[nodiscard]] ui::ScrollBar scroll_bar() const;
    void scroll_to(int first_row);

    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] Pick pick(float mx, float my) const;
    [[nodiscard]] std::optional<std::array<float, 2>> row_centre(int row) const;
    // shoptip56: the item of the list row under a screen point, for the item
    // tooltip (the whole row, as a bag slot; not the buttons).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float mx, float my) const;
    [[nodiscard]] std::array<float, 2> button_centre(Pick::Part part) const;
    const ro::RasterImage& image(const TextRenderer& text);

private:
    Mode mode_ = Mode::none;
    std::uint32_t npc_ = 0;
    std::vector<Row> rows_;
    std::int64_t zeny_ = 0;
    int scroll_ = 0;
    bool dirty_ = true;
    ro::RasterImage image_;
};
