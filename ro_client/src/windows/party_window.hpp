#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <map>
#include <string>
#include <vector>

// What the client knows about its party: the name and the members by
// account ID, with HP when the server has sent it (ZC_NOTIFY_HP_TO_GROUPM).
struct PartyState {
    struct Member {
        ro::protocol::PartyMember info;
        std::int32_t hp = 0, max_hp = 0;
        bool dead = false; // ZC_GROUP_ISALIVE (social_data.cpp)
    };
    std::string name;
    std::map<std::uint32_t, Member> members;
    unsigned version = 0;

    [[nodiscard]] bool joined() const { return !name.empty(); }
};

// Party window (Alt+Z): the party name, then one row per member with a
// leader mark, name, level and job, map, and an HP bar. Offline members are
// dimmed. The look is this project's own.
class PartyWindow {
public:
    ui::Placement place{false, 8, 330};
    [[nodiscard]] int width() const;
    [[nodiscard]] int height(const PartyState& party) const;
    [[nodiscard]] bool contains(float mx, float my, const PartyState& party) const;
    const ro::RasterImage& image(const TextRenderer& text, const PartyState& party);
    // social: the member row under a screen point (account ID), for the
    // right-click menu; 0 on the window but not on a row.
    [[nodiscard]] std::uint32_t member_at(float mx, float my, const PartyState& party) const;

private:
    ro::RasterImage image_;
    unsigned drawn_ = ~0u;
};
