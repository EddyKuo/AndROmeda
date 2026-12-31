#include "windows/drop_window.hpp"

#include "windows/map_monsters.hpp"
#include "windows/navigation.hpp"
#include "windows/world_info_data.hpp"

#include <algorithm>
#include <cctype>
#include <map>
#include <utility>

using namespace ui;

namespace {

constexpr int window_w = DropWindow::width, window_h = DropWindow::height, icon = 24, list_y = title_h + 62;
constexpr std::size_t most_matches = 200, most_views = 20;

std::string lower(std::string s) {
    for (auto& c : s) c = char(std::tolower(static_cast<unsigned char>(c)));
    return s;
}

std::string trimmed(const std::string& s) {
    const auto first = s.find_first_not_of(' ');
    return first == std::string::npos ? std::string{} : s.substr(first, s.find_last_not_of(' ') - first + 1);
}

std::string map_label(const WorldInfoDb& db, const std::string& map) {
    const auto name = db.map_name(map);
    return name == map ? map : name + "（" + map + "）";
}

std::string amount_and_respawn(const MobDropDb::Spawn& s) {
    return "×" + std::to_string(s.amount) + "，" + mob_drops::respawn(s.respawn_ms) + "重生";
}

} // namespace

std::uint32_t DropWindow::item() const {
    return !views_.empty() && views_.back().kind == View::Kind::item ? views_.back().id : 0;
}

void DropWindow::open(View view) {
    if (!views_.empty() && views_.back() == view) return;
    views_.push_back(std::move(view));
    if (views_.size() > most_views) views_.erase(views_.begin());
    ++state_;
}

void DropWindow::open_map(const std::string& map) { open({View::Kind::map, map}); }

void DropWindow::find(std::string text) {
    typing_ = false;
    query_ = trimmed(text);
    ++state_;
    if (!query_.empty()) open({View::Kind::matches, query_});
}

void DropWindow::type(const std::string& utf8) {
    if (query_.size() < 60) query_ += utf8;
    ++state_;
}

void DropWindow::backspace() {
    if (query_.empty()) return;
    std::size_t cut = query_.size() - 1;
    while (cut > 0 && (static_cast<unsigned char>(query_[cut]) & 0xc0) == 0x80) --cut;
    query_.resize(cut);
    ++state_;
}

void DropWindow::stop_typing() {
    if (std::exchange(typing_, false)) ++state_;
}

void DropWindow::scroll(int rows) {
    if (views_.empty()) return;
    auto& first = views_.back().first;
    const int next = std::clamp(first + rows, 0, std::max(0, int(rows_.size()) - shown_rows));
    if (std::exchange(first, next) != next) ++state_;
}

std::optional<DropWindow::Wish> DropWindow::on_hot(const ui::Hot& hot) {
    switch (hot.action) {
    case search_field:
        typing_ = true;
        ++state_;
        break;
    case search: submit(); break;
    case here:
        if (!hero_map_.empty()) open_map(hero_map_);
        break;
    case back:
        if (views_.size() > 1) views_.pop_back(), ++state_;
        break;
    case scroll_up: scroll(-shown_rows); break;
    case scroll_down: scroll(shown_rows); break;
    case go:
        if (!views_.empty() && views_.back().kind == View::Kind::map) return Wish{views_.back().text, {}, false};
        break;
    case show_map: return Wish{{}, {}, true};
    case row: {
        if (hot.arg < 0 || hot.arg >= int(rows_.size())) break;
        const auto picked = rows_[std::size_t(hot.arg)]; // open() builds the rows anew later
        switch (picked.kind) {
        case Row::Kind::monster: open({View::Kind::monster, {}, picked.id}); break;
        case Row::Kind::drop: open({View::Kind::item, {}, picked.id}); break;
        case Row::Kind::map: open_map(picked.map); break;
        case Row::Kind::place: return Wish{picked.map, picked.left, false};
        case Row::Kind::note: break;
        }
        break;
    }
    default: break;
    }
    return std::nullopt;
}

void DropWindow::drop_rows(const WindowContext& ctx, const MobDropDb& drops, int hero_level, std::uint32_t mob_id, const std::string& map) {
    const auto* mob = drops.mob(mob_id);
    if (!mob) return;
    const auto list = drops.drops(mob_id, map);
    for (const auto& d : list) {
        const int rate = drops.rate(*mob, d, hero_level);
        std::string left = ctx.name(d.item);
        if (d.mvp) left += "（MVP 獎勵）";
        if (d.here) left += "（只在這張圖）";
        std::string right = mob_drops::percent(rate);
        if (rate != d.rate) right += "（原本 " + mob_drops::percent(d.rate) + "）";
        rows_.push_back({Row::Kind::drop, std::move(left), std::move(right), d.item, {}, d.rate <= 100, false});
    }
    if (list.empty()) rows_.push_back({Row::Kind::note, "　不掉東西"});
}

