#include "windows/skill_window.hpp"
#include "locale/fallback_names.hpp"

#include <algorithm>
#include <cmath>
#include <set>

using namespace ui;
using ro::protocol::SkillTarget;

namespace {

constexpr int window_w = 300, row_h = 28, rows_shown = 9, icon = 24;
constexpr int list_top = title_h + 4, footer_h = 26;
constexpr int window_h = list_top + rows_shown * row_h + footer_h;
constexpr int plus_size = 18, plus_x = window_w - pad - 10 - plus_size;
// Tree view: tabs under the title, then a grid seven wide.
constexpr int tab_h = 22, columns = 7, cell_w = 40, cell_h = 46, grid_x = (window_w - columns * cell_w) / 2;
constexpr int grid_top = list_top + tab_h + 4, grid_rows = (rows_shown * row_h - tab_h - 4) / cell_h;
constexpr int small_plus = 13;
constexpr int toggle_w = 52, toggle_h = 18, toggle_x = window_w - pad - toggle_w;

std::string kind_of(std::uint32_t target) {
    if (target == ro::protocol::inf_passive) return "被動";
    if (target & ro::protocol::inf_ground) return "地面";
    if (target & ro::protocol::inf_self) return "自身";
    if (target & ro::protocol::inf_support) return "輔助";
    if (target & ro::protocol::inf_attack) return "攻擊";
    return "";
}

} // namespace

std::string SkillWindow::name_of(const Entry& entry) {
    if (entry.info && !entry.info->name.empty()) return entry.info->name;
    if (!entry.skill.name.empty()) return entry.skill.name;
    return fallback_names::skill(entry.skill.id);
}

std::vector<std::string> SkillWindow::description(const ro::SkillInfo& info) {
    std::vector<std::string> lines;
    for (const auto& raw : info.description) {
        std::string line;
        for (std::size_t i = 0; i < raw.size(); ++i) {
            // ^RRGGBB switches colour in the official client.
            if (raw[i] == '^' && i + 6 < raw.size() &&
                std::all_of(raw.begin() + std::ptrdiff_t(i) + 1, raw.begin() + std::ptrdiff_t(i) + 7,
                            [](char c) { return std::isxdigit(static_cast<unsigned char>(c)) != 0; })) {
                i += 6;
                continue;
            }
            line += raw[i];
        }
        lines.push_back(std::move(line));
    }
    return lines;
}

void SkillWindow::set_entries(std::vector<Entry> entries) {
    std::ranges::sort(entries, {}, [](const Entry& e) { return e.skill.id; });
    entries_ = std::move(entries);
    rebuild_rows();
}

void SkillWindow::rebuild_rows() {
    // The listed skills first (by ID), then every other skill of the job
    // pages, oldest page first and in slot order: SkillListCommon.js
    // prepareSkillTree adds each page's skills to its mini tab "disabled"
    // until setSkills / addSkill fills them in.
    rows_ = entries_;
    std::set<std::uint16_t> seen;
    for (const auto& entry : entries_) seen.insert(entry.skill.id);
    for (const auto& page : pages_) {
        if (page.extra) continue; // only listed skills
        for (const auto& [slot, skill] : page.slots) {
            if (!seen.insert(skill).second) continue;
            Entry row;
            row.skill.id = skill;
            row.unlisted = true;
            if (const auto info = page.infos.find(skill); info != page.infos.end()) row.info = info->second;
            if (const auto art = page.icons.find(skill); art != page.icons.end()) row.icon = art->second;
            rows_.push_back(row);
        }
    }
    if (!tree_view()) first_row_ = std::clamp(first_row_, 0, std::max(0, int(rows_.size()) - rows_shown));
    dirty_ = true;
}

void SkillWindow::set_points(std::int64_t points) {
    if (points != points_) {
        points_ = points;
        dirty_ = true;
    }
}

void SkillWindow::set_tree(std::vector<TreePage> pages) {
    // The same tabs as before (only the skills changed): stay on the tab.
    // Otherwise the hero's own job: the last page that is not "other".
    bool same = pages.size() == pages_.size();
    for (std::size_t i = 0; same && i < pages.size(); ++i) same = pages[i].name == pages_[i].name;
    pages_ = std::move(pages);
    rebuild_rows();
    if (!same || tab_ >= int(pages_.size())) {
        tab_ = 0;
        for (int i = 0; i < int(pages_.size()); ++i) {
            if (!pages_[std::size_t(i)].extra) tab_ = i;
        }
    }
    dirty_ = true;
}

