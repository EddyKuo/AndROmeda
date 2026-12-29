#pragma once

#include "render/text.hpp"
#include "ui/scroll_bar.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <vector>

// What the client knows about its guild (ZC_UPDATE_GDID, ZC_GUILD_INFO,
// ZC_MEMBERMGR_INFO): its name and level, and the members by character ID.
struct GuildState {
    struct Member {
        std::uint32_t account_id = 0, char_id = 0;
        std::string name;
        std::uint16_t job = 0, level = 0;
        bool online = false;
        std::uint32_t position = 0;
    };
    // Positions by ID (ZC_POSITION_ID_NAME_INFO, ZC_POSITION_INFO): title,
    // rights (GUILD_PERM_*) and experience tax in percent.
    struct Position {
        std::string name;
        std::uint32_t mode = 0, pay_rate = 0;
    };
    std::map<std::uint32_t, Position> positions;
    // Guild skills (ZC_GUILD_SKILLINFO): points left and each skill, with the
    // display name filled in from the skill table.
    struct Skill {
        std::uint16_t id = 0, level = 0, max_level = 0;
        bool upgradable = false;
        std::string name;
        std::uint32_t inf = 0; // ZC_GUILD_SKILLINFO target type; 0 passive
    };
    // Allied (relation 0) and enemy (1) guilds (ZC_MYGUILD_BASIC_INFO).
    struct Relation {
        std::uint32_t relation = 0, guild_id = 0;
        std::string name;
    };
    std::vector<Relation> relations;
    std::uint32_t emblem = 0; // emblem version (ZC_UPDATE_GDID, ZC_CHANGE_GUILD)
    std::uint16_t skill_points = 0;
    std::vector<Skill> skills;
    std::uint32_t id = 0;
    std::string name, master;
    bool is_master = false;
    std::uint32_t level = 0, members_now = 0, members_max = 0, exp = 0, max_exp = 0;
    std::string notice_subject, notice;
    std::map<std::uint32_t, Member> members;
    unsigned version = 0;
};

// An active guild skill the guild has learned (GD_BATTLEORDER,
// GD_REGENERATION, GD_RESTORE, GD_EMERGENCYCALL), as the original client
// uses it from the guild window's skill tab or the hotkey bar: level and
// target type; nullopt for a passive skill, level 0 or one not in the list.
// (roBrowserLegacy UI/Components/Guild/Guild.js useSkillID: no level or no
// type does nothing; read for behaviour only.)
struct GuildSkillUse {
    std::uint16_t level = 0;
    std::uint32_t inf = 0;
};
[[nodiscard]] inline std::optional<GuildSkillUse> guild_skill_use(const GuildState& guild, std::uint16_t id) {
    for (const auto& skill : guild.skills) {
        if (skill.id != id) continue;
        if (!skill.level || !skill.inf) return std::nullopt;
        return GuildSkillUse{skill.level, skill.inf};
    }
    return std::nullopt;
}

// Guild window (Alt+G): name, level and experience, the notice, then one row
// per member, online first, and the guild's skills. Members and skills are one
// list: more than `most_rows` scroll. The look is this project's own.
class GuildWindow {
public:
    static constexpr int most_rows = 16;
    ui::Placement place{false, 500, 330};
    [[nodiscard]] int width() const;
    [[nodiscard]] int height(const GuildState& guild) const;
    [[nodiscard]] bool contains(float mx, float my, const GuildState& guild) const;
    const ro::RasterImage& image(const TextRenderer& text, const GuildState& guild);
    // The guild skill whose "+" is under the mouse, if any.
    [[nodiscard]] std::optional<std::uint16_t> skill_plus_at(float mx, float my, const GuildState& guild) const;
    [[nodiscard]] std::optional<std::array<float, 2>> skill_plus_centre(std::uint16_t id, const GuildState& guild) const;
    // The guild skill whose row (not its "+") is under the mouse: a
    // double-click uses it, a drag puts it on the hotkey bar.
    [[nodiscard]] std::optional<std::uint16_t> skill_row_at(float mx, float my, const GuildState& guild) const;
    // scrollbar-drag (ui/scroll_bar.hpp): the bar in window pixels, and the wheel.
    [[nodiscard]] ui::ScrollBar scroll_bar(const GuildState& guild) const;
    void scroll_to(int first) { scroll_ = first, drawn_ = ~0u; }
    void scroll(int lines, const GuildState& guild) { scroll_to(scroll_bar(guild).first - lines); }

private:
    // The place of the skill in the list whose row is at window y `my`.
    [[nodiscard]] std::optional<std::size_t> skill_at(float my, const GuildState& guild) const;
    int scroll_ = 0;
    ro::RasterImage image_;
    unsigned drawn_ = ~0u;
};
