#pragma once

#include <array>
#include <set>
#include <string>
#include <string_view>
#include <vector>

class Preferences;

// Chat box tabs and what each tab shows (ui-equip-misc). roBrowserLegacy
// src/UI/Components/ChatBox/ChatBox.js keeps tabs [{id, name}] and
// ChatBoxSettings.tabOption[tab] = the filter IDs (ChatBox.FILTER) the tab
// shows; a line is added to every tab whose list has the line's filter
// (flushMessageBuffer). ChatBoxSettings.js toggles the IDs of the active tab.
namespace chat_filter {
// ChatBox.FILTER (ChatBox.js).
enum : int {
    public_log = 0, public_chat, whisper, party, guild, item, equip, status, party_item, party_status, skill_fail,
    party_setup, equip_damage, woe, party_search, battle, party_battle, exp, party_exp, quest, battlefield, clan,
    count
};
// Button labels of ChatBoxSettings.html (msgstringtable 1291, 1277-1289,
// 1549, 1618-1623, 2365). twRO's msgstringtable reads as U+FFFD for these
// rows (window_data.hpp msg()), so the words are this project's own.
[[nodiscard]] std::string_view name(int filter);
} // namespace chat_filter

class ChatTabs {
public:
    struct Tab {
        std::string name;
        std::set<int> filters;
    };

    ChatTabs();

    [[nodiscard]] const std::vector<Tab>& tabs() const { return tabs_; }
    [[nodiscard]] int active() const { return active_; }
    [[nodiscard]] const Tab& current() const { return tabs_[std::size_t(active_)]; }
    // Whether the active tab shows lines of this filter.
    [[nodiscard]] bool shows(int filter) const { return current().filters.contains(filter); }

    void select(int tab);
    // ChatBox.addNewTab with no settings: every filter on; becomes active.
    void add(std::string name = {});
    // ChatBox.removeTab: the active tab goes (the last one stays).
    void remove_active();
    // ChatBoxSettings onClickOption: one filter of the active tab on / off.
    void toggle(int filter);
    // ChatBoxSettings "all on": every filter, or none when all are on.
    void toggle_all();
    [[nodiscard]] bool all_on() const;

    // Bumped by every change (the chat box redraws, main.cpp saves).
    [[nodiscard]] unsigned version() const { return version_; }

    // "ChatBox.tabs" (count), "ChatBox.tab.N.name", "ChatBox.tab.N.filters"
    // (IDs joined by ','), "ChatBox.activeTab" (roBrowserLegacy keeps tabs,
    // tabOption and activeTab in its 'ChatBox' preferences).
    void load(const Preferences& prefs);
    void store(Preferences& prefs) const;

private:
    std::vector<Tab> tabs_;
    int active_ = 0;
    unsigned version_ = 0;
};
