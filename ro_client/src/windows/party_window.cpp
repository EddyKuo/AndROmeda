#include "windows/party_window.hpp"

#include "locale/map_titles.hpp"
#include "windows/status_window.hpp"

#include <algorithm>

using namespace ui;

namespace {
constexpr int window_w = 260, row_h = 40, footer_h = 22;
} // namespace

int PartyWindow::width() const { return window_w; }

int PartyWindow::height(const PartyState& party) const {
    const int rows = std::max<int>(1, int(party.members.size()));
    return title_h + 6 + rows * row_h + footer_h;
}

bool PartyWindow::contains(float mx, float my, const PartyState& party) const {
    return place.visible && mx >= place.x && my >= place.y && mx < place.x + float(width()) &&
           my < place.y + float(height(party));
}

// Leader first, then by name (the order image() draws).
static std::vector<const PartyState::Member*> ordered(const PartyState& party) {
    std::vector<const PartyState::Member*> rows;
    for (const auto& [id, member] : party.members) rows.push_back(&member);
    std::ranges::stable_sort(rows, [](const auto* a, const auto* b) {
        if (a->info.leader != b->info.leader) return a->info.leader;
        return a->info.name < b->info.name;
    });
    return rows;
}

std::uint32_t PartyWindow::member_at(float mx, float my, const PartyState& party) const {
    if (!contains(mx, my, party)) return 0;
    const int row = int(my - place.y - float(title_h + 6)) / row_h;
    const auto rows = ordered(party);
    if (my < place.y + float(title_h + 6) || row < 0 || row >= int(rows.size())) return 0;
    return rows[std::size_t(row)]->info.account_id;
}

const ro::RasterImage& PartyWindow::image(const TextRenderer& text, const PartyState& party) {
    if (drawn_ == party.version && image_.image.width && !ui::stale(image_.image)) return image_;
    drawn_ = party.version;
    const int h = height(party);
    image_ = window(text, window_w, h, party.joined() ? "隊伍：" + party.name : "隊伍", "Alt+Z");
    auto& out = image_.image;
    int y = title_h + 6;
    if (party.members.empty()) {
        text_left(out, text.render("沒有隊伍。/organize 隊名 建立", 12, dim), pad, y + 24);
    }
    const auto rows = ordered(party);
    for (const auto* member : rows) {
        const auto& info = member->info;
        const auto colour = info.online ? white : dim;
        fill(out, pad - 2, y + 1, window_w - 2 * pad + 4, row_h - 3, slot_bg);
        frame(out, pad - 2, y + 1, window_w - 2 * pad + 4, row_h - 3, slot_edge);
        std::string name = (info.leader ? "★ " : "") + info.name;
        text_left(out, text.render(name, 13, info.leader ? gold : colour), pad + 2, y + 17);
        text_right(out, text.render("Lv " + std::to_string(info.level) + " " + job_name(info.job), 11, dim),
                   window_w - pad - 2, y + 16);
        // Up to the HP bar, or to the 死亡 beside it.
        const int room = (member->dead ? 78 : 106) - pad;
        const auto place = info.online ? map_titles::end_of(map_titles::of(info.map), [&](const std::string& s) {
                                             return text.measure(s, 11) <= room;
                                         })
                                       : std::string("離線");
        text_left(out, text.render(place, 11, dim), pad + 2, y + 33);
        if (member->dead) text_right(out, text.render("死亡", 11, ro::Rgba{255, 120, 120, 255}), 104, y + 33); // social
        if (info.online && member->max_hp > 0) {
            bar(out, 110, y + 24, window_w - 110 - pad - 2, 8, double(member->hp) / double(member->max_hp),
                ro::Rgba{80, 200, 90, 255});
        }
        y += row_h;
    }
    text_left(out, text.render("/invite 名字　/leave 離開　% 隊伍聊天", 11, dim), pad, h - 6);
    return image_;
}
