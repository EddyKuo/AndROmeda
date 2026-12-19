#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <filesystem>
#include <map>
#include <string>

// Quest texts from the client's System/OngoingQuestInfoList_True.lub, as
// tools/datagen/build_quest_db.py writes them (quest_db.tsv next to
// appearance_db.json). roBrowserLegacy reads the same table through
// DB.getQuestInfo (src/DB/DBManager.js).
class QuestDb {
public:
    struct Info {
        std::string title, summary, description;
        std::string base_exp, job_exp, npc;
        int npc_x = 0, npc_y = 0;
    };
    // Returns how many quests were read (0 when the file is missing).
    std::size_t load(const std::filesystem::path& file);
    [[nodiscard]] const Info* find(std::uint32_t id) const;
    [[nodiscard]] std::size_t size() const { return quests_.size(); }

private:
    std::map<std::uint32_t, Info> quests_;
};

// Quest log (Alt+U). Follows roBrowserLegacy src/UI/Components/Quest
// (QuestCommon.js): quests split into active, inactive and timed lists; a
// quest's lock button sends CZ_ACTIVE_QUEST with the other state; the
// selected quest shows its texts, hunting targets and time limit. The look is
// this project's own.
class QuestWindow {
public:
    enum Action { tab = 1, row, toggle, scroll_up, scroll_down };
    ui::Panel panel;
    QuestWindow() { panel.place = {false, 300, 120}; }

    // Rebuilds the image when something it shows changed.
    void refresh(const WindowContext& ctx, const QuestDb& db, std::uint32_t now_s);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    void scroll(int rows);
    void dirty() { drawn_ = ~0u; }
    // The selected quest, for the quest helper (world_info_windows.hpp).
    [[nodiscard]] std::uint32_t selected() const { return selected_; }

private:
    int tab_ = 0; // 0 active, 1 inactive, 2 timed
    std::uint32_t selected_ = 0;
    int scroll_ = 0;
    unsigned drawn_ = ~0u, state_ = 0;
};
