#include "windows/status_window.hpp"

#include "locale/job_titles.hpp"
#include "windows/trait_panel.hpp"

#include <algorithm>
#include <array>
#include <cstdio>

using namespace ro::protocol;
using namespace ui;

void CharacterSheet::set(std::uint16_t id, std::int64_t value) {
    const auto [it, added] = params.try_emplace(id, value);
    if (added || it->second != value) {
        it->second = value;
        ++version;
    }
}

void CharacterSheet::set_bonus(std::uint16_t id, std::int32_t value) {
    const auto [it, added] = bonus.try_emplace(id, value);
    if (added || it->second != value) {
        it->second = value;
        ++version;
    }
}

void CharacterSheet::apply(const StatusSummary& s) {
    set(sp_status_point, s.points);
    for (std::uint16_t i = 0; i < 6; ++i) {
        // Values over 255 arrive later as ZC_COUPLESTATUS; keep those.
        if (s.stats[i] < 255 || get(std::uint16_t(sp_str + i)) < 255) set(std::uint16_t(sp_str + i), s.stats[i]);
        set(std::uint16_t(sp_ustr + i), s.costs[i]);
    }
    // rathena clif_initialstatus: attPower = SP_ATK1, refiningPower = SP_ATK2,
    // max_mattPower = SP_MATK1, min_mattPower = SP_MATK2, and so on.
    set(sp_atk1, s.atk), set(sp_atk2, s.atk_bonus), set(sp_matk1, s.matk_max), set(sp_matk2, s.matk_min);
    set(sp_def1, s.def), set(sp_def2, s.def_bonus), set(sp_mdef1, s.mdef), set(sp_mdef2, s.mdef_bonus);
    set(sp_hit, s.hit), set(sp_flee1, s.flee), set(sp_flee2, s.flee_bonus), set(sp_critical, s.critical);
    set(sp_aspd, s.aspd);
}

std::string job_name(std::uint16_t job) {
    // IDs from rathena/src/common/mmo.hpp enum e_job.
    static const std::map<std::uint16_t, const char*> names{
        {0, "初心者"},     {1, "劍士"},       {2, "魔法師"},     {3, "弓箭手"},     {4, "服事"},
        {5, "商人"},       {6, "盜賊"},       {7, "騎士"},       {8, "祭司"},       {9, "巫師"},
        {10, "鐵匠"},      {11, "獵人"},      {12, "刺客"},      {13, "騎士"},      {14, "十字軍"},
        {15, "武僧"},      {16, "賢者"},      {17, "流氓"},      {18, "鍊金術師"},  {19, "詩人"},
        {20, "舞孃"},      {21, "十字軍"},    {23, "超級初學者"}, {24, "槍手"},      {25, "忍者"},
        {4001, "進階初心者"}, {4002, "進階劍士"}, {4003, "進階魔法師"}, {4004, "進階弓箭手"},
        {4005, "進階服事"}, {4006, "進階商人"}, {4007, "進階盜賊"},
        {4218, "召喚師"}, // JOB_SUMMONER (Doram); twRO msgstringtable 3019
    };
    const auto found = names.find(job);
    if (found != names.end()) return found->second;
    // mechanics: every other job (job_titles.hpp).
    if (const char* chinese = job_titles::chinese(job)) return chinese;
    if (const auto* title = job_titles::title(job)) return *title;
    return "Job " + std::to_string(job);
}

namespace {

std::string with_commas(std::int64_t value) {
    auto digits = std::to_string(value < 0 ? -value : value);
    for (int at = int(digits.size()) - 3; at > 0; at -= 3) digits.insert(std::size_t(at), ",");
    return value < 0 ? "-" + digits : digits;
}

std::string percent(std::int64_t value, std::int64_t next) {
    if (next <= 0) return "-";
    // rathena sends 999999999 as the next-level amount at a job's top level
    // (Novice job level 10 in the local test); treated as "MAX" (inference).
    if (next >= 999999999) return "MAX";
    char buffer[32];
    std::snprintf(buffer, sizeof buffer, "%.1f%%", 100.0 * double(value) / double(next));
    return buffer;
}

std::string plus(std::int64_t value) { return value < 0 ? "- " + std::to_string(-value) : "+ " + std::to_string(value); }

constexpr int info_w = 240, info_h = 118;
constexpr int info_small_h = title_h + 4 + 3 * 16 + 4; // hotkeys: the reduced box
constexpr int status_w = 330, row_h = 22, status_rows = 6;
constexpr int status_top = title_h + 8;
constexpr int status_h = status_top + status_rows * row_h + 34;
constexpr int plus_x = 118, plus_size = 16;

constexpr std::array<const char*, 6> stat_names{"STR", "AGI", "VIT", "INT", "DEX", "LUK"};

} // namespace

