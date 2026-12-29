#include "windows/quest_window.hpp"

#include "locale/message_texts.hpp"
#include "windows/item_tooltip.hpp" // strip_links

#include <algorithm>
#include <cctype>
#include <ctime>
#include <fstream>
#include <sstream>
#include <vector>

using namespace ui;

namespace {

constexpr int window_w = 400, list_rows = 7, row_h = 24, detail_h = 230;

// "^ff0000red^000000" colour codes (roBrowserLegacy QuestHelperCommon.js
// draws them; this window shows plain text).
std::string strip_colours(const std::string& text) {
    std::string out;
    for (std::size_t i = 0; i < text.size(); ++i) {
        if (text[i] == '^' && i + 6 < text.size() + 0 &&
            std::all_of(text.begin() + std::ptrdiff_t(i) + 1, text.begin() + std::ptrdiff_t(i) + 7,
                        [](char c) { return std::isxdigit(static_cast<unsigned char>(c)) != 0; })) {
            i += 6;
            continue;
        }
        out += text[i];
    }
    return out;
}

std::string unescape(const std::string& text) {
    std::string out;
    for (std::size_t i = 0; i < text.size(); ++i) {
        if (text[i] == '\\' && i + 1 < text.size() && text[i + 1] == 'n') {
            out += '\n';
            ++i;
        } else {
            out += text[i];
        }
    }
    return out;
}

std::string clock_text(std::uint32_t seconds) {
    const std::time_t t = std::time_t(seconds);
    std::tm local{};
#ifdef _WIN32
    localtime_s(&local, &t);
#else
    localtime_r(&t, &local);
#endif
    char buffer[32];
    std::strftime(buffer, sizeof buffer, "%Y-%m-%d %H:%M", &local);
    return buffer;
}

int tab_of(const QuestEntry& quest, std::uint32_t now) {
    // QuestCommon.js: a quest whose end time is still ahead goes to the
    // cooldown list, otherwise active or inactive by its state.
    if (quest.end > 0 && quest.end > now) return 2;
    return quest.active ? 0 : 1;
}

} // namespace

// What twRO left in English in its quests ("The Sign", "# Note_01").
static std::string quest_text(const std::string& text) {
    constexpr std::string_view note = "# Note_", chinese = "# 筆記_";
    auto out = message_texts::in_chinese(text);
    for (auto at = out.find(note); at != std::string::npos; at = out.find(note, at)) out.replace(at, note.size(), chinese);
    return out;
}

std::size_t QuestDb::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return 0;
    std::string line;
    while (std::getline(in, line)) {
        std::vector<std::string> fields;
        std::stringstream split(line);
        std::string field;
        while (std::getline(split, field, '\t')) fields.push_back(field);
        if (fields.size() < 2) continue;
        Info info;
        info.title = quest_text(strip_colours(fields[1]));
        if (fields.size() > 2) info.summary = quest_text(strip_colours(fields[2]));
        if (fields.size() > 3) info.description = quest_text(strip_colours(unescape(fields[3])));
        if (fields.size() > 4) info.base_exp = fields[4];
        if (fields.size() > 5) info.job_exp = fields[5];
        if (fields.size() > 6) info.npc = fields[6];
        try {
            if (fields.size() > 7 && !fields[7].empty()) info.npc_x = std::stoi(fields[7]);
            if (fields.size() > 8 && !fields[8].empty()) info.npc_y = std::stoi(fields[8]);
            quests_[std::uint32_t(std::stoul(fields[0]))] = std::move(info);
        } catch (const std::exception&) {
        }
    }
    return quests_.size();
}

const QuestDb::Info* QuestDb::find(std::uint32_t id) const {
    const auto found = quests_.find(id);
    return found == quests_.end() ? nullptr : &found->second;
}

