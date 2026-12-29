#include "windows/enchant_window.hpp"

#include "windows/item_tooltip.hpp" // strip_links
#include "windows/shop_ui_common.hpp"

#include <algorithm>
#include <cctype>

using namespace ui;
using namespace shop_ui;

namespace {
constexpr const char* grade_letters[]{"無", "D", "C", "B", "A"}; // EnchantGrade.js gradeText (0 = none)

std::string grade_name(int g) { return g >= 0 && g < 5 ? grade_letters[g] : std::to_string(g); }

bool is_gear(const ro::protocol::InventoryItem& item) {
    using namespace ro::protocol;
    return item.type == it_weapon || item.type == it_armor || item.type == it_shadowgear;
}

// "^RRGGBB" colour codes and tags ("<B>改造資訊說明</B>") of client strings
// are dropped (this client draws each line in one colour).
std::string plain(const std::string& text) {
    const auto s = item_tooltip::strip_links(text);
    std::string out;
    for (std::size_t i = 0; i < s.size(); ++i) {
        if (s[i] == '^' && i + 6 < s.size() + 0 &&
            std::all_of(s.begin() + std::ptrdiff_t(i) + 1, s.begin() + std::ptrdiff_t(i) + 7,
                        [](char c) { return std::isxdigit(static_cast<unsigned char>(c)) != 0; })) {
            i += 6;
            continue;
        }
        out += s[i];
    }
    return out;
}

// Materials as "name have/need", red when short; returns whether all are there.
bool draw_materials(Panel& panel, const WindowContext& ctx, const std::vector<ItemCount>& mats, int x, int& y, int w) {
    bool all = true;
    for (const auto& m : mats) {
        const auto have = bag_count(ctx, m.item);
        const bool ok = have >= m.count;
        all = all && ok;
        icon_box(panel, ctx, m.item, x, y);
        panel.label(ctx.text, x + 34, y + 2, fit(ctx.text, ctx.name(m.item), w - 110, 12), white, 12);
        panel.label_right(ctx.text, x + w, y + 2, std::to_string(have) + " / " + std::to_string(m.count), ok ? dim : shop_ui::red,
                          12);
        y += 30;
    }
    return all;
}
} // namespace

// --- Enchant -------------------------------------------------------------------

std::vector<std::uint16_t> EnchantWindow::eligible(const WindowContext& ctx) const {
    std::vector<std::uint16_t> out;
    if (!ctx.shop || !ctx.inventory) return out;
    const auto* g = ctx.shop->db.enchant(int(ctx.shop->ui.enchant_group));
    if (!g) return out;
    // Enchant.js validateItem / rathena clif_parse_enchant_basecheck: a
    // target item, not worn, refine and grade high enough, no random
    // options unless the group allows them.
    for (const auto& [index, it] : *ctx.inventory) {
        if (it.wear_state || std::find(g->targets.begin(), g->targets.end(), it.item_id) == g->targets.end()) continue;
        const auto e = ctx.shop->extra(index);
        if (refine_of(ctx, index) < g->min_refine || e.grade < g->min_grade) continue;
        if (!g->random_options && e.options > 0) continue;
        out.push_back(index);
    }
    return out;
}

int EnchantWindow::next_slot(const WindowContext& ctx) const {
    // The first slot of SlotOrder that is empty (rathena: card[slot] == 0).
    const auto* g = ctx.shop ? ctx.shop->db.enchant(int(ctx.shop->ui.enchant_group)) : nullptr;
    if (!g || !index_) return -1;
    const auto e = ctx.shop->extra(*index_);
    for (const int s : g->order) {
        if (s >= 0 && s < 4 && e.cards[std::size_t(s)] == 0) return s;
    }
    return -1;
}

bool EnchantWindow::offer(std::uint16_t index, const WindowContext& ctx) {
    if (!panel.place.visible || done_ || waiting_) return panel.place.visible;
    const auto ok = eligible(ctx);
    if (std::find(ok.begin(), ok.end(), index) == ok.end()) {
        // Enchant.js onRequestItemEnchant: not a target of this group.
        message_ = "這件物品不能用這個附魔";
        message_color_ = shop_ui::red;
    } else {
        index_ = index, option_ = -1, message_.clear();
    }
    ++state_;
    return true;
}

