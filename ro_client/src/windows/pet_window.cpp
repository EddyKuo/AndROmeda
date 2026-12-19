#include "windows/pet_window.hpp"

using namespace ui;

namespace {
constexpr int window_w = 260;
} // namespace

std::string pet_hunger_text(const WindowData*, int v) {
    // PetInformations.js setHunger: < 10 msg 667, < 25 668, < 75 669, < 90 670, else 671.
    return v < 10 ? WindowData::msg(667, "非常飢餓")
           : v < 25 ? WindowData::msg(668, "有點餓")
           : v < 75 ? WindowData::msg(669, "普通")
           : v < 90 ? WindowData::msg(670, "飽足")
                    : WindowData::msg(671, "非常飽");
}

std::string intimacy_text(const WindowData*, int v) {
    // PetInformations.js / HomunInformations.js setIntimacy: < 100 msg 672,
    // < 250 673, < 600 669, < 900 674, else 675.
    return v < 100 ? WindowData::msg(672, "非常生疏")
           : v < 250 ? WindowData::msg(673, "有點生疏")
           : v < 600 ? WindowData::msg(669, "普通")
           : v < 900 ? WindowData::msg(674, "有點親密")
                     : WindowData::msg(675, "非常親密");
}

void PetWindow::refresh(const WindowContext& ctx) {
    const unsigned version = ctx.data ? ctx.data->pet_version : 0;
    const unsigned stamp =
        version * 1000003u + state_ + (ctx.companions ? ctx.companions->config_version * 7919u : 0u);
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    const PetState* pet = ctx.data && ctx.data->pet.known ? &ctx.data->pet : nullptr;
    const int h = pet ? (ctx.companions ? 264 : 236) : 70;
    auto& out = panel.begin(ctx.text, window_w, h, "寵物", "Alt+J");
    int y = title_h + 8;
    if (!pet) {
        panel.label(ctx.text, pad, y, "沒有孵化的寵物（使用寵物蛋孵化器）", dim);
        return;
    }
    if (!typing_ && name_.empty()) name_ = pet->name;
    panel.label(ctx.text, pad, y + 2, "名字", dim);
    if (!pet->renamed) {
        // PetInformations.js: the name box and its button only while bModified is 0.
        panel.field(ctx.text, pad + 44, y, 130, typing_ ? name_ : pet->name, typing_, rename_field);
        panel.button(ctx.text, pad + 180, y, 56, 20, "改名", rename_ok, 0, typing_ && !name_.empty());
    } else {
        panel.label(ctx.text, pad + 44, y + 2, pet->name, white);
    }
    y += 28;
    const auto row = [&](const std::string& key, const std::string& value) {
        panel.label(ctx.text, pad, y, key, dim);
        panel.label(ctx.text, pad + 70, y, value, white);
        y += 20;
    };
    row("等級", std::to_string(pet->level));
    panel.label(ctx.text, pad, y, "飽食度", dim);
    bar(out, pad + 70, y + 3, 110, 12, pet->hunger / 100.0, exp_fill);
    panel.label(ctx.text, pad + 186, y, pet_hunger_text(ctx.data, pet->hunger), white);
    y += 20;
    panel.label(ctx.text, pad, y, "親密度", dim);
    bar(out, pad + 70, y + 3, 110, 12, pet->intimacy / 1000.0, hp_fill);
    panel.label(ctx.text, pad + 186, y, intimacy_text(ctx.data, pet->intimacy), white);
    y += 20;
    // msg 598 / 600: accessory worn or not.
    row("飾品", pet->accessory ? ctx.name(pet->accessory) : "未裝備");
    y += 4;
    if (confirm_) {
        panel.label(ctx.text, pad, y + 2, confirm_ == feed ? "確定要餵食嗎？" : "確定要讓寵物回到蛋裡嗎？", gold);
        panel.button(ctx.text, window_w - pad - 112, y + 24, 54, 22, "確定", confirm_yes);
        panel.button(ctx.text, window_w - pad - 54, y + 24, 54, 22, "取消", confirm_no);
        return;
    }
    const int bw = (window_w - 2 * pad - 6) / 2;
    panel.button(ctx.text, pad, y, bw, 22, "餵食", feed);
    panel.button(ctx.text, pad + bw + 6, y, bw, 22, "表演", perform);
    panel.button(ctx.text, pad, y + 28, bw, 22, "回到蛋裡", to_egg);
    panel.button(ctx.text, pad + bw + 6, y + 28, bw, 22, "卸下飾品", unequip, 0, pet->accessory != 0);
    if (const auto* companions = ctx.companions) {
        // PetInformations.js: the auto-feed box (CZ_CONFIG type 2) and, when
        // PetEvolutionCln.lub has a recipe for the pet, "Evolution".
        const bool on = companions->pet_autofeed.value_or(false);
        const auto egg = companions->pets.egg_of_job.find(pet->job);
        // rathena drops the request for a pet whose pet_db entry has no AllowAutoFeed
        // (clif_parse_configuration); the client's own list is InsertPetAutoFeeding. Without the table: not greyed.
        const bool can_autofeed = companions->pets.autofeed_eggs.empty() ||
                                  (egg != companions->pets.egg_of_job.end() &&
                                   companions->pets.autofeed_eggs.contains(egg->second));
        panel.button(ctx.text, pad, y + 56, bw, 22,
                     !can_autofeed ? "自動餵食：不支援" : on ? "自動餵食：開" : "自動餵食：關", autofeed, 0, can_autofeed, on);
        const bool can_evolve =
            egg != companions->pets.egg_of_job.end() && companions->pets.evolutions.contains(egg->second);
        panel.button(ctx.text, pad + bw + 6, y + 56, bw, 22, "進化", evolve, 0, can_evolve);
    }
}

void PetWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.data) return;
    switch (hot.action) {
    // Pet.js reqPetFeed asks first (msg 601); returning to the egg is a
    // confirmation of this client's own.
    case feed:
    case to_egg: confirm_ = hot.action; break;
    case confirm_yes:
        ctx.data->pet_command(confirm_ == feed ? 1 : 3);
        if (confirm_ == to_egg) {
            // Pet.js reqBackToEgg: PetInformations.remove() right after sending.
            ctx.data->pet = {};
            ++ctx.data->pet_version;
            panel.place.visible = false;
        }
        confirm_ = 0;
        break;
    case confirm_no: confirm_ = 0; break;
    case perform: ctx.data->pet_command(2); break;
    case unequip: ctx.data->pet_command(4); break;
    case autofeed:
        if (ctx.companions) {
            ctx.companions->set_autofeed(companion::config_pet_autofeed, !ctx.companions->pet_autofeed.value_or(false));
        }
        break;
    case rename_field:
        typing_ = true;
        name_ = ctx.data->pet.name;
        break;
    case rename_ok: submit(ctx); break;
    default: break;
    }
    ++state_;
}

void PetWindow::type(const std::string& utf8) {
    if (name_.size() + utf8.size() <= 23) name_ += utf8;
    ++state_;
}

void PetWindow::backspace() {
    while (!name_.empty()) {
        const unsigned char c = static_cast<unsigned char>(name_.back());
        name_.pop_back();
        if ((c & 0xc0) != 0x80) break;
    }
    ++state_;
}

void PetWindow::submit(const WindowContext& ctx) {
    // PetInformations.reqNameEdit: CZ_RENAME_PET.
    if (ctx.data && !name_.empty() && name_ != ctx.data->pet.name) ctx.data->pet_rename(name_);
    stop_typing();
}

void PetWindow::stop_typing() {
    typing_ = false;
    name_.clear();
    ++state_;
}
