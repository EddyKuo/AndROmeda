#include "windows/refine_window.hpp"

#include "ui/ui_polish.hpp"
#include "windows/item_source.hpp"

#include <SDL3/SDL_timer.h>

#include <algorithm>

using namespace ui;

namespace {
constexpr int window_w = 330, row_h = 32;
const ro::Rgba red{255, 110, 110, 255}, blue{140, 190, 255, 255};

std::string grouped(std::int64_t value) {
    std::string digits = std::to_string(value), out;
    for (std::size_t i = 0; i < digits.size(); ++i) {
        if (i && (digits.size() - i) % 3 == 0) out += ',';
        out += digits[i];
    }
    return out;
}
} // namespace

std::uint32_t RefineWindow::bag_count(const WindowContext& ctx, std::uint32_t item_id) const {
    std::uint32_t n = 0;
    if (!ctx.inventory) return 0;
    for (const auto& [index, item] : *ctx.inventory) {
        if (item.item_id == item_id && !item.wear_state) n += item.amount;
    }
    return n;
}

const RefineMaterial* RefineWindow::chosen(const WindowContext& ctx) const {
    if (!ctx.mail || !material_) return nullptr;
    for (const auto& m : ctx.mail->refine_state.materials) {
        if (m.item_id == *material_) return &m;
    }
    return nullptr;
}

void RefineWindow::show(int msg_id, const std::string& text, ro::Rgba color, std::uint32_t now_s, int seconds) {
    // showMessage(messageID, timeout, type): red for errors, blue for
    // information; 0 seconds stays.
    message_ = MailRefineData::msg(std::size_t(msg_id), text);
    message_color_ = color;
    message_until_ = seconds > 0 ? now_s + std::uint32_t(seconds) : 0;
    ++state_;
}

void RefineWindow::reset() {
    // clearRefineStates.
    material_.reset();
    use_blessing_ = false;
    hammer_ = 0;
    waiting_ = false;
    message_.clear();
    ++state_;
}

bool RefineWindow::offer(const ro::protocol::InventoryItem& item, const WindowContext& ctx) {
    using namespace ro::protocol;
    if (!ctx.mail || !ctx.mail->refine_state.open) return false;
    if (item.type != it_weapon && item.type != it_armor && item.type != it_shadowgear) return false;
    if (item.wear_state || waiting_) return true; // the bag shows unworn items only (Inventory UI)
    // onRefineUIUpdateMaterials replaces the item when a new list comes.
    hammer_ = 0;
    material_.reset();
    use_blessing_ = false;
    ctx.mail->refine_select(item.index);
    ++state_;
    return true;
}

void RefineWindow::close(const WindowContext& ctx) {
    // onRefineClose: CZ_CLOSE_REFINING_UI and the window goes.
    if (ctx.mail && ctx.mail->refine_state.open) ctx.mail->refine_close();
    panel.place.visible = false;
    reset();
}

