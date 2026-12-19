#include "windows/companion_windows.hpp"

#include <algorithm>
#include <map>
#include <vector>

using namespace ui;
using Who = CompanionData::Who;
using Mode = CompanionData::Mode;

namespace {

constexpr int skill_w = 300, row_h = 22;

std::uint32_t companion_gid(const WindowContext& ctx, Who who) {
    if (!ctx.data) return 0;
    if (who == CompanionData::homun) {
        const auto& h = ctx.data->homun;
        // flags bit 1: resting (vaporized) (rathena clif_hominfo).
        return h.known && !(h.flags & 2) ? h.gid : 0;
    }
    return ctx.data->merc.known ? ctx.data->merc.gid : 0;
}

std::string skill_label(const CompanionData& data, const CompanionSkill& s) {
    auto name = data.skill_name ? data.skill_name(s.id) : std::string{};
    return name.empty() ? s.name : name;
}

std::uint32_t bag_count(const WindowContext& ctx, std::uint32_t item_id) {
    std::uint32_t count = 0;
    if (ctx.inventory) {
        for (const auto& [index, item] : *ctx.inventory) {
            if (item.item_id == item_id) count += item.amount;
        }
    }
    return count;
}

} // namespace

// --- CompanionSkillWindow --------------------------------------------------

void CompanionSkillWindow::refresh(const WindowContext& ctx) {
    const auto* data = ctx.companions;
    const unsigned stamp = (data ? data->skills_version * 31u + data->mode_version * 7u + data->config_version : 0u) *
                               1000003u +
                           (ctx.data ? ctx.data->homun_version * 17u + ctx.data->merc_version : 0u);
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    const bool homun = who_ == CompanionData::homun;
    const auto* list = data ? &data->skills[who_] : nullptr;
    const std::size_t rows = list ? list->size() : 0;
    const int h = title_h + 8 + 20 + 28 + (homun ? 28 : 0) + 22 + int(std::max<std::size_t>(rows, 1)) * row_h + 8;
    panel.begin(ctx.text, skill_w, h, homun ? "生命體技能" : "傭兵技能", homun ? "Alt+T 主動攻擊" : "Ctrl+T 主動攻擊");
    int y = title_h + 8;
    if (!data) return;
    const bool active = companion_gid(ctx, who_) != 0;
    // Mode and orders.
    const bool following = data->mode[who_] == Mode::follow;
    panel.label(ctx.text, pad, y, active ? (following ? "目前：跟隨" : "目前：待命") : (homun ? "生命體不在身邊" : "沒有傭兵"),
                active ? white : dim);
    y += 20;
    const int bw = (skill_w - 2 * pad - 18) / 4;
    panel.button(ctx.text, pad, y, bw, 22, "跟隨", follow, 0, active, following);
    panel.button(ctx.text, pad + (bw + 6), y, bw, 22, "待命", standby, 0, active, !following);
    panel.button(ctx.text, pad + 2 * (bw + 6), y, bw, 22, "攻擊", attack, 0, active);
    panel.button(ctx.text, pad + 3 * (bw + 6), y, bw, 22, "移動", move, 0, active);
    y += 28;
    if (homun) {
        // HomunInformations.js homunToggleAutoFeed: CZ_CONFIG type 3.
        const bool on = data->homun_autofeed.value_or(false);
        panel.button(ctx.text, pad, y, skill_w - 2 * pad, 22, on ? "自動餵食：開" : "自動餵食：關", autofeed, 0,
                     ctx.data && ctx.data->homun.known, on);
        y += 28;
    }
    if (homun && ctx.data && ctx.data->homun.known) {
        panel.label(ctx.text, pad, y, "技能點數 " + std::to_string(ctx.data->homun.skill_points), gold);
    } else {
        panel.label(ctx.text, pad, y, homun ? "技能" : "技能（傭兵技能不能升級）", dim);
    }
    panel.label_right(ctx.text, skill_w - pad - 70, y, "Lv　SP", dim);
    y += 22;
    if (!rows) {
        panel.label(ctx.text, pad, y + 2, "沒有技能", dim);
        return;
    }
    const int points = homun && ctx.data ? ctx.data->homun.skill_points : 0;
    for (const auto& s : *list) {
        const bool passive = s.inf == ro::protocol::inf_passive;
        panel.label(ctx.text, pad, y + 3, skill_label(*data, s), s.level ? white : dim);
        panel.label_right(ctx.text, skill_w - pad - 70, y + 3,
                          std::to_string(s.level) + "　" + std::to_string(s.sp), s.level ? white : dim);
        // SkillListCommon.js: "+" while the skill is upgradable and points remain.
        if (homun && s.upgradable && points > 0) panel.button(ctx.text, skill_w - pad - 64, y, 20, 20, "+", plus, s.id);
        if (passive) panel.label(ctx.text, skill_w - pad - 40, y + 3, "被動", dim);
        else panel.button(ctx.text, skill_w - pad - 40, y, 40, 20, "使用", use, s.id, active && s.level > 0);
        y += row_h;
    }
}

