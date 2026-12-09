#include "windows/achievement_window.hpp"

#include "windows/world_info_data.hpp"

#include <algorithm>
#include <ctime>
#include <vector>

using namespace ui;

namespace {

constexpr int window_w = 640, window_h = 500, side_w = 140, list_rows = 8, row_h = 24;

struct Category {
    const char* name;
    std::vector<const char*> minors;
};
// Achievement.js MAJOR_CATEGORIES: msgstringtable 2656..2678 (iRO wording
// in openkore/tables/iRO/msgstringtable.txt: Overview, Basic (Character,
// Actions, Etc.), Adventure (Rune Midgards, Schwartzvald, Arunafeltz, New
// World, Localized Map, Dungeon), Battle (PvP, Training), Quest (Episode,
// Basic), Memorial Dungeon (Midgard, New World, Etc.), Great Achievement).
// twRO's msgstringtable has those lines as U+FFFD, so the names are this
// client's translation.
const std::vector<Category>& categories() {
    static const std::vector<Category> list{
        {"總覽", {}},
        {"基本", {"角色", "動作", "其他"}},
        {"冒險", {"盧恩-米德加茲", "修發爾茲", "阿盧納貝茲", "新世界", "地方地圖", "地下城"}},
        {"戰鬥", {"PvP", "修練"}},
        {"任務", {"章節", "基本"}},
        {"記憶迷宮", {"米德加爾特", "新世界", "其他"}},
        {"偉大成就", {}},
    };
    return list;
}

std::string date(std::uint32_t seconds) { // not "unix": a predefined macro with GCC on Linux
    if (!seconds) return {};
    const std::time_t t = std::time_t(seconds);
    std::tm tm{};
#if defined(_WIN32)
    localtime_s(&tm, &t);
#else
    localtime_r(&t, &tm);
#endif
    char buffer[32];
    std::strftime(buffer, sizeof buffer, "%Y/%m/%d", &tm);
    return buffer;
}

} // namespace

void AchievementWindow::scroll(int rows) {
    scroll_ = std::max(0, scroll_ + rows);
    ++state_;
}

void AchievementWindow::on_hot(const ui::Hot& hot, const WindowContext& ctx, const WorldInfoDb&) {
    switch (hot.action) {
    case major:
        major_ = hot.arg, minor_ = -1, selected_ = 0, scroll_ = 0;
        break;
    case minor:
        minor_ = hot.arg, selected_ = 0, scroll_ = 0;
        break;
    case filter:
        // Achievement.js: clicking the active filter turns it off ("all").
        filter_ = filter_ == hot.arg ? 0 : hot.arg;
        scroll_ = 0;
        break;
    case row: selected_ = std::uint32_t(hot.arg); break;
    case claim:
        if (ctx.world) ctx.world->request_reward(std::uint32_t(hot.arg));
        break;
    case scroll_up: scroll_ = std::max(0, scroll_ - list_rows); break;
    case scroll_down: scroll_ += list_rows; break;
    default: break;
    }
    ++state_;
}

