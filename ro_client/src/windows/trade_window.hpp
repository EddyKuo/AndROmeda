#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <string>
#include <vector>

// Trade window: what the partner offers on the left, what the hero offers on
// the right, each with zeny and an "OK" mark once that side has locked in.
// Buttons: zeny, OK (lock), trade (both locked), cancel. Items are added by
// double-clicking them in the bag. The look is this project's own.
class TradeWindow {
public:
    struct Entry {
        std::string name;
        const ro::TextureImage* icon = nullptr;
        std::uint32_t amount = 0;
        ro::protocol::InventoryItem item; // for its hover box and information
    };
    struct Side {
        std::vector<Entry> items;
        std::uint32_t zeny = 0;
        bool locked = false;
    };
    enum class Part { none, title, zeny, lock, commit, cancel };

    ui::Placement place{false, 300, 160};
    std::string partner;
    Side theirs, mine;
    bool committed = false;

    void open(std::string partner_name);
    void close() { place.visible = false; }
    void changed() { dirty_ = true; }
    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] bool contains(float mx, float my) const;
    [[nodiscard]] Part pick(float mx, float my) const;
    // The offered item (either side) under a screen point; Trade.js shows its
    // name on hover and its ItemInfo on a right click.
    [[nodiscard]] const Entry* item_at(float mx, float my) const;
    [[nodiscard]] std::array<float, 2> button_centre(Part part) const;
    [[nodiscard]] bool enabled(Part part) const;
    const ro::RasterImage& image(const TextRenderer& text);

private:
    bool dirty_ = true;
    ro::RasterImage image_;
};