void EnchantWindow::close(const WindowContext& ctx) {
    // Enchant.onClose: CZ_CLOSE_UI_ENCHANT (not after a result: the server
    // already forgot the window, and roBrowser just removes it).
    if (ctx.shop && !done_) ctx.shop->enchant_close();
    else if (ctx.shop) ctx.shop->ui.enchant_open = false, ++ctx.shop->ui_version;
    panel.place.visible = false;
}

void EnchantWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    auto& ui_state = ctx.shop->ui;
    if (seen_ != ctx.shop->ui_version) {
        seen_ = ctx.shop->ui_version;
        if (ui_state.enchant_open && !panel.place.visible) {
            index_.reset(), mode_ = random_mode, option_ = -1, waiting_ = false, done_ = false, message_.clear();
            panel.place.visible = true;
        }
        if (ui_state.enchant_result && waiting_) {
            waiting_ = false;
            done_ = true;
            const bool ok = ui_state.enchant_result->first == shop_enchant::msi_enchant_success;
            message_ = ok ? ShopEnchantData::msg(3857, "附魔成功") +
                                (ui_state.enchant_result->second ? "：" + ctx.name(ui_state.enchant_result->second) : "")
                          : ShopEnchantData::msg(3858, "附魔失敗");
            message_color_ = ok ? good : shop_ui::red;
            // Enchant.onEnchantResult writes the new enchant into the item;
            // rathena changes card[slot] without an item packet.
            if (ok && index_) {
                auto& e = ctx.shop->extras[*index_];
                if (mode_ == reset_mode) {
                    if (const auto* g = ctx.shop->db.enchant(int(ui_state.enchant_group))) {
                        for (const int s : g->order) {
                            if (s >= 0 && s < 4) e.cards[std::size_t(s)] = 0;
                        }
                    }
                } else if (sent_slot_ >= 0 && sent_slot_ < 4) {
                    e.cards[std::size_t(sent_slot_)] = ui_state.enchant_result->second;
                }
            }
        }
        if (!ui_state.enchant_open && !done_) panel.place.visible = false;
        ++state_;
    }
    if (!panel.place.visible) return;
    std::uint64_t sig = state_ * 1000003ull + std::uint64_t(ctx.shop->zeny);
    if (ctx.inventory) sig = sig * 31 + ctx.inventory->size();
    if (index_) {
        const auto e = ctx.shop->extra(*index_);
        for (auto c : e.cards) sig = sig * 1000003ull + c;
    }
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    constexpr int w = 520, list_w = 180;
    const auto* g = ctx.shop->db.enchant(int(ui_state.enchant_group));
    const auto items = eligible(ctx);
    const int h = 440;
    auto& out = panel.begin(ctx.text, w, h, "附魔", "#" + std::to_string(ui_state.enchant_group));
    int y = title_h + 6;
    if (!g) {
        panel.label(ctx.text, pad, y, "客戶端資料沒有這個附魔編號", shop_ui::red);
        return;
    }
    // Left: the bag items this group takes.
    panel.label(ctx.text, pad, y, "可附魔的物品", white, 12);
    int ly = y + 20;
    if (items.empty()) panel.label(ctx.text, pad, ly, "背包裡沒有", dim, 12);
    for (const auto index : items) {
        const auto* it = ctx.item_at(index);
        if (!it || ly > h - 40) break;
        const bool on = index_ && *index_ == index;
        fill(out, pad, ly, list_w, 30, on ? row_on : slot_bg);
        icon_box(panel, ctx, it->item_id, pad + 1, ly + 1);
        bag_item(panel, ctx, index, pad, ly, list_w, 30);
        panel.label(ctx.text, pad + 32, ly + 7, fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, index)), list_w - 34, 12),
                    on ? white : dim, 12);
        if (!done_ && !waiting_) panel.area(pad, ly, list_w, 30, item, index);
        ly += 32;
    }
    // Right: the chosen item and its slots.
    const int rx = pad + list_w + 10, rw = w - rx - pad;
    const auto* it = index_ ? ctx.item_at(*index_) : nullptr;
    if (!it) {
        panel.label(ctx.text, rx, y, "點左邊的物品，或在背包雙擊", dim);
    } else {
        const auto e = ctx.shop->extra(*index_);
        icon_box(panel, ctx, it->item_id, rx, y, gold);
        bag_item(panel, ctx, *index_, rx, y, rw, 28);
        panel.label(ctx.text, rx + 34, y + 2, fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, *index_)), rw - 34), white);
        panel.label(ctx.text, rx + 34, y + 18, "等級 " + grade_name(e.grade), dim, 11);
        y += 34;
        for (int s = 0; s < 4; ++s) {
            const auto c = e.cards[std::size_t(s)];
            panel.label(ctx.text, rx, y, "插槽 " + std::to_string(s + 1) + "：" + (c ? fit(ctx.text, ctx.name(c), rw - 60, 12) : "—"),
                        c ? white : dim, 12);
            y += 16;
        }
        y += 4;
        // Modes (Enchant.html .action_tabs): what this group and item allow.
        const int slot = next_slot(ctx);
        const auto* sl = slot >= 0 && g->slots.contains(slot) ? &g->slots.at(slot) : nullptr;
        bool any_upgrade = false;
        for (int s = 0; s < 4; ++s) {
            if (!e.cards[std::size_t(s)] || !g->slots.contains(s)) continue;
            for (const auto& u : g->slots.at(s).upgrade) any_upgrade = any_upgrade || u.item == e.cards[std::size_t(s)];
        }
        const bool any_filled = std::any_of(g->order.begin(), g->order.end(), [&](int s) {
            return s >= 0 && s < 4 && e.cards[std::size_t(s)] != 0;
        });
        const char* names[]{"隨機", "完美", "升級", "重置"};
        const bool can[]{sl != nullptr, sl && !sl->perfect.empty(), any_upgrade, g->reset && any_filled};
        for (int m = 0; m < 4; ++m) {
            panel.button(ctx.text, rx + m * 76, y, 72, 22, names[m], mode, m, can[m] && !done_ && !waiting_, mode_ == m);
        }
        y += 30;
        long long zeny = 0;
        std::vector<ItemCount> mats;
        bool ready = can[mode_];
        if (mode_ == random_mode && sl) {
            // Rate: SuccessRate + GradeBonusTbl[grade] (of 100000).
            const int bonus = sl->grade_bonus.contains(e.grade) ? sl->grade_bonus.at(e.grade) : 0;
            panel.label(ctx.text, rx, y, "插槽 " + std::to_string(slot + 1) + "　成功率 " +
                                             std::to_string((sl->success_rate + bonus) / 1000) + "%",
                        gold, 12);
            y += 18;
            const auto rates = sl->rates.contains(e.grade) ? sl->rates.at(e.grade)
                               : sl->rates.empty()         ? std::vector<std::pair<std::uint32_t, int>>{}
                                                           : sl->rates.begin()->second;
            int total = 0;
            for (const auto& [id, rate] : rates) total += rate;
            int shown = 0;
            for (const auto& [id, rate] : rates) {
                if (shown++ >= 6) break;
                panel.label(ctx.text, rx + 8, y, fit(ctx.text, ctx.name(id), rw - 70, 11), dim, 11);
                panel.label_right(ctx.text, rx + rw, y, total ? std::to_string(rate * 100 / total) + "%" : "", dim, 11);
                y += 14;
            }
            if (rates.size() > 6) panel.label(ctx.text, rx + 8, y, "…共 " + std::to_string(rates.size()) + " 種", dim, 11), y += 14;
            zeny = sl->zeny;
            mats = sl->materials;
        } else if (mode_ == perfect_mode && sl) {
            for (std::size_t i = 0; i < sl->perfect.size() && i < 6; ++i) {
                const auto& p = sl->perfect[i];
                const bool on = option_ == int(i);
                fill(out, rx, y, rw, 18, on ? row_on : slot_bg);
                panel.label(ctx.text, rx + 4, y + 2, fit(ctx.text, ctx.name(p.item), rw - 8, 11), on ? white : dim, 11);
                if (!done_ && !waiting_) panel.area(rx, y, rw, 18, option, int(i));
                y += 20;
            }
            if (option_ >= 0 && std::size_t(option_) < sl->perfect.size()) {
                zeny = sl->perfect[std::size_t(option_)].zeny;
                mats = sl->perfect[std::size_t(option_)].materials;
            } else {
                ready = false;
            }
        } else if (mode_ == upgrade_mode) {
            // UpgradeECTbl: the enchant in a slot becomes ResultItemDB.
            int n = 0;
            const EnchantSlot::Upgrade* chosen = nullptr;
            for (int s = 0; s < 4; ++s) {
                if (!e.cards[std::size_t(s)] || !g->slots.contains(s)) continue;
                for (const auto& u : g->slots.at(s).upgrade) {
                    if (u.item != e.cards[std::size_t(s)]) continue;
                    const bool on = option_ == s;
                    fill(out, rx, y, rw, 18, on ? row_on : slot_bg);
                    panel.label(ctx.text, rx + 4, y + 2,
                                fit(ctx.text, ctx.name(u.item) + " → " + ctx.name(u.result), rw - 8, 11), on ? white : dim, 11);
                    if (!done_ && !waiting_) panel.area(rx, y, rw, 18, option, s);
                    if (on) chosen = &u;
                    y += 20, ++n;
                }
            }
            if (chosen) zeny = chosen->zeny, mats = chosen->materials;
            else ready = false;
        } else if (mode_ == reset_mode) {
            panel.label(ctx.text, rx, y, "清除附魔　成功率 " + std::to_string(g->reset_rate / 1000) + "%", gold, 12);
            y += 18;
            zeny = g->reset_zeny;
            mats = g->reset_materials;
        }
        y += 4;
        const bool have = draw_materials(panel, ctx, mats, rx, y, rw);
        const bool zeny_ok = ctx.shop->zeny >= zeny;
        panel.label(ctx.text, rx, y + 2, "費用 " + grouped(zeny) + " Zeny（持有 " + grouped(ctx.shop->zeny) + "）",
                    zeny_ok ? dim : shop_ui::red, 12);
        y += 22;
        const char* go_label[]{"附魔", "完美附魔", "升級", "重置"};
        if (done_) {
            panel.button(ctx.text, w - pad - 80, h - 34, 80, 24, "關閉", finish);
        } else {
            panel.button(ctx.text, w - pad - 100, h - 34, 100, 24, waiting_ ? "處理中…" : go_label[mode_], go, 0,
                         ready && have && zeny_ok && !waiting_);
        }
    }
    if (!g->caution.empty()) {
        int cy = h - 34 - 14 * 3;
        for (const auto& line : Panel::wrap(ctx.text, plain(g->caution), w - list_w - 3 * pad - 110, 11)) {
            if (cy > h - 20) break;
            panel.label(ctx.text, rx, cy, line, dim, 11);
            cy += 14;
        }
    }
    if (!message_.empty()) panel.label(ctx.text, pad, h - 22, message_, message_color_);
}

void EnchantWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* data = ctx.shop;
    if (!data) return;
    switch (hot.action) {
    case item: offer(std::uint16_t(hot.arg), ctx); break;
    case mode: mode_ = hot.arg, option_ = -1; break;
    case option: option_ = hot.arg; break;
    case go: {
        if (!index_ || done_ || waiting_) break;
        const auto* g = data->db.enchant(int(data->ui.enchant_group));
        if (!g) break;
        // Enchant.onRequestAction.
        sent_slot_ = mode_ == upgrade_mode ? option_ : next_slot(ctx);
        if (mode_ == random_mode) data->enchant_random(*index_);
        else if (mode_ == perfect_mode) {
            const int slot = next_slot(ctx);
            if (slot < 0 || !g->slots.contains(slot) || option_ < 0 ||
                std::size_t(option_) >= g->slots.at(slot).perfect.size()) {
                break;
            }
            data->enchant_perfect(*index_, g->slots.at(slot).perfect[std::size_t(option_)].item);
        } else if (mode_ == upgrade_mode) {
            if (option_ < 0) break;
            data->enchant_upgrade(*index_, std::uint16_t(option_));
        } else {
            data->enchant_reset(*index_);
        }
        waiting_ = true;
        message_ = "處理中…";
        message_color_ = gold;
        break;
    }
    case finish:
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}

