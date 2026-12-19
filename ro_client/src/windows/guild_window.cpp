#include "windows/guild_window.hpp"

#include "windows/status_window.hpp"

#include <algorithm>
#include <vector>

using namespace ui;

namespace {
constexpr int window_w = 300, head_h = 74, row_h = 22, footer_h = 50;
} // namespace

int GuildWindow::width() const { return window_w; }

namespace {
int member_rows(const GuildState& guild) { return std::max<int>(1, int(guild.members.size())); }
int skills_top(const GuildState& guild) { return title_h + head_h + member_rows(guild) * row_h; }
int skill_rows(const GuildState& guild) { return guild.id && !guild.skills.empty() ? 1 + int(guild.skills.size()) : 0; }
constexpr int plus_w = 18;
} // namespace

int GuildWindow::height(const GuildState& guild) const {
    return skills_top(guild) + skill_rows(guild) * row_h + footer_h;
}

std::optional<std::uint16_t> GuildWindow::skill_plus_at(float mx, float my, const GuildState& guild) const {
    if (!place.visible || skill_rows(guild) == 0) return std::nullopt;
    const float left = place.x + float(window_w - pad - plus_w);
    if (mx < left || mx >= left + plus_w) return std::nullopt;
    const float top = place.y + float(skills_top(guild) + row_h);
    if (my < top) return std::nullopt;
    const auto row = std::size_t((my - top) / row_h);
    if (row >= guild.skills.size() || !guild.skills[row].upgradable || !guild.skill_points) return std::nullopt;
    return guild.skills[row].id;
}

std::optional<std::uint16_t> GuildWindow::skill_row_at(float mx, float my, const GuildState& guild) const {
    if (!place.visible || skill_rows(guild) == 0) return std::nullopt;
    if (mx < place.x || mx >= place.x + float(window_w)) return std::nullopt;
    const float top = place.y + float(skills_top(guild) + row_h);
    if (my < top) return std::nullopt;
    const auto row = std::size_t((my - top) / row_h);
    if (row >= guild.skills.size()) return std::nullopt;
    return guild.skills[row].id;
}

std::optional<std::array<float, 2>> GuildWindow::skill_plus_centre(std::uint16_t id, const GuildState& guild) const {
    for (std::size_t row = 0; row < guild.skills.size(); ++row) {
        if (guild.skills[row].id != id) continue;
        return std::array<float, 2>{place.x + float(window_w - pad - plus_w / 2),
                                    place.y + float(skills_top(guild) + int(row + 1) * row_h + row_h / 2)};
    }
    return std::nullopt;
}

bool GuildWindow::contains(float mx, float my, const GuildState& guild) const {
    return place.visible && mx >= place.x && my >= place.y && mx < place.x + float(width()) &&
           my < place.y + float(height(guild));
}

const ro::RasterImage& GuildWindow::image(const TextRenderer& text, const GuildState& guild) {
    if (drawn_ == guild.version && image_.image.width && !ui::stale(image_.image)) return image_;
    drawn_ = guild.version;
    const int h = height(guild);
    image_ = window(text, window_w, h, guild.id ? "公會：" + guild.name : "公會", "Alt+G");
    auto& out = image_.image;
    int y = title_h + 4;
    if (!guild.id) {
        text_left(out, text.render("沒有公會。/guild 公會名 建立（要華麗金屬）", 12, dim), pad, y + 16);
    } else {
        text_left(out, text.render("Lv " + std::to_string(guild.level) + "　人數 " + std::to_string(guild.members_now) +
                                       " / " + std::to_string(guild.members_max) + "　會長 " + guild.master,
                                   12, white),
                  pad, y + 14);
        if (guild.max_exp) {
            bar(out, pad, y + 20, window_w - 2 * pad, 6, double(guild.exp) / double(guild.max_exp),
                ro::Rgba{90, 160, 230, 255});
        }
        const auto notice = guild.notice_subject.empty() ? std::string("（沒有公告）") : guild.notice_subject;
        text_left(out, text.render(notice, 11, dim), pad, y + 44);
        std::string allies, enemies;
        for (const auto& relation : guild.relations) {
            auto& list = relation.relation ? enemies : allies;
            list += (list.empty() ? "" : "、") + relation.name;
        }
        text_left(out, text.render("同盟 " + (allies.empty() ? "無" : allies) + "　敵對 " + (enemies.empty() ? "無" : enemies),
                                   11, dim),
                  pad, y + 60);
    }
    y = title_h + head_h;
    std::vector<const GuildState::Member*> rows;
    for (const auto& [id, member] : guild.members) rows.push_back(&member);
    std::ranges::stable_sort(rows, [](const auto* a, const auto* b) {
        if (a->online != b->online) return a->online;
        return a->name < b->name;
    });
    for (const auto* member : rows) {
        fill(out, pad - 2, y + 1, window_w - 2 * pad + 4, row_h - 3, slot_bg);
        fill(out, pad + 2, y + 8, 6, 6, member->online ? ro::Rgba{90, 210, 100, 255} : ro::Rgba{110, 110, 110, 255});
        std::string label = member->name;
        if (const auto position = guild.positions.find(member->position); position != guild.positions.end()) {
            label += " [" + position->second.name + "]";
        }
        text_left(out, text.render(label, 13, member->online ? white : dim), pad + 14, y + 15);
        text_right(out, text.render("Lv " + std::to_string(member->level) + " " + job_name(member->job), 11, dim),
                   window_w - pad - 2, y + 15);
        y += row_h;
    }
    if (skill_rows(guild)) {
        y = skills_top(guild);
        text_left(out, text.render("公會技能　剩 " + std::to_string(guild.skill_points) + " 點", 12, white), pad, y + 15);
        y += row_h;
        for (const auto& skill : guild.skills) {
            fill(out, pad - 2, y + 1, window_w - 2 * pad + 4, row_h - 3, slot_bg);
            text_left(out, text.render(skill.name, 12, skill.level ? white : dim), pad + 4, y + 15);
            const auto level = "Lv " + std::to_string(skill.level) +
                               (skill.max_level ? " / " + std::to_string(skill.max_level) : std::string{});
            text_right(out, text.render(level, 11, dim), window_w - pad - plus_w - 6, y + 15);
            if (skill.upgradable && guild.skill_points) {
                fill(out, window_w - pad - plus_w, y + 3, plus_w, row_h - 7, ro::Rgba{70, 120, 190, 255});
                text_left(out, text.render("+", 13, white), window_w - pad - plus_w + 5, y + 15);
            }
            y += row_h;
        }
    }
    text_left(out, text.render("/guildinvite　/gkick　/gnotice 標題|內文　$聊天", 11, dim), pad, h - 34);
    text_left(out, text.render("/gally 名字　/genemy 名字　/gunally 公會名", 11, dim), pad, h - 20);
    text_left(out, text.render("/gpos 名字 職位　/gposname 編號 名稱　/gposright 編號 ies 稅率", 11, dim), pad, h - 6);
    return image_;
}