void RefineWindow::refresh(const WindowContext& ctx, std::uint32_t now_s) {
    if (!ctx.mail) return;
    const auto& st = ctx.mail->refine_state;
    if (seen_ != ctx.mail->refine_version) {
        seen_ = ctx.mail->refine_version;
        if (st.open && !was_open_) reset(); // Refine.onAppend
        was_open_ = st.open;
        panel.place.visible = st.open;
        if (st.materials_seen != lists_seen_) {
            lists_seen_ = st.materials_seen;
            if (st.cannot_refine) {
                // onRefineUIUpdateMaterials without materials: msg 2970.
                show(2970, "這件裝備不能精煉", red, now_s, 3);
                material_.reset();
                hammer_ = 0;
            } else if (hammer_ == 0) {
                material_.reset();
                use_blessing_ = false;
            } else if (material_ && !chosen(ctx)) {
                // Hammer mode, the material is no longer offered (msg 3242
                // MSI_REFINING_AGAIN_FAILED_INGREDIENT_CHANGED).
                show(3242, "精煉材料變了，請返回重新選擇", red, now_s, 3);
                material_.reset();
            } else if (use_blessing_ && st.blessing == 0) {
                show(3242, "精煉材料變了，請返回重新選擇", red, now_s, 3);
                use_blessing_ = false;
            }
        }
        if (st.result && waiting_) {
            // ui-polish: Refine.onRefineResult -> onAnimateResult (process, then success / fail).
            anim_start_ms_ = double(SDL_GetTicks());
            anim_success_ = *st.result == 0;
        }
        if (st.result) waiting_ = false;
        ++state_;
    }
    if (!st.open) {
        panel.place.visible = false;
        return;
    }
    if (message_until_ && now_s >= message_until_) message_.clear(), message_until_ = 0, ++state_;
    const auto* item = st.index ? ctx.item_at(*st.index) : nullptr;
    // Bag counts and Zeny change outside this window: redraw when they do.
    std::uint64_t sig = state_;
    for (const auto& m : st.materials) sig = sig * 1000003u + bag_count(ctx, m.item_id);
    sig = sig * 1000003u + bag_count(ctx, mail_refine::blacksmith_blessing);
    sig = sig * 1000003u + std::uint64_t(ctx.mail->zeny);
    sig = sig * 1000003u + (item ? item->refine + 1u : 0u);
    // ui-polish: one picture every 50 ms while the result animation runs.
    const double anim_ms = anim_start_ms_ < 0 ? -1 : double(SDL_GetTicks()) - anim_start_ms_;
    const bool animating = anim_ms >= 0 && anim_ms < ui_polish::refine_animation_ms(anim_success_);
    if (!animating) anim_start_ms_ = -1;
    sig = sig * 1000003u + (animating ? std::uint64_t(anim_ms / 50) + 1 : 0);
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    const bool broken = st.index && !item; // onCheckItemBroken
    const bool showing_result = hammer_ > 0 && (st.result.has_value() || waiting_);
    const int rows = showing_result ? 0 : int(st.materials.size()) + (st.blessing ? 1 : 0);
    const int h = title_h + 8 + 40 + 8 + (showing_result ? 60 : rows * row_h + (rows ? 4 : 24)) + 22 + 22 + 34;
    auto& out = panel.begin(ctx.text, window_w, h, "精煉", "@refineui");
    int y = title_h + 6;

    // The item to refine (.item_to_refine and its name).
    fill(out, pad, y, 36, 36, field_bg);
    frame(out, pad, y, 36, 36, gold);
    if (item) {
        if (const auto* icon = ctx.item_icon ? ctx.item_icon(item->item_id) : nullptr) blit(out, *icon, pad + 6, y + 6);
        panel.item(pad, y, 36, 36, item_tooltip::source_of(*item));
        std::string name = ctx.name(item->item_id);
        if (item->refine) name = "+" + std::to_string(item->refine) + " " + name;
        panel.label(ctx.text, pad + 44, y + 2, name, white);
        if (!waiting_) {
            panel.button(ctx.text, window_w - pad - 52, y + 8, 52, 20, "取出", take_out);
            panel.area(pad, y, 36, 36, take_out); // dblclick on the item (onRemoveItem)
        }
    } else if (broken) {
        // msg 3246 MSI_REFINING_FAIL_BROKEN_ITEM.
        panel.label(ctx.text, pad + 44, y + 2, MailRefineData::msg(3246, "物品已損毀"), red);
    } else {
        panel.label(ctx.text, pad + 44, y + 2, "在背包雙擊要精煉的武器或防具", dim);
    }
    if (const auto* m = chosen(ctx); m && !broken) {
        // msg 3285 MSI_REFINING_RATE and the fee (.refine_zeny).
        panel.label(ctx.text, pad + 44, y + 20, "成功率 " + std::to_string(m->chance) + "%　費用 " + grouped(m->zeny) + " Zeny",
                    gold, 12);
    }
    y += 48;

    if (showing_result) {
        // onUpdateRefineUI: 2971 MSI_REFINING_SUCCESS, 2972 MSI_REFINING_FAIL.
        const auto r = st.result.value_or(0xffff);
        const std::string banner = waiting_ || animating ? std::string("精煉中…")
                                   : r == 0 ? MailRefineData::msg(2971, "精煉成功！")
                                   : r == 2 ? MailRefineData::msg(2972, "精煉失敗！") + "（精煉值下降）"
                                            : MailRefineData::msg(2972, "精煉失敗！");
        const bool busy = waiting_ || animating;
        const ro::Rgba edge = busy ? gold : r == 0 ? good : red;
        fill(out, pad, y, window_w - 2 * pad, 50,
             busy ? field_bg : r == 0 ? ro::Rgba{40, 70, 50, 255} : ro::Rgba{80, 40, 44, 255});
        frame(out, pad, y, window_w - 2 * pad, 50, edge);
        panel.label(ctx.text, pad + 12, y + 8, banner, edge, 16);
        panel.label(ctx.text, pad + 12, y + 30, "第 " + std::to_string(hammer_) + " 次", dim, 12);
        if (animating) {
            // ui-polish: the "process" phase fills the bar in gold (14 x 50 ms),
            // then it flashes green (success, 9 x 50 ms) or red (fail, 15 x 50 ms).
            const double process_ms = 14 * 50.0;
            const int bx = window_w / 2, bw = window_w / 2 - pad - 12, by = y + 18;
            if (anim_ms < process_ms) {
                bar(out, bx, by, bw, 14, anim_ms / process_ms, gold);
            } else {
                const bool lit = int((anim_ms - process_ms) / 50) % 2 == 0;
                const ro::Rgba flash = anim_success_ ? ro::Rgba{120, 230, 140, 255} : ro::Rgba{240, 90, 90, 255};
                bar(out, bx, by, bw, 14, 1.0, lit ? flash : gold);
            }
        }
        y += 60;
    } else if (!st.materials.empty()) {
        // Materials (.materials .material_N): icon, "have/1" (red when 0),
        // chance and fee; the chosen one is highlighted.
        for (std::size_t i = 0; i < st.materials.size(); ++i, y += row_h) {
            const auto& m = st.materials[i];
            const bool on = material_ && *material_ == m.item_id;
            fill(out, pad, y, window_w - 2 * pad, row_h - 2, on ? row_on : slot_bg);
            if (const auto* icon = ctx.item_icon ? ctx.item_icon(m.item_id) : nullptr) blit(out, *icon, pad + 3, y + 2);
            const auto have = bag_count(ctx, m.item_id);
            panel.label(ctx.text, pad + 34, y + 2, ctx.name(m.item_id), on ? white : dim);
            panel.label(ctx.text, pad + 34, y + 16, std::to_string(have) + " / 1", have ? dim : red, 11);
            panel.label_right(ctx.text, window_w - pad - 6, y + 2, std::to_string(m.chance) + "%", gold);
            panel.label_right(ctx.text, window_w - pad - 6, y + 16, grouped(m.zeny) + " z", dim, 11);
            panel.area(pad, y, window_w - 2 * pad, row_h - 2, material, int(i));
            panel.item(pad, y, window_w - 2 * pad, row_h - 2, {.item_id = m.item_id});
        }
        if (st.blessing) {
            // .bsb_overlay: Blacksmith's Blessing, have / needed.
            const auto have = bag_count(ctx, mail_refine::blacksmith_blessing);
            fill(out, pad, y, window_w - 2 * pad, row_h - 2, use_blessing_ ? row_on : slot_bg);
            if (const auto* icon = ctx.item_icon ? ctx.item_icon(mail_refine::blacksmith_blessing) : nullptr) {
                blit(out, *icon, pad + 3, y + 2);
            }
            panel.label(ctx.text, pad + 34, y + 2, ctx.name(mail_refine::blacksmith_blessing), use_blessing_ ? white : dim);
            panel.label(ctx.text, pad + 34, y + 16,
                        std::to_string(have) + " / " + std::to_string(st.blessing) + "（失敗時不損毀、不降級）",
                        have >= st.blessing ? dim : red, 11);
            panel.area(pad, y, window_w - 2 * pad, row_h - 2, blessing);
            panel.item(pad, y, window_w - 2 * pad, row_h - 2, {.item_id = mail_refine::blacksmith_blessing});
            y += row_h;
        }
        y += 4;
    } else {
        y += 24;
    }

    // Zeny on hand.
    panel.label(ctx.text, pad, y, "持有 " + grouped(ctx.mail->zeny) + " Zeny", dim, 12);
    y += 22;
    if (!message_.empty()) panel.label(ctx.text, pad, y, message_, message_color_);
    y += 22;
    if (showing_result) {
        // Continue with the same material (refine_cont) or go back.
        // Stays clickable when short of something: the click shows why
        // (msgs 3243-3245, Refine.js onRequestRefine in hammer mode).
        const bool can_go = item && chosen(ctx);
        panel.button(ctx.text, window_w - pad - 196, y + 4, 120, 24, "再精煉一次", again, 0,
                     can_go && !waiting_ && !animating);
        panel.button(ctx.text, window_w - pad - 70, y + 4, 70, 24, "返回", back);
    } else {
        panel.button(ctx.text, window_w - pad - 70, y + 4, 70, 24, "精煉", do_refine, 0,
                     item && material_.has_value() && !waiting_);
    }
}