// --- Enchant grade -------------------------------------------------------------

bool EnchantGradeWindow::offer(std::uint16_t index, const WindowContext& ctx) {
    if (!ctx.shop || !ctx.shop->ui.grade_open) return false;
    const auto* it = ctx.item_at(index);
    if (!it || !is_gear(*it)) return false;
    if (it->wear_state || waiting_) return true;
    // onRequestItemEnchantGrade: CZ_GRADE_ENCHANT_SELECT_EQUIPMENT.
    index_ = index, material_ = -1, blessings_ = 0, message_.clear();
    ctx.shop->ui.grade.reset();
    ctx.shop->grade_select(index);
    ++state_;
    return true;
}

void EnchantGradeWindow::close(const WindowContext& ctx) {
    if (ctx.shop) ctx.shop->grade_close(); // CZ_GRADE_ENCHANT_CLOSE_UI
    panel.place.visible = false;
}

void EnchantGradeWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    auto& st = ctx.shop->ui;
    if (seen_ != ctx.shop->ui_version) {
        seen_ = ctx.shop->ui_version;
        if (st.grade_open && !was_open_) index_.reset(), material_ = -1, blessings_ = 0, waiting_ = false, message_.clear();
        was_open_ = st.grade_open;
        panel.place.visible = st.grade_open;
        if (st.grade_result && waiting_) {
            // onResult: 0 success (refine back to 0, grade + 1), 1 failed,
            // 2 refine went down, 3 destroyed, 4 protected
            // (rathena e_enchantgrade_result).
            waiting_ = false;
            const auto r = st.grade_result->result;
            static constexpr const char* why[]{"等級強化成功！", "等級強化失敗", "等級強化失敗，精煉值下降",
                                               "等級強化失敗，物品損毀", "等級強化失敗（已保護）"};
            message_ = r < 5 ? why[r] : "等級強化失敗";
            message_color_ = r == 0 ? good : shop_ui::red;
            material_ = -1, blessings_ = 0;
            if (r == 3) {
                index_.reset();
                st.grade.reset();
            } else if (index_) {
                ctx.shop->grade_select(*index_); // the costs of the next grade
            }
        }
        ++state_;
    }
    if (!st.grade_open) return;
    const auto* it = index_ ? ctx.item_at(*index_) : nullptr;
    std::uint64_t sig = state_ * 1000003ull + std::uint64_t(ctx.shop->zeny);
    if (it) sig = sig * 31 + refine_of(ctx, *index_);
    if (st.grade) for (const auto& m : st.grade->materials) sig = sig * 1000003ull + bag_count(ctx, std::uint32_t(m.item));
    if (st.grade) sig = sig * 1000003ull + bag_count(ctx, std::uint32_t(st.grade->blessing.item));
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    constexpr int w = 360;
    const int rows = st.grade ? int(st.grade->materials.size()) : 0;
    const int h = title_h + 8 + 44 + 22 + rows * 34 + 34 + 70;
    auto& out = panel.begin(ctx.text, w, h, "裝備等級強化", "Esc");
    int y = title_h + 6;
    icon_box(panel, ctx, it ? it->item_id : 0, pad, y, gold);
    if (it) bag_item(panel, ctx, *index_, pad, y, 28, 28);
    if (it) {
        const auto e = ctx.shop->extra(*index_);
        panel.label(ctx.text, pad + 34, y + 2, fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, *index_)), w - 110), white);
        panel.label(ctx.text, pad + 34, y + 18, "目前等級 " + grade_name(e.grade), dim, 11);
        if (!waiting_) panel.button(ctx.text, w - pad - 52, y + 4, 52, 20, "取出", take_out);
    } else {
        // msg 3870-3872 (initial notice): put a weapon or armour in.
        panel.label(ctx.text, pad + 34, y + 6, "在背包雙擊要強化等級的武器或防具", dim);
    }
    y += 44;
    if (it && st.grade && st.grade->index < 0) {
        panel.label(ctx.text, pad, y, ShopEnchantData::msg(3821, "這件裝備不能強化等級"), shop_ui::red);
        y += 22;
    } else if (it && st.grade) {
        const auto& g = *st.grade;
        const int chance = g.chance + blessings_ * g.blessing.bonus;
        panel.label(ctx.text, pad, y, "成功率 " + std::to_string(chance) + "%", gold);
        // live-verify3: EnchantGrade.js onEnchantGradeUIUpdateMaterials:
        // success_chance 0 -> 'cannot_proceed' (msg 3821) and the start
        // button stays disabled (rathena ignores the request then).
        if (g.chance <= 0) panel.label(ctx.text, pad + 110, y, ShopEnchantData::msg(3821, "這件裝備不能強化等級"), shop_ui::red);
        y += 22;
        for (std::size_t i = 0; i < g.materials.size(); ++i, y += 34) {
            const auto& m = g.materials[i];
            const auto have = bag_count(ctx, std::uint32_t(m.item));
            const bool on = material_ == int(i);
            fill(out, pad, y, w - 2 * pad, 32, on ? row_on : slot_bg);
            icon_box(panel, ctx, std::uint32_t(m.item), pad + 2, y + 2);
            panel.label(ctx.text, pad + 36, y + 2, fit(ctx.text, ctx.name(std::uint32_t(m.item)), w - 170, 12), on ? white : dim, 12);
            panel.label(ctx.text, pad + 36, y + 17,
                        std::to_string(have) + " / " + std::to_string(m.amount) +
                            (m.breakable ? "　失敗會損毀" : m.downgrade ? "　失敗會降精煉" : ""),
                        have >= std::uint32_t(m.amount) ? dim : shop_ui::red, 11);
            panel.label_right(ctx.text, w - pad - 4, y + 9, grouped(m.zeny) + " z", ctx.shop->zeny >= m.zeny ? gold : shop_ui::red, 12);
            if (!waiting_) panel.area(pad, y, w - 2 * pad, 32, material, int(i));
        }
        // Blessing (catalyst) count, 0..max steps (EnchantGrade .blessing).
        if (g.blessing.item && g.blessing.max > 0) {
            const auto have = bag_count(ctx, std::uint32_t(g.blessing.item));
            icon_box(panel, ctx, std::uint32_t(g.blessing.item), pad, y + 2);
            panel.label(ctx.text, pad + 34, y + 2, fit(ctx.text, ctx.name(std::uint32_t(g.blessing.item)), w - 170, 12), dim, 12);
            panel.label(ctx.text, pad + 34, y + 17,
                        "使用 " + std::to_string(blessings_) + " 次（每次 " + std::to_string(g.blessing.amount) + " 個，+" +
                            std::to_string(g.blessing.bonus) + "%）　持有 " + std::to_string(have),
                        dim, 11);
            panel.button(ctx.text, w - pad - 50, y + 6, 22, 20, "-", bless_minus, 0, blessings_ > 0 && !waiting_);
            panel.button(ctx.text, w - pad - 24, y + 6, 22, 20, "+", bless_plus, 0,
                         blessings_ < g.blessing.max && have >= std::uint32_t((blessings_ + 1) * g.blessing.amount) && !waiting_);
            y += 34;
        }
    }
    panel.label(ctx.text, pad, h - 56, "持有 " + grouped(ctx.shop->zeny) + " Zeny", dim, 12);
    if (!message_.empty()) panel.label(ctx.text, pad, h - 36, message_, message_color_);
    panel.button(ctx.text, w - pad - 90, h - 34, 90, 24, waiting_ ? "強化中…" : "開始強化", start, 0,
                 it && st.grade && st.grade->chance > 0 && material_ >= 0 && !waiting_);
}

void EnchantGradeWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* data = ctx.shop;
    if (!data) return;
    const auto& g = data->ui.grade;
    switch (hot.action) {
    case material: {
        // onMaterialClick: enough items and Zeny (msg 3708 insufficient).
        if (!g || std::size_t(hot.arg) >= g->materials.size()) break;
        const auto& m = g->materials[std::size_t(hot.arg)];
        if (bag_count(ctx, std::uint32_t(m.item)) < std::uint32_t(m.amount) || data->zeny < m.zeny) {
            message_ = ShopEnchantData::msg(3708, "材料或 Zeny 不足");
            message_color_ = shop_ui::red;
            material_ = -1;
            break;
        }
        material_ = hot.arg;
        // 3712 (may be destroyed) / 3822 (will not be destroyed).
        message_ = m.breakable ? ShopEnchantData::msg(3712, "注意：失敗時裝備會損毀")
                               : ShopEnchantData::msg(3822, "失敗時裝備不會損毀");
        message_color_ = m.breakable ? shop_ui::red : dim;
        break;
    }
    case bless_minus: blessings_ = std::max(0, blessings_ - 1); break;
    case bless_plus:
        if (g) blessings_ = std::min(g->blessing.max, blessings_ + 1);
        break;
    case start:
        if (!index_ || !g || g->chance <= 0 || material_ < 0) break; // chance 0: EnchantGrade_can_cont false
        data->grade_request(*index_, std::uint32_t(material_), std::uint32_t(blessings_));
        waiting_ = true;
        message_.clear();
        break;
    case take_out:
        index_.reset(), material_ = -1, blessings_ = 0;
        data->grade_clear();
        break;
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}