void SkillWindow::toggle_view() {
    if (pages_.empty()) return;
    tree_ = !tree_;
    first_row_ = 0;
    dirty_ = true;
}

void SkillWindow::show_tab(int tab) {
    if (tab >= 0 && tab < int(pages_.size()) && tab != tab_) {
        tab_ = tab;
        first_row_ = 0;
        dirty_ = true;
    }
}

std::optional<std::array<float, 2>> SkillWindow::tab_centre(int tab) const {
    if (!tree_view() || tab < 0 || tab >= int(pages_.size())) return std::nullopt;
    const int tab_w = (window_w - 2 * pad) / int(pages_.size());
    return std::array<float, 2>{place.x + float(pad + tab * tab_w + tab_w / 2), place.y + float(list_top + tab_h / 2)};
}

std::optional<std::array<float, 2>> SkillWindow::toggle_centre() const {
    if (pages_.empty()) return std::nullopt;
    const int foot = list_top + rows_shown * row_h;
    return std::array<float, 2>{place.x + float(toggle_x + toggle_w / 2), place.y + float(foot + 4 + toggle_h / 2)};
}

const SkillWindow::Entry* SkillWindow::entry_or_null(std::uint16_t skill) const { return entry(skill); }

namespace {
// Grid rows a tree page needs.
int page_rows(const SkillWindow::TreePage& page) {
    return page.slots.empty() ? 0 : page.slots.rbegin()->first / columns + 1;
}
} // namespace

void SkillWindow::scroll(int rows) {
    if (tree_view()) {
        const int next = std::clamp(first_row_ - rows, 0, std::max(0, page_rows(pages_[std::size_t(tab_)]) - grid_rows));
        if (next != first_row_) {
            first_row_ = next;
            dirty_ = true;
        }
        return;
    }
    const int next = std::clamp(first_row_ - rows, 0, std::max(0, int(rows_.size()) - rows_shown));
    if (next != first_row_) {
        first_row_ = next;
        dirty_ = true;
    }
}

ui::ScrollBar SkillWindow::scroll_bar() const {
    if (tree_view()) {
        auto bar = ui::ScrollBar::make(window_w - pad - 4, grid_top, 4, grid_rows * cell_h,
                                       page_rows(pages_[std::size_t(tab_)]), grid_rows, first_row_, 16);
        // The last grid column ends at 290 and its small "+" reaches 289:
        // the hit range starts right of the grid (inference: keeps the "+").
        bar.hit_x = grid_x + columns * cell_w;
        bar.hit_w = window_w - 1 - bar.hit_x;
        return bar;
    }
    return ui::ScrollBar::make(window_w - pad - 4, list_top, 4, rows_shown * row_h, int(rows_.size()), rows_shown,
                               first_row_, 16);
}

void SkillWindow::scroll_to(int first_row) { scroll(first_row_ - first_row); }

int SkillWindow::width() const { return window_w; }
int SkillWindow::height() const { return window_h; }

SkillWindow::Pick SkillWindow::pick(float mx, float my) const {
    if (!place.visible || mx < place.x || my < place.y || mx >= place.x + window_w || my >= place.y + window_h) {
        return {};
    }
    const int lx = int(mx - place.x), ly = int(my - place.y);
    const int foot = list_top + rows_shown * row_h;
    if (!pages_.empty() && lx >= toggle_x && lx < toggle_x + toggle_w && ly >= foot + 4 && ly < foot + 4 + toggle_h) {
        return {Pick::Part::toggle, 0};
    }
    if (tree_view()) {
        if (ly >= list_top && ly < list_top + tab_h) {
            const int tab_w = (window_w - 2 * pad) / std::max(1, int(pages_.size()));
            const int tab = (lx - pad) / std::max(1, tab_w);
            if (lx >= pad && tab < int(pages_.size())) return {Pick::Part::tab, 0, tab};
            return {Pick::Part::frame, 0};
        }
        if (lx < grid_x || ly < grid_top || lx >= grid_x + columns * cell_w || ly >= grid_top + grid_rows * cell_h) {
            return {Pick::Part::frame, 0};
        }
        const int column = (lx - grid_x) / cell_w, row = (ly - grid_top) / cell_h + first_row_;
        const auto& slots = pages_[std::size_t(tab_)].slots;
        const auto found = slots.find(row * columns + column);
        if (found == slots.end()) return {Pick::Part::frame, 0};
        const auto* known = entry(found->second);
        const int cx = (lx - grid_x) % cell_w, cy = (ly - grid_top) % cell_h;
        if (known && known->skill.upgradable && points_ > 0 && cx >= cell_w - small_plus - 1 && cy < small_plus + 1) {
            return {Pick::Part::plus, found->second};
        }
        return {Pick::Part::row, found->second};
    }
    if (ly < list_top || ly >= list_top + rows_shown * row_h) return {Pick::Part::frame, 0};
    const int row = first_row_ + (ly - list_top) / row_h;
    if (row >= int(rows_.size())) return {Pick::Part::frame, 0};
    const auto& entry = rows_[std::size_t(row)];
    const int y = (ly - list_top) % row_h;
    if (lx >= plus_x && lx < plus_x + plus_size && y >= 5 && y < 5 + plus_size && entry.skill.upgradable &&
        points_ > 0) {
        return {Pick::Part::plus, entry.skill.id};
    }
    return {Pick::Part::row, entry.skill.id};
}

