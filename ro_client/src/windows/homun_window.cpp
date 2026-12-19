#include "windows/homun_window.hpp"
#include "windows/pet_window.hpp"

#include <algorithm>
#include <ctime>

using namespace ui;

namespace {
constexpr int window_w = 280;

std::string pair_text(std::uint64_t a, std::uint64_t b) { return std::to_string(a) + " / " + std::to_string(b); }

// HP / SP / EXP bar with the numbers on top.
void value_bar(Panel& panel, const TextRenderer& text, int x, int y, int w, std::uint64_t value, std::uint64_t max,
               ro::Rgba color) {
    auto& out = panel.canvas();
    bar(out, x, y + 2, w, 14, max ? double(value) / double(max) : 0.0, color);
    const auto rendered = text.render(pair_text(value, max), 11, white);
    text_at(out, rendered, x + w / 2, y + 16);
}

void typed_backspace(std::string& s) {
    while (!s.empty()) {
        const unsigned char c = static_cast<unsigned char>(s.back());
        s.pop_back();
        if ((c & 0xc0) != 0x80) break;
    }
}
} // namespace

void HomunWindow::refresh(const WindowContext& ctx) {
    const unsigned version = ctx.data ? ctx.data->homun_version : 0;
    const unsigned stamp = version * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    const HomunState* hom = ctx.data && ctx.data->homun.known ? &ctx.data->homun : nullptr;
    const int h = hom ? 358 : 70;
    panel.begin(ctx.text, window_w, h, "生命體", "Alt+R");
    int y = title_h + 8;
    if (!hom) {
        panel.label(ctx.text, pad, y, "沒有生命體", dim);
        return;
    }
    panel.label(ctx.text, pad, y + 2, "名字", dim);
    if (!(hom->flags & 1)) {
        panel.field(ctx.text, pad + 44, y, 140, typing_ ? name_ : hom->name, typing_, rename_field);
        panel.button(ctx.text, pad + 190, y, 64, 20, "改名", rename_ok, 0, typing_ && !name_.empty());
    } else {
        panel.label(ctx.text, pad + 44, y + 2, hom->name, white);
    }
    y += 26;
    // flags bit 1: resting (vaporized); bit 2: alive (rathena clif_hominfo).
    std::string state = (hom->flags & 2) ? "休息中" : (hom->flags & 4) ? "" : "死亡";
    panel.label(ctx.text, pad, y, "Lv " + std::to_string(hom->level), white);
    if (!state.empty()) panel.label_right(ctx.text, window_w - pad, y, state, warn);
    y += 20;
    const auto bar_row = [&](const std::string& key, std::uint64_t value, std::uint64_t max, ro::Rgba color) {
        panel.label(ctx.text, pad, y, key, dim);
        value_bar(panel, ctx.text, pad + 44, y, window_w - 2 * pad - 44, value, max, color);
        y += 20;
    };
    bar_row("HP", hom->hp, hom->max_hp, hp_fill);
    bar_row("SP", hom->sp, hom->max_sp, sp_fill);
    bar_row("EXP", hom->exp, hom->exp_next, exp_fill);
    panel.label(ctx.text, pad, y, "飽食度", dim);
    panel.label(ctx.text, pad + 60, y, std::to_string(hom->hunger) + " / 100　" + pet_hunger_text(ctx.data, hom->hunger),
                white);
    y += 20;
    panel.label(ctx.text, pad, y, "親密度", dim);
    panel.label(ctx.text, pad + 60, y, std::to_string(hom->intimacy) + "　" + intimacy_text(ctx.data, hom->intimacy),
                white);
    y += 24;
    const std::pair<const char*, int> stats[]{
        // HomunInformations.js: ASPD shown as floor(200 - aspd / 10).
        {"ATK", hom->atk}, {"MATK", hom->matk}, {"HIT", hom->hit},
                                              {"CRI", hom->crit}, {"DEF", hom->def},  {"MDEF", hom->mdef},
                                              {"FLEE", hom->flee}, {"ASPD", hom->aspd ? 200 - hom->aspd / 10 : 0}};
    for (std::size_t i = 0; i < std::size(stats); ++i) {
        const int x = pad + int(i % 2) * ((window_w - 2 * pad) / 2);
        panel.label(ctx.text, x, y, stats[i].first, dim);
        panel.label(ctx.text, x + 50, y, std::to_string(stats[i].second), white);
        if (i % 2) y += 18;
    }
    panel.label(ctx.text, pad, y, "技能點數 " + std::to_string(hom->skill_points), dim);
    y += 24;
    if (confirm_) {
        panel.label(ctx.text, pad, y, confirm_ == feed ? "確定要餵食嗎？" : "確定要刪除生命體嗎？", gold);
        panel.button(ctx.text, window_w - pad - 112, y + 20, 54, 22, "確定", confirm_yes);
        panel.button(ctx.text, window_w - pad - 54, y + 20, 54, 22, "取消", confirm_no);
        return;
    }
    const int bw = (window_w - 2 * pad - 6) / 2;
    panel.button(ctx.text, pad, y, bw, 22, "餵食", feed);
    panel.button(ctx.text, pad + bw + 6, y, bw, 22, "刪除", remove);
    // HomunInformations.js ".skill": SkillListMH.homunculus.toggle() (companion_windows.hpp).
    panel.button(ctx.text, pad, y + 28, window_w - 2 * pad, 22, "技能與指令", skills);
}

void HomunWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.data) return;
    switch (hot.action) {
    case feed:
    case remove: confirm_ = hot.action; break;
    case confirm_yes:
        // Homun.js reqHomunFeed / reqDeleteHomun.
        ctx.data->homun_command(confirm_ == feed ? 1 : 2);
        confirm_ = 0;
        break;
    case confirm_no: confirm_ = 0; break;
    case rename_field:
        typing_ = true;
        name_ = ctx.data->homun.name;
        break;
    case rename_ok: submit(ctx); break;
    default: break;
    }
    ++state_;
}

void HomunWindow::type(const std::string& utf8) {
    if (name_.size() + utf8.size() <= 23) name_ += utf8;
    ++state_;
}

void HomunWindow::backspace() {
    typed_backspace(name_);
    ++state_;
}

void HomunWindow::submit(const WindowContext& ctx) {
    if (ctx.data && !name_.empty() && name_ != ctx.data->homun.name) ctx.data->homun_rename(name_);
    stop_typing();
}

void HomunWindow::stop_typing() {
    typing_ = false;
    name_.clear();
    ++state_;
}

void MercWindow::refresh(const WindowContext& ctx, std::uint32_t now_s) {
    const unsigned version = ctx.data ? ctx.data->merc_version : 0;
    // Redraw at least once a minute for the time left.
    const unsigned stamp = version * 1000003u + state_ * 7919u + now_s / 60;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    const MercState* merc = ctx.data && ctx.data->merc.known ? &ctx.data->merc : nullptr;
    const int h = merc ? 318 : 70;
    panel.begin(ctx.text, window_w, h, "傭兵", "Ctrl+R");
    int y = title_h + 8;
    if (!merc) {
        panel.label(ctx.text, pad, y, "沒有傭兵", dim);
        return;
    }
    panel.label(ctx.text, pad, y, merc->name, white);
    panel.label_right(ctx.text, window_w - pad, y, "Lv " + std::to_string(merc->level), white);
    y += 22;
    const auto bar_row = [&](const std::string& key, std::uint64_t value, std::uint64_t max, ro::Rgba color) {
        panel.label(ctx.text, pad, y, key, dim);
        value_bar(panel, ctx.text, pad + 44, y, window_w - 2 * pad - 44, value, max, color);
        y += 20;
    };
    bar_row("HP", merc->hp, merc->max_hp, hp_fill);
    bar_row("SP", merc->sp, merc->max_sp, sp_fill);
    y += 4;
    const std::pair<const char*, int> stats[]{{"ATK", merc->atk}, {"MATK", merc->matk}, {"HIT", merc->hit},
                                              {"CRI", merc->crit}, {"DEF", merc->def},  {"MDEF", merc->mdef},
                                              {"FLEE", merc->flee}, {"ASPD", merc->aspd ? 200 - merc->aspd / 10 : 0}};
    for (std::size_t i = 0; i < std::size(stats); ++i) {
        const int x = pad + int(i % 2) * ((window_w - 2 * pad) / 2);
        panel.label(ctx.text, x, y, stats[i].first, dim);
        panel.label(ctx.text, x + 50, y, std::to_string(stats[i].second), white);
        if (i % 2) y += 18;
    }
    y += 4;
    panel.label(ctx.text, pad, y, "忠誠度 " + std::to_string(merc->faith) + "　召喚 " + std::to_string(merc->calls) +
                                      "　擊殺 " + std::to_string(merc->kills),
                dim);
    y += 20;
    // MercenaryInformations.js formatExpireDate: expire is a unix time.
    const std::uint32_t left = merc->expire > now_s ? merc->expire - now_s : 0;
    panel.label(ctx.text, pad, y, "剩餘時間 " + std::to_string(left / 3600) + " 小時 " + std::to_string(left % 3600 / 60) + " 分",
                white);
    y += 26;
    if (confirm_) {
        panel.label(ctx.text, pad, y, "確定要解除契約嗎？", gold);
        panel.button(ctx.text, window_w - pad - 112, y + 20, 54, 22, "確定", confirm_yes);
        panel.button(ctx.text, window_w - pad - 54, y + 20, 54, 22, "取消", confirm_no);
        return;
    }
    panel.button(ctx.text, pad, y, window_w - 2 * pad, 22, "解除契約", remove);
    panel.button(ctx.text, pad, y + 28, window_w - 2 * pad, 22, "技能與指令", skills);
}

void MercWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.data) return;
    switch (hot.action) {
    case remove: confirm_ = true; break;
    case confirm_yes:
        // Mercenary.js reqDeleteMercenary: CZ_MER_COMMAND 2 after msg 356,
        // then MercenaryInformations.ui.hide(). rathena mercenary_delete
        // sends no new MER_INIT, so the numbers are dropped here too.
        ctx.data->merc_command(2);
        ctx.data->merc = {};
        ++ctx.data->merc_version;
        panel.place.visible = false;
        confirm_ = false;
        break;
    case confirm_no: confirm_ = false; break;
    default: break;
    }
    ++state_;
}