void DropWindow::map_rows(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, int hero_level, const std::string& map) {
    const auto summary = map_monsters::summarize(db, map, &drops);
    heading_ = map_label(db, map) + "　魔物 " + std::to_string(summary.monsters.size()) + " 種";
    if (!summary.served && !summary.monsters.empty()) {
        rows_.push_back({Row::Kind::note, "伺服器的出怪檔沒有這張圖，下面是導航表的資料"});
    }
    for (const auto& m : summary.monsters) {
        std::string left = "Lv" + std::to_string(m.level) + " " + m.name + (m.mvp ? "（MVP）" : "");
        std::string right = "×" + std::to_string(m.amount);
        if (m.respawn_ms >= 0) right += "，" + mob_drops::respawn(m.respawn_ms) + "重生";
        rows_.push_back({Row::Kind::monster, std::move(left), std::move(right), m.mob_class, {}, false, true});
        drop_rows(ctx, drops, hero_level, m.mob_class, map);
    }
    if (summary.monsters.empty()) rows_.push_back({Row::Kind::note, "這張地圖沒有固定出現的魔物"});
}

void DropWindow::item_rows(const WorldInfoDb& db, const MobDropDb& drops, int hero_level, std::uint32_t item) {
    bool soon = false, late = false;
    for (const auto& s : drops.sources(item, hero_level)) {
        const bool is_late = s.spawn.respawn_ms > mob_drops::soon_ms;
        if (!is_late && !std::exchange(soon, true)) rows_.push_back({Row::Kind::note, "一分鐘內重生，照機率排"});
        if (is_late && !std::exchange(late, true)) rows_.push_back({Row::Kind::note, "要等一分鐘以上，照機率排"});
        const auto* mob = drops.mob(s.spawn.mob);
        rows_.push_back({Row::Kind::place, db.map_name(s.map) + "　" + mob->name + " Lv" + std::to_string(mob->level),
                         mob_drops::percent(s.rate) + "　" + amount_and_respawn(s.spawn), 0, s.map, false, true});
    }
    if (rows_.empty()) rows_.push_back({Row::Kind::note, "固定出現的魔物都不掉這個"});
}

void DropWindow::monster_rows(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, int hero_level, std::uint32_t id) {
    const auto* mob = drops.mob(id);
    heading_ = mob ? "Lv" + std::to_string(mob->level) + " " + mob->name : "魔物 " + std::to_string(id);
    if (!mob) return;
    drop_rows(ctx, drops, hero_level, id, {});
    const auto places = drops.places(id);
    rows_.push_back({Row::Kind::note, places.empty() ? "沒有固定出現的地圖" : "出現的地圖（點一下導航）"});
    for (const auto& [map, spawn] : places) {
        rows_.push_back({Row::Kind::place, map_label(db, map), amount_and_respawn(spawn), 0, map, false, true});
    }
}

void DropWindow::match_rows(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, const std::string& text) {
    const auto wanted = lower(text);
    const auto has = [&](const std::string& name) { return lower(name).find(wanted) != std::string::npos; };
    std::vector<Row> exact, items, monsters, maps;
    const auto add = [&](std::vector<Row>& list, const std::string& name, Row row) {
        if (lower(name) == wanted) exact.push_back(std::move(row));
        else if (list.size() < most_matches) list.push_back(std::move(row));
    };
    for (const auto id : drops.items()) {
        if (const auto name = ctx.name(id); has(name)) add(items, name, {Row::Kind::drop, name, "物品", id});
    }
    for (const auto& [id, mob] : drops.mobs()) {
        if (!has(mob.name) || (mob.drops.empty() && drops.places(id).empty())) continue;
        add(monsters, mob.name, {Row::Kind::monster, "Lv" + std::to_string(mob.level) + " " + mob.name, "魔物", id});
    }
    for (const auto& [map, info] : db.maps) {
        if (!has(map) && !has(info.display)) continue;
        if (!drops.spawns(map)) continue;
        add(maps, info.display, {Row::Kind::map, map_label(db, map), "地圖", 0, map});
    }
    heading_ = "「" + text + "」";
    if (exact.size() == 1 && exact.front().kind != Row::Kind::map) {
        // One thing has just this name: straight to it, so that 返回 does not stop here again.
        const auto found = exact.front();
        views_.back() = {found.kind == Row::Kind::drop ? View::Kind::item : View::Kind::monster, {}, found.id};
        build(ctx, db, drops, ctx.world ? ctx.world->base_level : 0);
        return;
    }
    for (auto* list : {&exact, &items, &monsters, &maps}) {
        for (auto& r : *list) r.bright = true, rows_.push_back(std::move(r));
    }
    heading_ += "　找到 " + std::to_string(rows_.size()) + " 筆";
    if (rows_.empty()) rows_.push_back({Row::Kind::note, "沒有魔物掉這個，也沒有這個名字的魔物或地圖"});
}