const SkillWindow::Entry* SkillWindow::entry(std::uint16_t skill) const {
    const auto found = std::ranges::find(entries_, skill, [](const Entry& e) { return e.skill.id; });
    return found == entries_.end() ? nullptr : &*found;
}

const SkillWindow::Entry* SkillWindow::shown(std::uint16_t skill) const {
    const auto found = std::ranges::find(rows_, skill, [](const Entry& e) { return e.skill.id; });
    return found == rows_.end() ? nullptr : &*found;
}

std::optional<std::array<float, 2>> SkillWindow::row_centre(std::uint16_t skill, bool plus) const {
    if (tree_view()) {
        for (const auto& [slot, id] : pages_[std::size_t(tab_)].slots) {
            if (id != skill) continue;
            const int row = slot / columns - first_row_, column = slot % columns;
            if (row < 0 || row >= grid_rows) return std::nullopt;
            const float x = place.x + float(grid_x + column * cell_w);
            const float y = place.y + float(grid_top + row * cell_h);
            if (plus) return std::array<float, 2>{x + cell_w - small_plus / 2.f - 1, y + small_plus / 2.f + 1};
            return std::array<float, 2>{x + cell_w / 2.f, y + 16};
        }
        return std::nullopt;
    }
    const auto found = std::ranges::find(rows_, skill, [](const Entry& e) { return e.skill.id; });
    if (found == rows_.end()) return std::nullopt;
    const int row = int(found - rows_.begin()) - first_row_;
    if (row < 0 || row >= rows_shown) return std::nullopt;
    const float y = place.y + float(list_top + row * row_h) + 5 + plus_size / 2.f;
    const float x = plus ? place.x + float(plus_x) + plus_size / 2.f : place.x + window_w / 2.f;
    return std::array<float, 2>{x, y};
}

std::map<std::uint16_t, int> SkillWindow::chain(std::uint16_t skill) const {
    std::map<std::uint16_t, int> out;
    std::vector<std::pair<std::uint16_t, int>> todo{{skill, 0}};
    while (!todo.empty()) {
        const auto [at, depth] = todo.back();
        todo.pop_back();
        const auto found = needs_.find(at);
        if (found == needs_.end()) continue;
        for (const auto& [need, level] : found->second) {
            auto& best = out[need];
            best = std::max(best, level);
            if (depth < 16) todo.emplace_back(need, depth + 1);
        }
    }
    return out;
}

namespace {
// A line w px wide from (x0, y0) to (x1, y1), drawn only inside the clip
// rows [top, bottom) (the tree grid while scrolled).
void line(ro::TextureImage& out, float x0, float y0, float x1, float y1, int w, ro::Rgba color, int top, int bottom) {
    const float length = std::max(std::abs(x1 - x0), std::abs(y1 - y0));
    const int steps = std::max(1, int(length));
    for (int i = 0; i <= steps; ++i) {
        const float t = float(i) / float(steps);
        const int x = int(std::lround(x0 + (x1 - x0) * t)) - w / 2, y = int(std::lround(y0 + (y1 - y0) * t)) - w / 2;
        if (y < top || y + w > bottom) continue;
        fill(out, x, y, w, w, color);
    }
}
} // namespace

