#include "ui/chat_tabs.hpp"

#include "app/preferences.hpp"

#include <algorithm>
#include <sstream>

namespace chat_filter {

std::string_view name(int filter) {
    static constexpr std::array<std::string_view, count> names{
        "公開訊息", "一般聊天", "悄悄話",   "隊伍",       "公會",     "物品",       "裝備穿脫", "異常狀態",
        "隊伍物品", "隊伍狀態", "技能失敗", "隊伍設定",   "裝備損壞", "攻城戰",     "組隊搜尋", "戰鬥",
        "隊伍戰鬥", "經驗值",   "隊伍經驗", "任務",       "戰場",     "代理公會"};
    return filter >= 0 && filter < count ? names[std::size_t(filter)] : std::string_view{};
}

} // namespace chat_filter

namespace {

std::set<int> every_filter() {
    std::set<int> out;
    for (int i = 0; i < chat_filter::count; ++i) out.insert(i);
    return out;
}

} // namespace

ChatTabs::ChatTabs() {
    // ChatBox.js init without saved tabs: the first tab (msg 1291 "Public
    // Log") shows everything but BATTLE, PARTY_BATTLE, EXP and PARTY_EXP; the
    // second (msg 1292 "Battle Log") gets addNewTab's default, every filter.
    using namespace chat_filter;
    auto first = every_filter();
    for (const int f : {battle, party_battle, chat_filter::exp, party_exp}) first.erase(f);
    tabs_.push_back({"一般", std::move(first)});
    tabs_.push_back({"戰鬥", every_filter()});
}

void ChatTabs::select(int tab) {
    if (tab < 0 || tab >= int(tabs_.size()) || tab == active_) return;
    active_ = tab;
    ++version_;
}

void ChatTabs::add(std::string name) {
    // ChatBox.js addNewTab: "New Tab" when no name is given.
    tabs_.push_back({name.empty() ? "新分頁" : std::move(name), every_filter()});
    active_ = int(tabs_.size()) - 1;
    ++version_;
}

void ChatTabs::remove_active() {
    if (tabs_.size() <= 1) return;
    tabs_.erase(tabs_.begin() + active_);
    // removeTab switches to the last tab.
    active_ = int(tabs_.size()) - 1;
    ++version_;
}

void ChatTabs::toggle(int filter) {
    auto& set = tabs_[std::size_t(active_)].filters;
    if (!set.erase(filter)) set.insert(filter);
    ++version_;
}

bool ChatTabs::all_on() const { return current().filters.size() >= std::size_t(chat_filter::count); }

void ChatTabs::toggle_all() {
    tabs_[std::size_t(active_)].filters = all_on() ? std::set<int>{} : every_filter();
    ++version_;
}

void ChatTabs::load(const Preferences& prefs) {
    const int count = prefs.get_int("ChatBox.tabs", 0);
    if (count <= 0) return;
    std::vector<Tab> loaded;
    for (int i = 0; i < count; ++i) {
        const std::string key = "ChatBox.tab." + std::to_string(i) + ".";
        Tab tab;
        tab.name = prefs.get(key + "name").value_or("");
        std::stringstream in(prefs.get(key + "filters").value_or(""));
        std::string id;
        while (std::getline(in, id, ',')) {
            try {
                const int f = std::stoi(id);
                if (f >= 0 && f < chat_filter::count) tab.filters.insert(f);
            } catch (const std::exception&) {
            }
        }
        if (tab.name.empty()) tab.name = "分頁" + std::to_string(i + 1);
        loaded.push_back(std::move(tab));
    }
    tabs_ = std::move(loaded);
    active_ = std::clamp(prefs.get_int("ChatBox.activeTab", 0), 0, int(tabs_.size()) - 1);
    ++version_;
}

void ChatTabs::store(Preferences& prefs) const {
    prefs.erase_prefix("ChatBox.tab.");
    prefs.set("ChatBox.tabs", std::to_string(tabs_.size()));
    for (std::size_t i = 0; i < tabs_.size(); ++i) {
        const std::string key = "ChatBox.tab." + std::to_string(i) + ".";
        prefs.set(key + "name", tabs_[i].name);
        std::string ids;
        for (const int f : tabs_[i].filters) ids += (ids.empty() ? "" : ",") + std::to_string(f);
        prefs.set(key + "filters", ids);
    }
    prefs.set("ChatBox.activeTab", std::to_string(active_));
}
