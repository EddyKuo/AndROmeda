#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/world_info_db.hpp"

#include <cstdint>
#include <string>

// Achievements (Alt+K), after roBrowserLegacy
// src/UI/Components/Achievement/Achievement.js: the achievement level, total
// points and the bar to the next level; categories (major / minor, the
// msgstringtable 2656..2678 names) on the left; the overview (completed per
// category and the two most recent) or the category list, sorted by the
// completed / not completed filter; the selected achievement's texts,
// objectives, reward and the claim button (CZ_REQ_ACH_REWARD). The texts
// come from System/achievement_list.lub (world_info.tsv). The look is this
// project's own.
class AchievementWindow {
public:
    enum Action { major = 1, minor, filter, row, claim, scroll_up, scroll_down };
    ui::Panel panel;
    AchievementWindow() { panel.place = {false, 160, 80}; }

    void refresh(const WindowContext& ctx, const WorldInfoDb& db, std::uint32_t now_s);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx, const WorldInfoDb& db);
    void scroll(int rows);
    void dirty() { drawn_ = ~0u; }

private:
    int major_ = 0, minor_ = -1;
    int filter_ = 1; // 0 all (by ID), 1 completed first, 2 not completed first (Achievement.js currentFilter)
    std::uint32_t selected_ = 0;
    int scroll_ = 0;
    unsigned drawn_ = ~0u, state_ = 0;
};