const ro::RasterImage& SkillWindow::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    image_ = window(text, window_w, window_h, "技能", "Alt+S");
    auto& out = image_.image;
    if (tree_view()) {
        // Tabs: one per job page, the shown one highlighted.
        const int tab_w = (window_w - 2 * pad) / int(pages_.size());
        for (int i = 0; i < int(pages_.size()); ++i) {
            const int x = pad + i * tab_w;
            fill(out, x, list_top, tab_w - 2, tab_h, i == tab_ ? button : tab_off);
            const auto& name = pages_[std::size_t(i)].name;
            // Up to seven tabs since every job of the line has one (Cardinal:
            // Novice .. Cardinal): a smaller font when the name does not fit.
            auto label = text.render(name.empty() ? "?" : name, 11, i == tab_ ? white : dim);
            for (int size = 10; size >= 8 && int(label.image.width) > tab_w - 4; --size) {
                label = text.render(name.empty() ? "?" : name, size, i == tab_ ? white : dim);
            }
            text_at(out, label, x + tab_w / 2 - 1, list_top + 15);
        }
        const auto& page = pages_[std::size_t(tab_)];
        // skill-tree lines: from each skill to what it needs on this page,
        // under the icons; the hovered skill's chain pink and wider.
        const auto needed = hover_ ? chain(*hover_) : std::map<std::uint16_t, int>{};
        std::map<std::uint16_t, int> slot_of;
        for (const auto& [slot, skill] : page.slots) slot_of[skill] = slot;
        const auto centre = [&](int slot) {
            const int row = slot / columns - first_row_, column = slot % columns;
            return std::array<float, 2>{float(grid_x + column * cell_w + cell_w / 2),
                                        float(grid_top + row * cell_h + 4 + icon / 2)};
        };
        const int clip_top = grid_top, clip_bottom = grid_top + grid_rows * cell_h;
        constexpr ro::Rgba line_plain{110, 124, 158, 255}, line_needed{255, 182, 193, 255};
        for (const bool pink : {false, true}) { // the pink ones over the others
            for (const auto& [slot, skill] : page.slots) {
                const auto needs = needs_.find(skill);
                if (needs == needs_.end()) continue;
                const bool in_chain = hover_ && (skill == *hover_ || needed.contains(skill));
                for (const auto& [need, level] : needs->second) {
                    const auto from = slot_of.find(need);
                    if (from == slot_of.end()) continue;
                    const bool lit = in_chain && needed.contains(need);
                    if (lit != pink) continue;
                    const auto a = centre(from->second), b = centre(slot);
                    line(out, a[0], a[1], b[0], b[1], lit ? 3 : 2, lit ? line_needed : line_plain, clip_top, clip_bottom);
                }
            }
        }
        for (int row = 0; row < grid_rows; ++row) {
            for (int column = 0; column < columns; ++column) {
                const int x = grid_x + column * cell_w, y = grid_top + row * cell_h;
                const auto found = page.slots.find((row + first_row_) * columns + column);
                if (found == page.slots.end()) continue;
                const auto* known = entry(found->second);
                const int ix = x + (cell_w - icon) / 2, iy = y + 4;
                fill(out, ix, iy, icon, icon, slot_bg);
                const auto need = needed.find(found->second);
                const bool chained = need != needed.end() || (hover_ && *hover_ == found->second);
                if (chained) frame(out, ix - 2, iy - 2, icon + 4, icon + 4, line_needed);
                frame(out, ix - 1, iy - 1, icon + 2, icon + 2,
                      chained ? line_needed : known && known->skill.level > 0 ? gold : slot_edge);
                if (known && known->icon) {
                    blit(out, *known->icon, ix + (icon - int(known->icon->width)) / 2,
                         iy + (icon - int(known->icon->height)) / 2);
                    if (const auto passed = cooldown_ ? cooldown_(found->second) : std::nullopt) {
                        cooldown_fan(out, ix, iy, icon, icon, *passed);
                    }
                } else if (const auto art = page.icons.find(found->second); art != page.icons.end() && art->second) {
                    blit(out, *art->second, ix + (icon - int(art->second->width)) / 2,
                         iy + (icon - int(art->second->height)) / 2);
                    // Not learnable yet: darken the icon.
                    shade(out, ix, iy, icon, icon, 2, 5); // dpi-scale: also the sharper copy
                }
                // Level under the icon; skills the server did not list are
                // not learnable yet (shown as "-").
                const auto max = known && known->info && known->info->max_level
                                     ? "/" + std::to_string(known->info->max_level)
                                     : std::string{};
                const auto level = known ? std::to_string(known->skill.level) + max : std::string("-");
                text_at(out, text.render(level, 10, known && known->skill.level > 0 ? white : dim), x + cell_w / 2,
                        y + icon + 16);
                // The level the hovered skill needs of this one, on its top-left corner.
                if (need != needed.end()) {
                    const auto label = text.render(std::to_string(need->second), 10, ro::Rgba{255, 255, 255, 255});
                    fill(out, ix - 2, iy - 2, int(label.image.width) + 4, 12, ro::Rgba{200, 60, 100, 255});
                    text_left(out, label, ix, iy + 9);
                }
                if (known && known->skill.upgradable && points_ > 0) {
                    const int px = x + cell_w - small_plus - 1, py = y + 1;
                    fill(out, px, py, small_plus, small_plus, button);
                    frame(out, px, py, small_plus, small_plus, slot_edge);
                    text_at(out, text.render("+", 12, white), px + small_plus / 2, py + 11);
                }
            }
        }
        if (const auto bar = scroll_bar(); bar.active()) {
            fill(out, bar.x, bar.y, bar.w, bar.h, bar_bg);
            fill(out, bar.x, bar.y + bar.thumb_top(), bar.w, bar.thumb_h(), border);
        }
    }
    for (int row = 0; row < (tree_view() ? 0 : rows_shown); ++row) {
        const int index = first_row_ + row;
        const int y = list_top + row * row_h;
        if (row % 2) fill(out, 1, y, window_w - 2, row_h, ro::Rgba{40, 45, 58, 235});
        if (index >= int(rows_.size())) continue;
        const auto& entry = rows_[std::size_t(index)];
        const auto& skill = entry.skill;
        fill(out, pad, y + 2, icon, icon, slot_bg);
        if (entry.icon) blit(out, *entry.icon, pad + (icon - int(entry.icon->width)) / 2, y + 2 + (icon - int(entry.icon->height)) / 2);
        if (entry.unlisted) {
            // Not learnable yet: the icon darkened as in the tree view, the
            // level "-" (the tree's label), and no SP, type or "+".
            shade(out, pad, y + 2, icon, icon, 2, 5);
            text_left(out, text.render(name_of(entry), 13, dim), pad + icon + 8, y + 14);
            const auto max = entry.info && entry.info->max_level ? std::to_string(entry.info->max_level) : "?";
            text_left(out, text.render("Lv - / " + max + "   還不能學", 11, dim), pad + icon + 8, y + 26);
            continue;
        }
        if (const auto passed = cooldown_ ? cooldown_(skill.id) : std::nullopt) {
            cooldown_fan(out, pad, y + 2, icon, icon, *passed);
        }
        const bool learned = skill.level > 0;
        text_left(out, text.render(name_of(entry), 13, learned ? white : dim), pad + icon + 8, y + 14);
        const auto max = entry.info && entry.info->max_level ? std::to_string(entry.info->max_level) : "?";
        std::string detail = "Lv " + std::to_string(skill.level) + " / " + max;
        if (learned && skill.target != ro::protocol::inf_passive) detail += "   SP " + std::to_string(skill.sp);
        const auto kind = kind_of(skill.target);
        if (!kind.empty()) detail += "   " + kind;
        text_left(out, text.render(detail, 11, dim), pad + icon + 8, y + 26);
        if (skill.upgradable) {
            const bool can = points_ > 0;
            fill(out, plus_x, y + 5, plus_size, plus_size, can ? button : tab_off);
            frame(out, plus_x, y + 5, plus_size, plus_size, slot_edge);
            text_at(out, text.render("+", 14, can ? white : dim), plus_x + plus_size / 2, y + 20);
        }
    }
    // Scrollbar.
    if (const auto bar = scroll_bar(); !tree_view() && bar.active()) {
        fill(out, bar.x, bar.y, bar.w, bar.h, bar_bg);
        fill(out, bar.x, bar.y + bar.thumb_top(), bar.w, bar.thumb_h(), border);
    }
    const int foot = list_top + rows_shown * row_h;
    fill(out, pad, foot, window_w - 2 * pad, 1, slot_edge);
    text_left(out, text.render("技能點數", 13, dim), pad, foot + 19);
    text_left(out, text.render(std::to_string(points_), 14, points_ > 0 ? gold : white), 78, foot + 19);
    if (pages_.empty()) {
        text_right(out, text.render("雙擊使用", 11, dim), window_w - pad, foot + 18);
    } else {
        text_right(out, text.render("雙擊使用", 11, dim), toggle_x - 6, foot + 18);
        fill(out, toggle_x, foot + 4, toggle_w, toggle_h, button);
        frame(out, toggle_x, foot + 4, toggle_w, toggle_h, slot_edge);
        text_at(out, text.render(tree_ ? "清單" : "技能樹", 11, white), toggle_x + toggle_w / 2, foot + 17);
    }
    return image_;
}
