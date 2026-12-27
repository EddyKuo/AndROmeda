// game_api: whose a thing on the ground is. ZC_ITEM_FALL_ENTRY names no owner, but the server drops loot where
// the monster died: at its cell, or next to it when that is taken (rathena map.cpp map_addflooritem), 500 ms
// after the death (mob.cpp mob_dead, mob_delay_item_drop). ro_server sends the loot first and the death right after
// it (seen live), so both orders count. Pure logic.
#pragma once

#include <algorithm>
#include <cstdint>
#include <cstdlib>
#include <deque>
#include <map>
#include <optional>

namespace client::game_api {

class DropOwners {
public:
    // ours: the character fought the monster and no stranger did. nullopt: nobody can tell.
    void died(int x, int y, std::optional<bool> ours, double now_ms) {
        deaths_.push_back({x, y, ours, now_ms});
        while (deaths_.size() > 64) deaths_.pop_front();
        // Loot that came just before. What an earlier death explains already is not looked at again.
        for (auto& [id, item] : items_) {
            if (!item.explained) explain(item, deaths_.back());
        }
    }
    void item(std::uint32_t id, int x, int y, double now_ms) {
        if (items_.contains(id)) return;
        auto& item = items_[id] = {x, y, now_ms};
        for (const auto& death : deaths_) explain(item, death);
    }
    // One that lay there before we looked is nobody's as far as we know.
    void lying(std::uint32_t id) { items_[id] = {.at_ms = -1e18}; }
    template <class Lying> void keep(const Lying& lying) {
        std::erase_if(items_, [&](const auto& item) { return !lying.contains(item.first); });
    }
    [[nodiscard]] std::optional<bool> ours(std::uint32_t id) const {
        const auto it = items_.find(id);
        return it == items_.end() ? std::nullopt : it->second.ours;
    }
    void clear() { deaths_.clear(), items_.clear(); }

    static constexpr double window_ms = 2000; // either way: the 500 ms, and room for a slow line (inference)
    static constexpr int reach = 2;           // one cell beside it, and one for where the client drew the body (inference)

private:
    struct Death {
        int x, y;
        std::optional<bool> ours;
        double at_ms;
    };
    struct Item {
        int x = 0, y = 0;
        double at_ms = 0;
        std::optional<bool> ours{};
        bool explained = false;
    };
    static void explain(Item& item, const Death& d) {
        if (std::abs(item.at_ms - d.at_ms) > window_ms || std::max(std::abs(d.x - item.x), std::abs(d.y - item.y)) > reach) return;
        // Two deaths side by side that say different things: not told apart.
        item.ours = !item.explained || item.ours == d.ours ? d.ours : std::nullopt;
        item.explained = true;
    }
    std::deque<Death> deaths_;
    std::map<std::uint32_t, Item> items_;
};

} // namespace client::game_api