// --- Item reform ----------------------------------------------------------------

std::vector<ItemReformWindow::Choice> ItemReformWindow::eligible(const WindowContext& ctx) const {
    std::vector<Choice> out;
    if (!ctx.shop || !ctx.inventory) return out;
    // ItemReform.checkReformCriteria: base item, refine range, option
    // count, empty sockets when IsEmptySocket.
    for (const auto* r : ctx.shop->db.reforms(ctx.shop->ui.reform_item)) {
        for (const auto& [index, it] : *ctx.inventory) {
            if (it.item_id != r->base || it.wear_state || !it.identified) continue;
            if (refine_of(ctx, index) < r->refine_min || refine_of(ctx, index) > r->refine_max) continue;
            const auto e = ctx.shop->extra(index);
            if (e.options < r->option_min) continue;
            if (r->empty_socket && std::any_of(e.cards.begin(), e.cards.end(), [](auto c) { return c != 0; })) continue;
            out.push_back({index, r->key});
        }
    }
    return out;
}

bool ItemReformWindow::offer(std::uint16_t index, const WindowContext& ctx) {
    if (!panel.place.visible || waiting_) return panel.place.visible;
    for (const auto& c : eligible(ctx)) {
        if (c.index == index) {
            chosen_ = c;
            message_ = ShopEnchantData::msg(3855, "請確認改造後的物品與需要的材料");
            message_color_ = dim;
            ++state_;
            return true;
        }
    }
    message_ = "這件物品不能用這個改造";
    message_color_ = shop_ui::red;
    ++state_;
    return true;
}