int BasicInfo::width() const { return info_w; }
int BasicInfo::height() const { return small ? info_small_h : info_h; }

const ro::RasterImage& BasicInfo::image(const TextRenderer& text, const CharacterSheet& sheet) {
    if (drawn_ == sheet.version && drawn_small_ == small && image_.image.width && !ui::stale(image_.image)) {
        return image_;
    }
    drawn_ = sheet.version;
    drawn_small_ = small;
    if (small) {
        // hotkeys: BasicInfoV5.html .small, line1 the name, line2
        // "Lv.<base> / <job> / Lv.<job>", line3 "HP. a / b | Exp. <base %>",
        // line4 "SP. a / b" (the AP part only with AP, not shown here).
        image_ = window(text, info_w, info_small_h, sheet.name, {});
        auto& out = image_.image;
        int y = title_h + 4;
        const auto line = [&](const std::string& value, ro::Rgba color) {
            text_left(out, text.render(value, 12, color), pad, y + 13);
            y += 16;
        };
        line("Lv." + std::to_string(sheet.get(sp_base_level)) + " / " + job_name(std::uint16_t(sheet.job)) + " / Lv." +
                 std::to_string(sheet.get(sp_job_level)),
             white);
        line("HP. " + std::to_string(sheet.get(sp_hp)) + " / " + std::to_string(sheet.get(sp_max_hp)) + "  | Exp. " +
                 percent(sheet.get(sp_base_exp), sheet.get(sp_next_base_exp)),
             white);
        line("SP. " + std::to_string(sheet.get(sp_sp)) + " / " + std::to_string(sheet.get(sp_max_sp)), white);
        return image_;
    }
    image_ = window(text, info_w, info_h, sheet.name, job_name(std::uint16_t(sheet.job)));
    auto& out = image_.image;
    int y = title_h + 6;
    const auto row = [&](const std::string& label, std::int64_t value, std::int64_t max, ro::Rgba color,
                         const std::string& right) {
        text_left(out, text.render(label, 12, white), pad, y + 12);
        bar(out, 78, y + 2, info_w - 78 - pad, 11, max > 0 ? double(value) / double(max) : 0, color);
        text_right(out, text.render(right, 11, white), info_w - pad - 4, y + 12);
        y += 17;
    };
    row("Base Lv " + std::to_string(sheet.get(sp_base_level)), sheet.get(sp_base_exp), sheet.get(sp_next_base_exp),
        exp_fill, percent(sheet.get(sp_base_exp), sheet.get(sp_next_base_exp)));
    row("Job Lv " + std::to_string(sheet.get(sp_job_level)), sheet.get(sp_job_exp), sheet.get(sp_next_job_exp),
        exp_fill, percent(sheet.get(sp_job_exp), sheet.get(sp_next_job_exp)));
    row("HP", sheet.get(sp_hp), sheet.get(sp_max_hp), hp_fill,
        std::to_string(sheet.get(sp_hp)) + " / " + std::to_string(sheet.get(sp_max_hp)));
    row("SP", sheet.get(sp_sp), sheet.get(sp_max_sp), sp_fill,
        std::to_string(sheet.get(sp_sp)) + " / " + std::to_string(sheet.get(sp_max_sp)));
    const auto weight = sheet.get(sp_weight), max_weight = sheet.get(sp_max_weight);
    text_left(out, text.render("Zeny " + with_commas(sheet.get(sp_zeny)), 12, gold), pad, y + 13);
    text_right(out,
               text.render("重量 " + std::to_string(weight / 10) + " / " + std::to_string(max_weight / 10), 12,
                           max_weight > 0 && weight * 2 >= max_weight ? gold : dim),
               info_w - pad, y + 13);
    return image_;
}

int StatusWindow::width() const { return status_w; }
int StatusWindow::height() const { return status_h + traits_h_; }

bool StatusWindow::contains(float mx, float my) const {
    return place.visible && mx >= place.x && my >= place.y && mx < place.x + status_w && my < place.y + height();
}

std::array<float, 2> StatusWindow::plus_centre(std::uint16_t id) const {
    if (trait_panel::is_trait(id)) {
        const auto at = trait_panel::plus_centre(id, status_h);
        return {place.x + at[0], place.y + at[1]};
    }
    const int i = id - sp_str;
    return {place.x + plus_x + plus_size / 2.f, place.y + status_top + i * row_h + 2 + plus_size / 2.f};
}