void QuestWindow::refresh(const WindowContext& ctx, const QuestDb& db, std::uint32_t now_s) {
    const unsigned version = ctx.data ? ctx.data->quest_version : 0;
    const unsigned stamp = version * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;

    std::vector<const QuestEntry*> lists[3];
    if (ctx.data) {
        for (const auto& [id, quest] : ctx.data->quests) lists[tab_of(quest, now_s)].push_back(&quest);
    }
    auto& shown = lists[tab_];
    if (!shown.empty() && std::ranges::none_of(shown, [&](const QuestEntry* q) { return q->id == selected_; })) {
        selected_ = shown.front()->id;
    }
    scroll_ = std::clamp(scroll_, 0, std::max(0, int(shown.size()) - list_rows));

    const int list_top = title_h + 6 + 26;
    const int detail_top = list_top + list_rows * row_h + 6;
    const int h = detail_top + detail_h;
    std::size_t total = 0;
    for (const auto& list : lists) total += list.size();
    auto& out = panel.begin(ctx.text, window_w, h, "任務 " + std::to_string(total), "Alt+U");

    static const char* names[]{"進行中", "暫停", "計時"};
    for (int t = 0; t < 3; ++t) {
        panel.button(ctx.text, pad + t * 92, title_h + 6, 88, 22,
                     std::string(names[t]) + " " + std::to_string(lists[t].size()), tab, t, true, t == tab_);
    }

    fill(out, pad - 2, list_top - 2, window_w - 2 * pad + 4, list_rows * row_h + 4, slot_bg);
    if (shown.empty()) panel.label(ctx.text, pad + 4, list_top + 4, ctx.data ? "沒有任務" : "離線", dim);
    for (int i = 0; i < list_rows && scroll_ + i < int(shown.size()); ++i) {
        const auto* quest = shown[std::size_t(scroll_ + i)];
        const int y = list_top + i * row_h;
        const bool on = quest->id == selected_;
        if (on) fill(out, pad, y + 1, window_w - 2 * pad, row_h - 2, row_on);
        const auto* info = db.find(quest->id);
        const std::string title = info && !info->title.empty() ? info->title : "任務 " + std::to_string(quest->id);
        panel.area(pad, y, window_w - 2 * pad - 70, row_h, row, int(quest->id));
        panel.label(ctx.text, pad + 6, y + 4, title, on ? white : dim);
        // The lock: an active quest can be paused and the other way round.
        if (tab_ != 2) {
            panel.button(ctx.text, window_w - pad - 62, y + 2, 58, row_h - 4, quest->active ? "暫停" : "啟用", toggle,
                         int(quest->id));
        }
    }
    if (int(shown.size()) > list_rows) {
        panel.button(ctx.text, window_w - pad - 62 - 24, list_top + 2, 20, 20, "▲", scroll_up, 0, scroll_ > 0);
        panel.button(ctx.text, window_w - pad - 62 - 24, list_top + list_rows * row_h - 22, 20, 20, "▼", scroll_down, 0,
                     scroll_ + list_rows < int(shown.size()));
    }

    // Details of the selected quest.
    const QuestEntry* quest = nullptr;
    for (const auto* q : shown) {
        if (q->id == selected_) quest = q;
    }
    int y = detail_top + 2;
    const int bottom = h - 6;
    const auto line = [&](const std::string& text, ro::Rgba color) {
        if (y + 16 > bottom) return;
        panel.label(ctx.text, pad, y, text, color);
        y += 17;
    };
    if (quest) {
        const auto* info = db.find(quest->id);
        line(info && !info->title.empty() ? info->title : "任務 " + std::to_string(quest->id), gold);
        // <NAVI>[name]<INFO>map,x,y</INFO></NAVI> and the like: the name alone (the quest helper has the link).
        if (info && !info->summary.empty()) {
            for (const auto& l : Panel::wrap(ctx.text, item_tooltip::strip_links(info->summary), window_w - 2 * pad)) line(l, white);
        }
        for (const auto& o : quest->objectives) {
            std::string target = o.mob_name.empty() ? "目標" : o.mob_name;
            if (o.min_level || o.max_level) {
                target += "（Lv " + std::to_string(o.min_level) + "~" + std::to_string(o.max_level) + "）";
            }
            line("・" + target + "  " + std::to_string(o.count) + " / " + std::to_string(o.total),
                 o.total && o.count >= o.total ? good : white);
        }
        if (quest->end) line("期限 " + clock_text(quest->end), warn);
        if (info && (!info->base_exp.empty() || !info->job_exp.empty())) {
            line("獎勵 Base " + (info->base_exp.empty() ? "0" : info->base_exp) + " / Job " +
                     (info->job_exp.empty() ? "0" : info->job_exp),
                 dim);
        }
        if (info && !info->description.empty()) {
            for (const auto& l : Panel::wrap(ctx.text, item_tooltip::strip_links(info->description), window_w - 2 * pad)) line(l, dim);
        }
        if (!info) line("（沒有這個任務的說明）", dim);
    }
}

void QuestWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    switch (hot.action) {
    case tab:
        tab_ = hot.arg;
        scroll_ = 0;
        break;
    case row: selected_ = std::uint32_t(hot.arg); break;
    case toggle:
        if (ctx.data) {
            const auto found = ctx.data->quests.find(std::uint32_t(hot.arg));
            if (found != ctx.data->quests.end()) ctx.data->quest_set_active(found->first, !found->second.active);
        }
        break;
    case scroll_up: scroll(1); break;
    case scroll_down: scroll(-1); break;
    default: break;
    }
    ++state_;
}

void QuestWindow::scroll(int rows) {
    scroll_ = std::max(0, scroll_ - rows);
    ++state_;
}