std::optional<CompanionAim> CompanionSkillWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* data = ctx.companions;
    if (!data) return std::nullopt;
    using namespace ro::protocol;
    switch (hot.action) {
    case plus: data->upgrade_skill(std::uint16_t(hot.arg)); break;
    case follow: data->set_mode(who_, Mode::follow); break;
    case standby: data->set_mode(who_, Mode::standby); break;
    case attack: return CompanionAim{CompanionAim::Kind::attack, who_, 0, false, "攻擊目標"};
    case move: return CompanionAim{CompanionAim::Kind::move, who_, 0, true, "移動到"};
    case autofeed: data->set_autofeed(companion::config_homun_autofeed, !data->homun_autofeed.value_or(false)); break;
    case use: {
        const auto* s = data->skill(who_, std::uint16_t(hot.arg));
        if (!s || !s->level || s->inf == inf_passive) break;
        // SkillListCommon.js useSkill: self skills at once, the others
        // through SkillTargetSelection.
        if (s->inf & inf_self) {
            data->use_skill(who_, s->id, 0);
            break;
        }
        return CompanionAim{CompanionAim::Kind::skill, who_, s->id, (s->inf & inf_ground) != 0, skill_label(*data, *s),
                            s->inf};
    }
    default: break;
    }
    return std::nullopt;
}

// --- CaptureWindow -----------------------------------------------------------

void CaptureWindow::refresh(const WindowContext& ctx) {
    const auto* data = ctx.companions;
    const unsigned stamp = data ? data->capture_version : 0;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    panel.begin(ctx.text, 260, 104, "捕捉寵物", "");
    const int y = title_h + 10;
    using Capture = CompanionData::Capture;
    const auto state = data ? data->capture : Capture::none;
    const int bw = (260 - 2 * pad - 6) / 2;
    switch (state) {
    case Capture::picking:
        panel.label(ctx.text, pad, y, "點選要捕捉的魔物（Esc 取消）", white);
        panel.button(ctx.text, pad + bw + 6, y + 40, bw, 24, "取消", cancel);
        break;
    case Capture::ready:
        panel.label(ctx.text, pad, y, "已選好目標，要試試看嗎？", white);
        panel.button(ctx.text, pad, y + 40, bw, 24, "嘗試捕捉", try_capture);
        panel.button(ctx.text, pad + bw + 6, y + 40, bw, 24, "取消", cancel);
        break;
    case Capture::waiting: panel.label(ctx.text, pad, y, "捕捉中……", white); break;
    case Capture::success:
    case Capture::failure:
        panel.label(ctx.text, pad, y, state == Capture::success ? "捕捉成功！" : "捕捉失敗", state == Capture::success ? good : warn,
                    16);
        panel.button(ctx.text, pad + bw + 6, y + 40, bw, 24, "關閉", done);
        break;
    default: break;
    }
}

void CaptureWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* data = ctx.companions;
    if (!data) return;
    switch (hot.action) {
    case try_capture: data->try_capture(); break;
    case cancel: data->cancel_capture(); break;
    case done:
        data->capture = CompanionData::Capture::none;
        ++data->capture_version;
        panel.place.visible = false;
        break;
    default: break;
    }
}