std::optional<std::uint16_t> StatusWindow::plus_at(float mx, float my, const CharacterSheet& sheet) const {
    if (!contains(mx, my)) return std::nullopt;
    const int lx = int(mx - place.x), ly = int(my - place.y);
    // mechanics: the trait panel under the stats (trait_panel.hpp).
    if (ly >= status_h) return trait_panel::plus_at(lx, ly, status_h, sheet);
    if (lx < plus_x || lx >= plus_x + plus_size || ly < status_top) return std::nullopt;
    const int i = (ly - status_top) / row_h;
    if (i >= status_rows || (ly - status_top) % row_h < 2 || (ly - status_top) % row_h >= 2 + plus_size) {
        return std::nullopt;
    }
    const auto cost = sheet.get(std::uint16_t(sp_ustr + i));
    if (cost <= 0 || cost > sheet.get(sp_status_point)) return std::nullopt;
    return std::uint16_t(sp_str + i);
}

const ro::RasterImage& StatusWindow::image(const TextRenderer& text, const CharacterSheet& sheet) {
    if (drawn_ == sheet.version && image_.image.width && !ui::stale(image_.image)) return image_;
    drawn_ = sheet.version;
    traits_h_ = trait_panel::height(sheet);
    image_ = window(text, status_w, status_h + traits_h_, "能力值", "Alt+A");
    auto& out = image_.image;
    const auto points = sheet.get(sp_status_point);
    for (int i = 0; i < status_rows; ++i) {
        const auto id = std::uint16_t(sp_str + i);
        const int y = status_top + i * row_h;
        text_left(out, text.render(stat_names[std::size_t(i)], 13, white), pad, y + 15);
        const auto bonus = sheet.bonus.contains(id) ? sheet.bonus.at(id) : 0;
        text_left(out, text.render(std::to_string(sheet.get(id)), 13, white), 44, y + 15);
        if (bonus) text_left(out, text.render(plus(bonus), 12, gold), 72, y + 15);
        const auto cost = sheet.get(std::uint16_t(sp_ustr + i));
        const bool can = cost > 0 && cost <= points;
        fill(out, plus_x, y + 2, plus_size, plus_size, can ? button : tab_off);
        frame(out, plus_x, y + 2, plus_size, plus_size, slot_edge);
        text_at(out, text.render("+", 13, can ? white : dim), plus_x + plus_size / 2, y + 16);
        text_left(out, text.render(std::to_string(cost), 11, dim), plus_x + plus_size + 6, y + 15);
    }
    // Derived values, right column. Renewal shows "base + equipment" for
    // ATK, MATK, DEF and MDEF; ASPD as roBrowserLegacy WinStatsCommon.js does
    // (200 - amotion / 10).
    const auto pair = [&](std::uint16_t a, std::uint16_t b) {
        return std::to_string(sheet.get(a)) + " " + plus(sheet.get(b));
    };
    const std::array<std::pair<const char*, std::string>, 8> derived{{
        {"ATK", pair(sp_atk1, sp_atk2)},
        {"MATK", std::to_string(sheet.get(sp_matk2)) + " " + plus(sheet.get(sp_matk1))},
        {"DEF", pair(sp_def1, sp_def2)},
        {"MDEF", pair(sp_mdef1, sp_mdef2)},
        {"HIT", std::to_string(sheet.get(sp_hit))},
        {"FLEE", pair(sp_flee1, sp_flee2)},
        {"CRIT", std::to_string(sheet.get(sp_critical))},
        {"ASPD", std::to_string(std::max<std::int64_t>(0, 200 - sheet.get(sp_aspd) / 10))},
    }};
    const int dx = 176, line = (status_rows * row_h) / 8;
    fill(out, dx - 10, status_top, 1, status_rows * row_h, slot_edge);
    for (std::size_t i = 0; i < derived.size(); ++i) {
        const int y = status_top + int(i) * line;
        text_left(out, text.render(derived[i].first, 12, dim), dx, y + 13);
        text_right(out, text.render(derived[i].second, 12, white), status_w - pad, y + 13);
    }
    const int foot = status_top + status_rows * row_h + 8;
    fill(out, pad, foot - 4, status_w - 2 * pad, 1, slot_edge);
    text_left(out, text.render("剩餘點數", 13, dim), pad, foot + 18);
    text_left(out, text.render(std::to_string(points), 14, points > 0 ? gold : white), 78, foot + 18);
    trait_panel::draw(out, text, sheet, status_w, status_h);
    return image_;
}