void ItemReformWindow::close(const WindowContext& ctx) {
    if (ctx.shop) ctx.shop->reform_close(); // CZ_CLOSE_REFORM_UI
    panel.place.visible = false;
}

void ItemReformWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    auto& st = ctx.shop->ui;
    if (seen_ != ctx.shop->ui_version) {
        seen_ = ctx.shop->ui_version;
        if (st.reform_open && !panel.place.visible) chosen_.reset(), waiting_ = false, message_.clear();
        panel.place.visible = st.reform_open;
        if (st.reform_result && waiting_) {
            // ACK 0: the reform is done; ItemReform closes (CZ_CLOSE_REFORM_UI).
            waiting_ = false;
            st.reform_result.reset();
            ctx.shop->reform_close();
            panel.place.visible = false;
        }
        ++state_;
    }
    if (!panel.place.visible) return;
    std::uint64_t sig = state_ * 1000003ull;
    if (ctx.inventory) for (const auto& [i, it] : *ctx.inventory) sig = sig * 31 + it.amount + it.item_id;
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    constexpr int w = 520, list_w = 190;
    const auto reforms = ctx.shop->db.reforms(st.reform_item);
    const auto choices = eligible(ctx);
    const int h = 400;
    auto& out = panel.begin(ctx.text, w, h, "物品改造", ctx.name(st.reform_item));
    int y = title_h + 6;
    if (reforms.empty()) {
        panel.label(ctx.text, pad, y, "客戶端資料沒有這個改造道具", shop_ui::red);
        return;
    }
    panel.label(ctx.text, pad, y, "可改造的物品", white, 12);
    int ly = y + 20;
    if (choices.empty()) panel.label(ctx.text, pad, ly, ShopEnchantData::msg(3856, "背包裡沒有可改造的物品"), dim, 12);
    for (const auto& c : choices) {
        const auto* it = ctx.item_at(c.index);
        if (!it || ly > h - 40) break;
        const bool on = chosen_ && chosen_->index == c.index && chosen_->reform == c.reform;
        fill(out, pad, ly, list_w, 30, on ? row_on : slot_bg);
        icon_box(panel, ctx, it->item_id, pad + 1, ly + 1);
        bag_item(panel, ctx, c.index, pad, ly, list_w, 30);
        panel.label(ctx.text, pad + 32, ly + 7, fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, c.index)), list_w - 34, 12),
                    on ? white : dim, 12);
        if (!waiting_) panel.area(pad, ly, list_w, 30, pick, int(&c - choices.data()));
        ly += 32;
    }
    const int rx = pad + list_w + 10, rw = w - rx - pad;
    const ReformInfo* r = nullptr;
    for (const auto* x : reforms) {
        if (chosen_ && x->key == chosen_->reform) r = x;
    }
    const auto* it = chosen_ ? ctx.item_at(chosen_->index) : nullptr;
    bool ready = false;
    if (!r || !it) {
        panel.label(ctx.text, rx, y, "點左邊的物品，或在背包雙擊", dim);
    } else {
        // UpdatePossibleReformUI: the result with refine + ChangeRefineValue,
        // grade and cards kept or cleared.
        const int refine = std::clamp(refine_of(ctx, chosen_->index) + r->change_refine, 0, 20);
        panel.label(ctx.text, rx, y, "改造後", dim, 12);
        y += 18;
        icon_box(panel, ctx, r->result, rx, y, gold);
        panel.label(ctx.text, rx + 34, y + 2, fit(ctx.text, item_label(ctx, r->result, refine), rw - 34), white);
        panel.label(ctx.text, rx + 34, y + 18,
                    std::string(r->keep_cards ? "保留卡片" : "卡片清除") + "　" + (r->keep_grade ? "保留等級" : "等級清除"), dim, 11);
        y += 36;
        for (const auto& line : r->info) {
            for (const auto& l : Panel::wrap(ctx.text, plain(line), rw, 11)) {
                if (y > h - 150) break;
                panel.label(ctx.text, rx, y, l, dim, 11);
                y += 14;
            }
        }
        y += 6;
        panel.label(ctx.text, rx, y, "材料", white, 12);
        y += 18;
        ready = draw_materials(panel, ctx, r->materials, rx, y, rw);
    }
    if (!message_.empty()) panel.label(ctx.text, pad, h - 22, message_, message_color_);
    panel.button(ctx.text, w - pad - 90, h - 34, 90, 24, waiting_ ? "改造中…" : "改造", go, 0, ready && !waiting_);
}

void ItemReformWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.shop) return;
    switch (hot.action) {
    case pick: {
        const auto choices = eligible(ctx);
        if (std::size_t(hot.arg) < choices.size()) {
            chosen_ = choices[std::size_t(hot.arg)];
            message_ = ShopEnchantData::msg(3855, "請確認改造後的物品與需要的材料");
            message_color_ = dim;
        }
        break;
    }
    case go:
        if (!chosen_) break;
        ctx.shop->reform(chosen_->index); // CZ_ITEM_REFORM
        waiting_ = true;
        break;
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}