void DropWindow::build(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, int hero_level) {
    rows_.clear();
    heading_.clear();
    if (views_.empty()) return;
    const auto view = views_.back(); // match_rows may put another one in its place
    switch (view.kind) {
    case View::Kind::map: map_rows(ctx, db, drops, hero_level, view.text); break;
    case View::Kind::item:
        heading_ = "「" + ctx.name(view.id) + "」哪裡會掉";
        item_rows(db, drops, hero_level, view.id);
        break;
    case View::Kind::monster: monster_rows(ctx, db, drops, hero_level, view.id); break;
    case View::Kind::matches: match_rows(ctx, db, drops, view.text); break;
    }
}

void DropWindow::refresh(const WindowContext& ctx, const WorldInfoDb& db, const MobDropDb& drops, const std::string& hero_map) {
    const int hero_level = ctx.world ? ctx.world->base_level : 0;
    if (drawn_ == state_ && drawn_level_ == hero_level && hero_map_ == hero_map && panel.width()) return;
    hero_map_ = hero_map;
    build(ctx, db, drops, hero_level);
    drawn_ = state_, drawn_level_ = hero_level;

    // Not see-through: small text that mostly lies over the world map's own.
    const Opaque solid;
    auto& out = panel.begin(ctx.text, window_w, window_h, "掉落物", "/drops");
    int y = title_h + 6;
    panel.field(ctx.text, pad, y, window_w - 2 * pad - 62 - 86, query_, typing_, search_field);
    panel.button(ctx.text, window_w - pad - 58 - 86, y, 58, 20, "搜尋", search);
    panel.button(ctx.text, window_w - pad - 82, y, 82, 20, "目前地圖", here, 0, !hero_map_.empty());
    y += 27;
    if (!drops.loaded()) {
        panel.label(ctx.text, pad, y, "找不到掉落資料 mob_drops.tsv", warn);
        return;
    }
    const auto kind = views_.empty() ? View::Kind::matches : views_.back().kind;
    int right = window_w - pad;
    if (views_.size() > 1) panel.button(ctx.text, right -= 52, y, 52, 22, "返回", back), right -= 4;
    if (kind == View::Kind::map && !views_.empty()) panel.button(ctx.text, right -= 64, y, 64, 22, "去這裡", go), right -= 4;
    if (kind == View::Kind::item) panel.button(ctx.text, right -= 82, y, 82, 22, "看大地圖", show_map), right -= 4;
    const auto heading = Panel::wrap(ctx.text, views_.empty() ? "輸入物品、魔物或地圖的名稱" : heading_, right - pad - 4);
    if (!heading.empty()) panel.label(ctx.text, pad, y + 4, heading.front(), views_.empty() ? dim : gold);

    fill(out, pad - 2, list_y - 2, window_w - 2 * pad + 4, shown_rows * row_h + 4, slot_bg);
    if (!views_.empty()) {
        auto& first = views_.back().first;
        first = std::clamp(first, 0, std::max(0, int(rows_.size()) - shown_rows));
        for (int i = 0; i < shown_rows && first + i < int(rows_.size()); ++i) {
            const int index = first + i, ry = list_y + i * row_h;
            const auto& r = rows_[std::size_t(index)];
            const bool is_item = r.kind == Row::Kind::drop;
            const int x = is_item ? pad + 20 : pad + 4;
            if (r.kind == Row::Kind::monster) fill(out, pad, ry, window_w - 2 * pad, row_h - 1, field_bg);
            if (r.kind != Row::Kind::note) panel.area(pad, ry, window_w - 2 * pad, row_h, row, index);
            if (is_item) {
                if (const auto* image = ctx.item_icon ? ctx.item_icon(r.id) : nullptr) blit(out, *image, x, ry + 1);
                else fill(out, x, ry + 1, icon, icon, slot_edge);
                item_tooltip::Source source;
                source.item_id = r.id;
                panel.item(x, ry, icon, row_h, source); // over the icon only: a click on the row looks the item up
            }
            const auto colour = r.kind == Row::Kind::note ? dim : r.kind == Row::Kind::monster ? gold : r.rare ? warn : white;
            panel.label(ctx.text, is_item ? x + icon + 6 : x, ry + 5, r.left, colour, 12);
            panel.label_right(ctx.text, window_w - pad - 4, ry + 5, r.right, r.rare ? warn : is_item ? good : dim, 12);
        }
        const int below = list_y + shown_rows * row_h + 6;
        if (int(rows_.size()) > shown_rows) {
            panel.label(ctx.text, pad, below + 3,
                        std::to_string(first + 1) + "-" + std::to_string(std::min(first + shown_rows, int(rows_.size()))) + " / " +
                            std::to_string(rows_.size()),
                        dim, 12);
            panel.button(ctx.text, window_w - pad - 48, below, 22, 20, "▲", scroll_up, 0, first > 0);
            panel.button(ctx.text, window_w - pad - 22, below, 22, 20, "▼", scroll_down, 0, first + shown_rows < int(rows_.size()));
        }
    }
    panel.label(ctx.text, pad + 90, window_h - 32, hero_level > 0
                    ? "已算上你 Lv" + std::to_string(hero_level) + " 的等級差，沒算伺服器倍率和加掉寶的裝備"
                    : "沒算等級差、伺服器倍率和加掉寶的裝備",
                dim, 11);
}
