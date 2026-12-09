#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <cstdint>
#include <map>
#include <string>

// The friends list by character ID (ZC_FRIENDS_LIST, ZC_FRIENDS_STATE).
struct FriendsState {
    struct Friend {
        std::uint32_t account_id = 0, char_id = 0;
        std::string name;
        bool online = false;
    };
    std::map<std::uint32_t, Friend> friends;
    unsigned version = 0;
};

// Friends window (Alt+H): one row per friend, online ones first. The look is
// this project's own.
class FriendWindow {
public:
    ui::Placement place{false, 280, 330};
    [[nodiscard]] int width() const;
    [[nodiscard]] int height(const FriendsState& state) const;
    [[nodiscard]] bool contains(float mx, float my, const FriendsState& state) const;
    const ro::RasterImage& image(const TextRenderer& text, const FriendsState& state);

private:
    ro::RasterImage image_;
    unsigned drawn_ = ~0u;
};
