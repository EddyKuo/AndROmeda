#include "windows/cart_windows.hpp"

#include "windows/shop_ui_common.hpp"

#include <ctime>

using namespace ui;
using namespace shop_ui;

// --- ChangeCart ---------------------------------------------------------------

namespace {
// ChangeCart.js updateList / rathena clif_parse_ChangeCart: the base level a
// cart needs (above this level).
constexpr int cart_level[]{0, 0, 40, 65, 80, 90, 100, 110, 120, 130};
} // namespace

void ChangeCartWindow::open(const WindowContext& ctx) {
    if (!ctx.shop) return;
    if (ctx.shop->chat_room) {
        // onChangeCartSkill: "Close your Room first!!".
        ctx.shop->notice("請先關閉聊天室", shop_ui::red);
        return;
    }
    if (!ctx.shop->has_cart) return;
    ctx.shop->notice("更換手推車");
    panel.place.visible = true;
    drawn_ = ~0ull;
}

void ChangeCartWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    if (asked_ != ctx.shop->change_cart_asked) {
        asked_ = ctx.shop->change_cart_asked;
        open(ctx);
    }
    if (!panel.place.visible) return;
    const std::uint64_t sig = std::uint64_t(ctx.shop->base_level) * 100 + std::uint64_t(ctx.shop->cart_type);
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;
    constexpr int w = 300, cell = 88;
    const int h = title_h + 8 + 3 * (cell / 2 + 6) + 40;
    auto& out = panel.begin(ctx.text, w, h, "更換手推車", "MC_CHANGECART");
    (void)out;
    int y = title_h + 6;
    for (int t = 1; t <= 9; ++t) {
        const int x = pad + ((t - 1) % 3) * (cell + 4), cy = y + ((t - 1) / 3) * (cell / 2 + 6);
        const bool ok = ctx.shop->base_level > cart_level[t];
        const std::string label = "手推車 " + std::to_string(t) + (ctx.shop->cart_type == t ? "（目前）" : "");
        panel.button(ctx.text, x, cy, cell, cell / 2, label, cart, t, ok, ctx.shop->cart_type == t);
        if (!ok) panel.label(ctx.text, x + 4, cy + cell / 2 - 14, "Lv" + std::to_string(cart_level[t] + 1), dim, 10);
    }
    panel.label(ctx.text, pad, h - 28, "目前 Lv" + std::to_string(ctx.shop->base_level) + "，可選到第 " + [&] {
        int n = 1;
        for (int t = 1; t <= 9; ++t) n = ctx.shop->base_level > cart_level[t] ? t : n;
        return std::to_string(n);
    }() + " 種", dim, 12);
}

void ChangeCartWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.shop) return;
    if (hot.action == cart) {
        // onCart: CZ_REQ_CHANGECART, then the window hides. The new cart
        // shows through the SC_PUSH_CART status (pc_setcart).
        ctx.shop->change_cart(std::uint16_t(hot.arg));
    }
    panel.place.visible = false;
}

// --- CartDecoration -----------------------------------------------------------

void CartDecorationWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    if (seen_ == ctx.shop->select_cart_version && panel.width()) return;
    seen_ = ctx.shop->select_cart_version;
    const auto& offer = ctx.shop->select_cart_offer;
    panel.place.visible = offer.has_value();
    if (!offer) return;
    // getCartPath(10..12): gift box, silver Poring, Poring carts.
    const auto name = [](int t) -> std::string {
        switch (t) {
        case 10: return "禮物盒手推車";
        case 11: return "銀色波利手推車";
        case 12: return "波利手推車";
        default: return "手推車 " + std::to_string(t);
        }
    };
    const int w = 2 * pad + int(offer->types.size()) * 104, h = title_h + 8 + 50 + 30;
    panel.begin(ctx.text, std::max(w, 240), h, "手推車裝飾", "MC_CARTDECORATE");
    for (std::size_t i = 0; i < offer->types.size(); ++i) {
        panel.button(ctx.text, pad + int(i) * 104, title_h + 8, 100, 44, name(offer->types[i]), pick, offer->types[i]);
    }
    panel.label(ctx.text, pad, h - 24, "選一種外觀", dim, 12);
}

void CartDecorationWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.shop) return;
    if (hot.action == pick) ctx.shop->select_cart(std::uint8_t(hot.arg)); // CZ_SELECTCART
    else {
        // Closing without a pick sends nothing (CartDecoration.onClose).
        ctx.shop->select_cart_offer.reset();
        ++ctx.shop->select_cart_version;
    }
    panel.place.visible = false;
}

// --- VendingReport --------------------------------------------------------------

void VendingReportWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    // VendingShop.js: the report opens when the own shop closes.
    if (was_vending_ && !ctx.shop->vending && !ctx.shop->vending_sales.empty()) panel.place.visible = true, drawn_ = ~0u;
    was_vending_ = ctx.shop->vending;
    if (!panel.place.visible) return;
    if (drawn_ == ctx.shop->vending_version && panel.width()) return;
    drawn_ = ctx.shop->vending_version;
    const auto& rows = ctx.shop->vending_sales;
    constexpr int w = 460, row_h = 30;
    const int h = title_h + 8 + std::max<int>(1, int(rows.size())) * row_h + 34;
    auto& out = panel.begin(ctx.text, w, h, "販賣紀錄", {});
    int y = title_h + 6;
    long long total = 0;
    if (rows.empty()) panel.label(ctx.text, pad, y + 6, "還沒有賣出任何東西", dim);
    for (const auto& r : rows) {
        total += r.zeny;
        fill(out, pad, y, w - 2 * pad, row_h - 2, slot_bg);
        icon_box(panel, ctx, r.item, pad, y);
        panel.label(ctx.text, pad + 32, y + 1, fit(ctx.text, ctx.name(r.item), 150, 12) + " x" + std::to_string(r.amount), white, 12);
        std::string buyer = r.buyer_name; // live-verify
        if (buyer.empty() && ctx.shop->char_name) buyer = ctx.shop->char_name(r.buyer);
        panel.label(ctx.text, pad + 32, y + 15, buyer.empty() ? "不明" : buyer, dim, 11);
        // MM/DD - HH:mm:ss from unix seconds (local time).
        const std::time_t t = std::time_t(r.date);
        std::tm tm{};
#if defined(_WIN32)
        localtime_s(&tm, &t);
#else
        localtime_r(&t, &tm);
#endif
        char when[32];
        std::strftime(when, sizeof when, "%m/%d - %H:%M:%S", &tm);
        panel.label(ctx.text, pad + 220, y + 8, when, dim, 11);
        panel.label_right(ctx.text, w - pad - 4, y + 8, grouped(r.zeny) + " Zeny", gold, 12);
        y += row_h;
    }
    panel.label(ctx.text, pad, h - 24, "合計 " + grouped(total) + " Zeny", white, 12);
}

void VendingReportWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    // Closing clears the list (VendingReport.onClose).
    if (hot.action == Panel::close && ctx.shop) {
        ctx.shop->vending_sales.clear();
        ++ctx.shop->vending_version;
        panel.place.visible = false;
    }
}

// --- GuildCompanion -------------------------------------------------------------

void GuildCompanionWindow::open(Mode mode) {
    mode_ = mode;
    name_.clear();
    message_.clear();
    typing_ = mode != Mode::companion;
    panel.place.visible = true;
    ++state_;
}

void GuildCompanionWindow::type(const std::string& utf8) {
    if (name_.size() + utf8.size() <= 23) name_ += utf8; // maxlength 23 (NAME_LENGTH - 1 bytes)
    ++state_;
}

void GuildCompanionWindow::backspace() {
    while (!name_.empty() && (static_cast<unsigned char>(name_.back()) & 0xc0) == 0x80) name_.pop_back();
    if (!name_.empty()) name_.pop_back();
    ++state_;
}

void GuildCompanionWindow::refresh(const WindowContext& ctx) {
    if (!panel.place.visible) return;
    if (drawn_ == state_ && panel.width()) return;
    drawn_ = state_;
    constexpr int w = 300, h = 140;
    if (mode_ == Mode::companion) {
        // "companion" pane: msg 2078 Guild System.
        panel.begin(ctx.text, w, h, ShopEnchantData::msg(2078, "公會系統"), {});
        panel.label(ctx.text, pad, title_h + 14, "加入公會，或建立自己的公會！", white);
        panel.label(ctx.text, pad, title_h + 34, "建立公會需要華麗金屬（Emperium）", dim, 12);
        panel.button(ctx.text, pad, h - 36, 110, 26, "建立公會", to_namebox);
        panel.button(ctx.text, w - pad - 70, h - 36, 70, 26, "確定", cancel);
        return;
    }
    const bool create = mode_ == Mode::create;
    // Titles 2076 / 2088, labels 2077 / 2089.
    panel.begin(ctx.text, w, h, create ? ShopEnchantData::msg(2076, "建立公會") : ShopEnchantData::msg(2088, "解散公會"), {});
    panel.label(ctx.text, pad, title_h + 8,
                create ? ShopEnchantData::msg(2077, "請輸入公會名稱") : ShopEnchantData::msg(2089, "請輸入公會名稱以確認解散"),
                white, 12);
    panel.field(ctx.text, pad, title_h + 28, w - 2 * pad, name_, typing_, name_field);
    if (!message_.empty()) panel.label(ctx.text, pad, title_h + 54, message_, shop_ui::red, 12);
    panel.button(ctx.text, w - pad - 150, h - 36, 70, 26, "確定", ok);
    panel.button(ctx.text, w - pad - 70, h - 36, 70, 26, "取消", cancel);
}

void GuildCompanionWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (hot.action != name_field) typing_ = false;
    switch (hot.action) {
    case to_namebox: open(Mode::create); return;
    case name_field: typing_ = true; break;
    case ok: {
        if (mode_ == Mode::companion || !ctx.shop) break;
        if (name_.empty()) {
            message_ = ShopEnchantData::msg(2080, "請輸入公會名稱");
            typing_ = true;
            break;
        }
        if (mode_ == Mode::create) {
            ctx.shop->guild_create(name_);
        } else {
            // Disband: rathena sends nothing for a wrong key, so check here (msg 401).
            if (!ctx.shop->in_guild || !ctx.shop->guild_master) {
                message_ = "只有公會會長可以解散公會";
                break;
            }
            if (name_ != ctx.shop->guild_name) {
                message_ = ShopEnchantData::msg(401, "公會名稱不符");
                typing_ = true;
                break;
            }
            ctx.shop->guild_break(name_);
        }
        panel.place.visible = false;
        break;
    }
    case cancel:
    case Panel::close: panel.place.visible = false; break;
    default: break;
    }
    ++state_;
}