void RefineWindow::on_hot(const Hot& hot, const WindowContext& ctx, std::uint32_t now_s) {
    auto* data = ctx.mail;
    if (!data) return;
    const auto& st = data->refine_state;
    switch (hot.action) {
    case material: {
        if (std::size_t(hot.arg) >= st.materials.size()) break;
        const auto& m = st.materials[std::size_t(hot.arg)];
        // Material icon click: nothing when the bag has none (Refine.js);
        // this client also says why (msg 3243 wording).
        if (bag_count(ctx, m.item_id) == 0) {
            show(3243, "精煉材料不足：背包裡沒有 " + ctx.name(m.item_id), red, now_s, 3);
            break;
        }
        material_ = m.item_id;
        // itemMessageMapping: some materials print an explanation
        // (2988 / 2989 / 2990); their text is not readable in twRO's table.
        message_.clear();
        break;
    }
    case blessing:
        if (bag_count(ctx, mail_refine::blacksmith_blessing) >= st.blessing) {
            use_blessing_ = !use_blessing_;
            if (use_blessing_) show(2967, "使用鐵匠的祝福", blue, now_s, 0);
            else message_.clear();
        } else {
            // msg 2969 MSI_NOTENOUGH_BLACKSMITH_BLESSING.
            show(2969, "鐵匠的祝福數量不足", red, now_s, 3);
        }
        break;
    case do_refine:
    case again: {
        // onRequestRefine.
        const auto* m = chosen(ctx);
        if (!st.index || !ctx.item_at(*st.index) || !m) break;
        if (bag_count(ctx, m->item_id) == 0) {
            // msg 3243 MSI_REFINING_AGAIN_FAILED_LACK_OF_INGREDIENT.
            show(3243, "精煉材料不足，請再確認", red, now_s, 3);
            break;
        }
        if (use_blessing_ && bag_count(ctx, mail_refine::blacksmith_blessing) < st.blessing) {
            show(3245, "鐵匠的祝福不足，請再確認", red, now_s, 3);
            break;
        }
        if (data->zeny < m->zeny) {
            // msg 2968 MSI_NOTENOUGH_ZENY (3244 in hammer mode).
            if (hot.action == again) show(3244, "Zeny 不足，請再確認", red, now_s, 3);
            else show(2968, "Zeny 不足", red, now_s, 3);
            break;
        }
        ++hammer_;
        waiting_ = true;
        if (!use_blessing_) message_.clear();
        data->refine(*st.index, m->item_id, use_blessing_ ? st.blessing : 0);
        break;
    }
    case back:
        // onCancelContRefine: hammer off; a broken item leaves the window.
        hammer_ = 0;
        waiting_ = false;
        material_.reset();
        use_blessing_ = false;
        message_.clear();
        if (!st.index || !ctx.item_at(*st.index)) data->refine_clear_item();
        else data->refine_state.result.reset();
        break;
    case take_out:
        // onRemoveItem(true): back to waiting for an item.
        if (!waiting_) {
            data->refine_clear_item();
            reset();
        }
        break;
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}