// --- PetEvolutionWindow ------------------------------------------------------

std::optional<std::uint32_t> PetEvolutionWindow::base_egg(const WindowContext& ctx) {
    if (!ctx.data || !ctx.companions || !ctx.data->pet.known) return std::nullopt;
    const auto& pets = ctx.companions->pets;
    const auto egg = pets.egg_of_job.find(ctx.data->pet.job);
    if (egg == pets.egg_of_job.end() || !pets.evolutions.contains(egg->second)) return std::nullopt;
    return egg->second;
}

void PetEvolutionWindow::refresh(const WindowContext& ctx) {
    const auto egg = base_egg(ctx);
    const auto* recipes = egg ? &ctx.companions->pets.evolutions.at(*egg) : nullptr;
    const auto recipe = recipes ? std::next(recipes->begin(), std::ptrdiff_t(target_ % recipes->size()))
                                : std::map<std::uint32_t, std::vector<PetDb::Material>>::const_iterator{};
    const std::size_t lines = recipes ? recipe->second.size() : 0;
    // Redraw when the pet, the answer or the material counts change.
    unsigned stamp = state_ * 31u + (ctx.data ? ctx.data->pet_version : 0u);
    stamp = stamp * 31u + (ctx.companions ? ctx.companions->evolution_version : 0u);
    if (recipes) {
        for (const auto& m : recipe->second) stamp = stamp * 31u + bag_count(ctx, m.item);
    }
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    const int h = title_h + 8 + 22 * 3 + 20 + int(lines) * 20 + 40;
    panel.begin(ctx.text, 300, h, "寵物進化", "");
    int y = title_h + 8;
    if (!recipes) {
        panel.label(ctx.text, pad, y, "這隻寵物不能進化", dim);
        return;
    }
    panel.label(ctx.text, pad, y, "現在", dim);
    panel.label(ctx.text, pad + 50, y, ctx.name(*egg), white);
    y += 22;
    panel.label(ctx.text, pad, y, "進化後", dim);
    panel.label(ctx.text, pad + 50, y, ctx.name(recipe->first), gold);
    if (recipes->size() > 1) panel.button(ctx.text, 300 - pad - 50, y - 2, 50, 20, "下一個", next_target);
    y += 22;
    // PetInformations.js reqEvolution: only at intimacy 1000 or more (msg 2576).
    const bool loyal = ctx.data->pet.intimacy >= 1000;
    panel.label(ctx.text, pad, y, "親密度 " + std::to_string(ctx.data->pet.intimacy) + " / 1000", loyal ? good : warn);
    y += 22;
    panel.label(ctx.text, pad, y, "需要的材料", dim); // msg 2569
    y += 20;
    bool enough = true;
    for (const auto& m : recipe->second) {
        const auto have = bag_count(ctx, m.item);
        enough = enough && have >= m.amount;
        panel.label(ctx.text, pad + 8, y, ctx.name(m.item), white);
        panel.label_right(ctx.text, 300 - pad, y, std::to_string(have) + " / " + std::to_string(m.amount),
                          have >= m.amount ? good : warn);
        y += 20;
    }
    y += 8;
    const int bw = (300 - 2 * pad - 6) / 2;
    panel.button(ctx.text, pad, y, bw, 24, "進化", evolve, 0, loyal && enough);
    panel.button(ctx.text, pad + bw + 6, y, bw, 24, "取消", cancel);
}

void PetEvolutionWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    switch (hot.action) {
    case evolve: {
        const auto egg = base_egg(ctx);
        if (!egg) break;
        const auto& recipes = ctx.companions->pets.evolutions.at(*egg);
        // PetEvolution.js onRequestEvolve: CZ_PET_EVOLUTION with the target egg.
        ctx.companions->evolve(std::next(recipes.begin(), std::ptrdiff_t(target_ % recipes.size()))->first);
        panel.place.visible = false;
        break;
    }
    case next_target: ++target_; break;
    case cancel: panel.place.visible = false; break;
    default: break;
    }
    ++state_;
}