void AchievementWindow::refresh(const WindowContext& ctx, const WorldInfoDb& db, std::uint32_t) {
    const unsigned version = ctx.world ? ctx.world->ach_version : 0;
    const unsigned stamp = version * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    static const std::map<std::uint32_t, AchievementState> none;
    const auto& states = ctx.world ? ctx.world->achievements : none;
    const auto state_of = [&](std::uint32_t id) -> const AchievementState* {
        const auto found = states.find(id);
        return found == states.end() ? nullptr : &found->second;
    };

    auto& out = panel.begin(ctx.text, window_w, window_h, "成就", "Alt+K");
    int y = title_h + 6;
    if (!ctx.world) {
        panel.label(ctx.text, pad, y, "離線", dim);
        return;
    }
    // Header: rank, points, the bar to the next rank (updateHeaderAndView).
    const auto& w = *ctx.world;
    panel.label(ctx.text, pad, y, "成就等級 " + std::to_string(w.ach_level), gold, 15);
    panel.label(ctx.text, pad + 130, y + 2, "總點數 " + std::to_string(w.ach_points), white);
    bar(out, pad + 260, y + 4, 240, 12, w.ach_next ? double(w.ach_exp) / w.ach_next : 0, exp_fill);
    panel.label(ctx.text, pad + 510, y + 2, std::to_string(w.ach_exp) + "/" + std::to_string(w.ach_next), dim, 12);
    y += 28;

    // Sidebar.
    int sy = y;
    const auto& cats = categories();
    for (int m = 0; m < int(cats.size()); ++m) {
        panel.button(ctx.text, pad, sy, side_w, 22, cats[std::size_t(m)].name, major, m, true, m == major_);
        sy += 25;
        if (m != major_) continue;
        for (int n = 0; n < int(cats[std::size_t(m)].minors.size()); ++n) {
            panel.button(ctx.text, pad + 14, sy, side_w - 14, 20, cats[std::size_t(m)].minors[std::size_t(n)], minor,
                         n, true, n == minor_);
            sy += 23;
        }
    }

    const int rx = pad + side_w + 10, rw = window_w - rx - pad;
    if (major_ == 0) {
        // renderOverview: every category's completed / total, then the two
        // most recently completed.
        std::vector<int> total(cats.size()), done(cats.size());
        int all = 0, all_done = 0;
        for (const auto& [id, info] : db.achievements) {
            const auto* s = state_of(id);
            const bool complete = s && s->completed;
            ++all, all_done += complete;
            if (info.major > 0 && info.major < int(cats.size())) {
                ++total[std::size_t(info.major)];
                done[std::size_t(info.major)] += complete;
            }
        }
        const auto gauge = [&](const std::string& name, int d, int t, ro::Rgba color) {
            panel.label(ctx.text, rx, y, name, white);
            bar(out, rx + 110, y + 3, rw - 190, 12, t ? double(d) / t : 0, color);
            panel.label_right(ctx.text, rx + rw, y, std::to_string(d) + "/" + std::to_string(t), dim, 12);
            y += 24;
        };
        gauge("達成的成就", all_done, all, gold); // msg 2646
        for (std::size_t m = 1; m < cats.size(); ++m) gauge(cats[m].name, done[m], total[m], hp_fill);
        y += 8;
        panel.label(ctx.text, rx, y, "最近達成的成就", gold); // msg 2651
        y += 22;
        std::vector<const AchievementState*> recent;
        for (const auto& [id, s] : states) {
            if (s.completed) recent.push_back(&s);
        }
        std::ranges::sort(recent, [](const auto* a, const auto* b) { return a->completed_at > b->completed_at; });
        if (recent.empty()) panel.label(ctx.text, rx + 8, y, "還沒有達成的成就", dim);
        for (std::size_t i = 0; i < recent.size() && i < 2; ++i) {
            const auto found = db.achievements.find(recent[i]->id);
            const auto title = found != db.achievements.end() ? found->second.title : "成就 " + std::to_string(recent[i]->id);
            fill(out, rx, y, rw, 40, slot_bg);
            panel.label(ctx.text, rx + 8, y + 4, title, white);
            panel.label(ctx.text, rx + 8, y + 22, date(recent[i]->completed_at), dim, 12);
            if (found != db.achievements.end()) {
                panel.label_right(ctx.text, rx + rw - 8, y + 4, std::to_string(found->second.score) + " 點", gold, 12);
            }
            y += 46;
        }
        return;
    }

    // renderList: the category's achievements from the client table.
    struct Row {
        const WorldInfoDb::Achievement* info;
        const AchievementState* state;
    };
    std::vector<Row> rows;
    int done = 0;
    for (const auto& [id, info] : db.achievements) {
        if (info.major != major_ || (minor_ >= 0 && info.minor != minor_)) continue;
        rows.push_back({&info, state_of(id)});
        done += rows.back().state && rows.back().state->completed;
    }
    const auto complete = [](const Row& r) { return r.state && r.state->completed; };
    std::ranges::stable_sort(rows, [&](const Row& a, const Row& b) {
        if (filter_ != 0 && complete(a) != complete(b)) return filter_ == 1 ? complete(a) : complete(b);
        return a.info->id < b.info->id;
    });
    const std::string cat = minor_ >= 0 ? cats[std::size_t(major_)].minors[std::size_t(minor_)] : cats[std::size_t(major_)].name;
    panel.label(ctx.text, rx, y, cat + " (" + std::to_string(done) + "/" + std::to_string(rows.size()) + ")", white);
    bar(out, rx + 150, y + 3, 100, 12, rows.empty() ? 0 : double(done) / double(rows.size()), hp_fill);
    static const char* filters[]{"", "已完成優先", "未完成優先"};
    panel.button(ctx.text, rx + rw - 196, y - 2, 96, 20, filters[1], filter, 1, true, filter_ == 1);
    panel.button(ctx.text, rx + rw - 96, y - 2, 96, 20, filters[2], filter, 2, true, filter_ == 2);
    y += 24;
    if (!selected_ && !rows.empty()) selected_ = rows.front().info->id;
    scroll_ = std::clamp(scroll_, 0, std::max(0, int(rows.size()) - list_rows));
    fill(out, rx - 2, y - 2, rw + 4, list_rows * row_h + 4, slot_bg);
    for (int i = 0; i < list_rows && scroll_ + i < int(rows.size()); ++i) {
        const auto& r = rows[std::size_t(scroll_ + i)];
        const int ry = y + i * row_h;
        const bool on = r.info->id == selected_;
        if (on) fill(out, rx, ry + 1, rw - 26, row_h - 2, row_on);
        else if (complete(r))
            fill(out, rx, ry + 1, rw - 26, row_h - 2, ro::Rgba{58, 70, 62, 255});
        panel.area(rx, ry, rw - 26, row_h, row, int(r.info->id));
        panel.label(ctx.text, rx + 6, ry + 5, r.info->title, complete(r) ? white : dim, 12);
        std::string status = complete(r) ? date(r.state->completed_at) : "未完成";
        const bool has_reward = r.info->reward_item || r.info->reward_buff || r.info->reward_title;
        if (complete(r) && has_reward) status += r.state->rewarded ? "  已領取" : "  可領取";
        panel.label_right(ctx.text, rx + rw - 32, ry + 5, std::to_string(r.info->score) + " 點  " + status,
                          complete(r) && has_reward && !r.state->rewarded ? gold : dim, 12);
    }
    if (int(rows.size()) > list_rows) {
        panel.button(ctx.text, rx + rw - 22, y + 2, 20, 20, "▲", scroll_up, 0, scroll_ > 0);
        panel.button(ctx.text, rx + rw - 22, y + list_rows * row_h - 22, 20, 20, "▼", scroll_down, 0,
                     scroll_ + list_rows < int(rows.size()));
    }
    y += list_rows * row_h + 10;

    // The selected achievement (Achievement.js renderDetail).
    const auto found = db.achievements.find(selected_);
    if (found == db.achievements.end()) return;
    const auto& info = found->second;
    const auto* s = state_of(selected_);
    const int bottom = window_h - pad;
    const auto line = [&](const std::string& text, ro::Rgba color, float size = 12) {
        for (const auto& l : Panel::wrap(ctx.text, text, rw - 8, size)) {
            if (y + 16 > bottom - 26) return;
            panel.label(ctx.text, rx + 4, y, l, color, size);
            y += 16;
        }
    };
    line(info.title, gold, 14);
    y += 2;
    line(info.summary, white);
    if (info.details != info.summary) line(info.details, dim);
    for (std::size_t i = 0; i < info.objectives.size(); ++i) {
        const auto& o = info.objectives[i];
        std::string text = "・" + o.text;
        // resource[n].count: the target of counter n (clif sends count1..10;
        // review client#28: a table entry with more objectives shows 0 there).
        const std::uint32_t done = s && i < s->counts.size() ? s->counts[i] : 0;
        if (o.count > 0) text += "  " + std::to_string(done) + "/" + std::to_string(o.count);
        line(text, s && s->completed ? good : dim);
    }
    std::string reward;
    if (info.reward_item) reward += ctx.name(info.reward_item);
    if (info.reward_buff) reward += std::string(reward.empty() ? "" : "、") + "增益 #" + std::to_string(info.reward_buff);
    if (info.reward_title) reward += std::string(reward.empty() ? "" : "、") + "稱號 #" + std::to_string(info.reward_title);
    if (!reward.empty()) line("獎勵：" + reward, white);
    // Achievement.js: the claim button only for a completed, unclaimed reward.
    const bool can_claim = !reward.empty() && s && s->completed && !s->rewarded;
    panel.button(ctx.text, rx + rw - 100, bottom - 24, 100, 22, s && s->rewarded ? "已領取" : "領取獎勵", claim,
                 int(selected_), can_claim);
}
