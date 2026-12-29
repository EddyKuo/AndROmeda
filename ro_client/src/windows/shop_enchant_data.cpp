#include "windows/shop_enchant_data.hpp"
#include "locale/fallback_names.hpp"

#include <algorithm>
#include <cstring>

using namespace shop_enchant;
using ro::protocol::Bytes;

namespace {

struct In {
    std::span<const std::uint8_t> p;
    [[nodiscard]] bool has(std::size_t at, std::size_t n) const { return at + n <= p.size(); }
    [[nodiscard]] std::uint8_t u8(std::size_t at) const { return has(at, 1) ? p[at] : 0; }
    [[nodiscard]] std::uint16_t u16(std::size_t at) const {
        return has(at, 2) ? std::uint16_t(p[at] | (p[at + 1] << 8)) : 0;
    }
    [[nodiscard]] std::uint32_t u32(std::size_t at) const {
        return has(at, 4) ? std::uint32_t(p[at] | (p[at + 1] << 8) | (p[at + 2] << 16) | (std::uint32_t(p[at + 3]) << 24))
                          : 0;
    }
    [[nodiscard]] std::uint64_t u64(std::size_t at) const {
        return std::uint64_t(u32(at)) | (std::uint64_t(u32(at + 4)) << 32);
    }
    [[nodiscard]] std::string str(std::size_t at, std::size_t n) const {
        if (at >= p.size()) return {};
        n = std::min(n, p.size() - at);
        std::string out(reinterpret_cast<const char*>(p.data() + at), n);
        out.resize(std::strlen(out.c_str()));
        return out;
    }
};

struct Out {
    Bytes b;
    explicit Out(std::size_t n, std::uint16_t id) : b(n, 0) { u16(0, id); }
    Out& u8(std::size_t at, std::uint8_t v) {
        b[at] = v;
        return *this;
    }
    Out& u16(std::size_t at, std::uint16_t v) {
        b[at] = std::uint8_t(v), b[at + 1] = std::uint8_t(v >> 8);
        return *this;
    }
    Out& u32(std::size_t at, std::uint32_t v) {
        for (int i = 0; i < 4; ++i) b[at + i] = std::uint8_t(v >> (8 * i));
        return *this;
    }
    Out& u64(std::size_t at, std::uint64_t v) {
        for (int i = 0; i < 8; ++i) b[at + i] = std::uint8_t(v >> (8 * i));
        return *this;
    }
};

const ro::Rgba red{255, 120, 120, 255}, green{200, 255, 200, 255}, info{200, 220, 255, 255};

// Option slots in use among 5 ItemOptions {index.W value.W param.B} at at.
int option_count(const In& in, std::size_t at) {
    int n = 0;
    for (int i = 0; i < 5; ++i) n += in.u16(at + 5 * std::size_t(i)) != 0;
    return n;
}

} // namespace

void ShopEnchantData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // sizeof the rathena structs at PACKETVER 20260219; -1 = length at offset 2.
    // These agree with roBrowserLegacy packets2025_len_main.js.
    constexpr std::pair<std::uint16_t, int> known[]{
        {cz_se_cashshop_open2, 6}, {zc_se_cashshop_open, 14}, {cz_cash_shop_close, 2},
        {cz_pc_cash_point_itemlist, 2}, {zc_ack_scheduler_cashitem, -1}, {cz_se_pc_buy_cashitem_list, -1},
        {zc_se_pc_buy_cashitem_result, 16}, {zc_notify_bargain_sale_selling, 10}, {zc_notify_bargain_sale_close, 6},
        {zc_ack_count_bargain_sale_item, 10},
        {cz_req_open_roulette, 2}, {zc_ack_open_roulette, 25}, {cz_req_roulette_info, 2}, {zc_ack_roulette_info, -1},
        {cz_req_close_roulette, 2}, {cz_req_generate_roulette, 2}, {zc_ack_generate_roulette, 23},
        {cz_recv_roulette_item, 3}, {zc_recv_roulette_item, 7},
        {zc_ui_open, 7}, {zc_ui_open_v3, 11}, {cz_grade_enchant_select_equipment, 4},
        {zc_grade_enchant_material_list, -1}, {cz_grade_enchant_request, 14}, {cz_grade_enchant_close_ui, 2},
        {zc_grade_enchant_ack, 10}, {zc_grade_enchant_broadcast_result, 33}, {zc_open_reform_ui, 6},
        {cz_close_reform_ui, 2}, {cz_item_reform, 8}, {zc_item_reform_ack, 5}, {cz_request_random_enchant, 12},
        {cz_request_perfect_enchant, 16}, {cz_request_upgrade_enchant, 14}, {cz_request_reset_enchant, 12},
        {zc_response_enchant, 10}, {cz_close_ui_enchant, 2},
        {zc_random_combine_item_ui_open, 6}, {cz_req_random_combine_item, -1}, {zc_ack_random_combine_item, 4},
        {cz_random_combine_item_ui_close, 2}, {zc_random_upgrade_item_ui_open, 6},
        {cz_random_upgrade_item_ui_close, 2}, {cz_req_random_upgrade_item, 8}, {zc_ack_random_upgrade_item, 4},
        {cz_req_changecart, 4}, {zc_selectcart, -1}, {cz_selectcart, 7}, {zc_change_item_option, 48},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

void ShopEnchantData::observe(std::span<const std::uint8_t> packet) {
    const In in{packet};
    switch (in.u16(0)) {
    case zc_inventory_itemlist_equip: {
        // 0b39 len.W type.B {EQUIPITEM_INFO 68 bytes}*: index 0, slot 15
        // (4 x L), option count 39, refine 65, grade 66. Only the bag (type 0).
        if (in.u8(4) != 0) break;
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        for (std::size_t at = 5; at + 68 <= length; at += 68) {
            ItemExtra e;
            for (int c = 0; c < 4; ++c) e.cards[std::size_t(c)] = in.u32(at + 15 + 4 * std::size_t(c));
            e.options = option_count(in, at + 40);
            e.grade = in.u8(at + 66);
            e.refine = in.u8(at + 65);
            extras[in.u16(at)] = e;
        }
        break;
    }
    case zc_item_pickup_ack: {
        // 0b41 (70): index 2, slot 12, result 33, options 40, grade 69.
        if (packet.size() < 70 || in.u8(33) != 0) break;
        ItemExtra e;
        for (int c = 0; c < 4; ++c) e.cards[std::size_t(c)] = in.u32(12 + 4 * std::size_t(c));
        e.options = option_count(in, 40);
        e.grade = in.u8(69);
        e.refine = in.u8(68);
        extras[in.u16(2)] = e;
        break;
    }
    case zc_change_item_option: {
        // 0b43 (48): index 2, slot 5, options 21, refine 46, grade 47.
        if (packet.size() < 48) break;
        ItemExtra e;
        for (int c = 0; c < 4; ++c) e.cards[std::size_t(c)] = in.u32(5 + 4 * std::size_t(c));
        e.options = option_count(in, 21);
        e.grade = in.u8(47);
        e.refine = in.u8(46);
        extras[in.u16(2)] = e;
        break;
    }
    case zc_ack_itemrefining:
        // 0188 result.W index.W refine.W (clif_refine): the new level.
        if (const auto found = extras.find(in.u16(4)); found != extras.end()) found->second.refine = in.u16(6);
        break;
    default: break;
    }
}

bool ShopEnchantData::handle(std::span<const std::uint8_t> packet) {
    const In in{packet};
    const auto name = [&](std::uint32_t id) {
        auto n = item_name ? item_name(id) : std::string{};
        return n.empty() ? fallback_names::item(id) : n;
    };
    switch (in.u16(0)) {
    // --- cash shop (Engine/MapEngine/CashShop.js) -----------------------------
    case zc_ack_scheduler_cashitem: {
        // CashShop.readCashShopItems: one packet per tab; a tab larger than
        // INT16_MAX bytes comes in several (concatenated).
        const auto count = in.u16(4), tab = in.u16(6);
        if (tab >= cash.tabs.size()) return true;
        for (std::size_t i = 0; i < count && in.has(8 + 8 * i, 8); ++i) {
            cash.tabs[tab].push_back({in.u32(8 + 8 * i), in.u32(12 + 8 * i)});
        }
        ++cash_version;
        return true;
    }
    case zc_se_cashshop_open:
        // CashShop.readPoints → prepare → append.
        cash.cash = in.u32(2);
        cash.kafra = in.u32(6);
        cash.open = true;
        cash.results.clear();
        ++cash_version;
        return true;
    case zc_se_pc_buy_cashitem_result: {
        // CashShop.setSuccessCashShopUpdate. rathena sends one per stack
        // added, each with the new point totals.
        cash.results.push_back({in.u32(2), in.u16(6)});
        cash.cash = in.u32(8);
        cash.kafra = in.u32(12);
        ++cash_version;
        return true;
    }
    case zc_notify_bargain_sale_selling:
        cash.sales[in.u32(2)].remaining_s = in.u32(6);
        ++cash_version;
        return true;
    case zc_ack_count_bargain_sale_item:
        cash.sales[in.u32(2)].amount = in.u32(6);
        ++cash_version;
        return true;
    case zc_notify_bargain_sale_close:
        cash.sales.erase(in.u32(2));
        ++cash_version;
        return true;

    // --- roulette (rathena clif_roulette_*; roBrowser Roulette.js reads these
    // with 2-byte item IDs, which is wrong at this version) ----------------
    case zc_ack_open_roulette:
        roulette.open = in.u8(2) == 0;
        roulette.step = in.u8(7);
        roulette.idx = in.u8(8);
        roulette.bonus = in.u32(9);
        roulette.gold = std::int32_t(in.u32(13));
        roulette.silver = std::int32_t(in.u32(17));
        roulette.bronze = std::int32_t(in.u32(21));
        roulette.spin.reset();
        roulette.claimed.reset();
        // The item grid is a separate request (Roulette.js never sends it).
        if (roulette.open && roulette.grid.empty()) outbox_.push_back(Out(2, cz_req_roulette_info).b);
        ++roulette_version;
        return true;
    case zc_ack_roulette_info: {
        roulette.grid.clear();
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        for (std::size_t at = 8; at + 12 <= length; at += 12) {
            roulette.grid.push_back({in.u16(at), in.u16(at + 2), in.u32(at + 4), in.u16(at + 8)});
        }
        ++roulette_version;
        return true;
    }
    case zc_ack_generate_roulette: {
        RouletteState::Spin s;
        s.result = in.u8(2);
        s.step = in.u16(3);
        s.idx = in.u16(5);
        s.serial = ++spins_;
        roulette.spin = s;
        roulette.bonus = in.u32(7);
        roulette.gold = std::int32_t(in.u32(11));
        roulette.silver = std::int32_t(in.u32(15));
        roulette.bronze = std::int32_t(in.u32(19));
        roulette.claimed.reset();
        if (s.result == 0 || s.result == 3) {
            roulette.step = std::uint8_t(s.step);
            roulette.idx = std::uint8_t(s.idx);
        }
        // clif.hpp GENERATE_ROULETTE_*: 1 failed, 2 not enough coins.
        if (s.result == 2) notice("輪盤硬幣不足", red);
        else if (s.result == 1) notice("輪盤轉動失敗", red);
        ++roulette_version;
        return true;
    }
    case zc_recv_roulette_item: {
        // RECV_ITEM_*: 0 success, 1 failed, 2 overcount, 3 overweight.
        const auto r = in.u8(2);
        roulette.claimed = r;
        roulette.bonus = in.u32(3);
        static constexpr const char* why[]{"領到輪盤獎品", "領取失敗", "物品數量已達上限", "超過負重"};
        notice(r < 4 ? why[r] : "領取失敗", r == 0 ? green : red);
        if (r == 0) {
            roulette.spin.reset();
            roulette.step = 0;
            roulette.idx = 0xff;
        }
        ++roulette_version;
        return true;
    }

    // --- enchant / grade / reform (Engine/MapEngine/UIOpen.js) ---------------
    case zc_ui_open:
        if (in.u8(2) == ui_enchantgrade) {
            // EnchantGrade.onOpenEnchantGradeUI.
            ui.grade_open = true;
            ui.grade.reset();
            ui.grade_result.reset();
            ++ui_version;
            return true;
        }
        return false; // other UI types belong to other windows
    case zc_ui_open_v3:
        if (in.u8(2) == ui_enchant) {
            // Enchant.onOpenEnchantUI(group).
            ui.enchant_open = true;
            ui.enchant_group = in.u64(3);
            ui.enchant_result.reset();
            ++ui_version;
            return true;
        }
        return false;
    case zc_response_enchant: {
        // Enchant.onEnchantResult: msg 3857 success / 3858 failure. The
        // server forgets the window after any result (item_enchant_index 0).
        const auto m = in.u32(2), item = in.u32(6);
        ui.enchant_result = std::pair{m, item};
        if (m == msi_enchant_success) {
            notice(msg(3857, "附魔成功") + (item ? "：" + name(item) : std::string{}), green);
        } else {
            notice(msg(m, "附魔失敗"), red);
        }
        ++ui_version;
        return true;
    }
    case zc_grade_enchant_material_list: {
        GradeMaterials g;
        g.index = std::int16_t(in.u16(4));
        g.chance = std::int32_t(in.u32(6));
        g.blessing = {std::int32_t(in.u32(10)), std::int32_t(in.u32(14)), std::int32_t(in.u32(18)),
                      std::int32_t(in.u32(22))};
        g.protect_item = std::int32_t(in.u32(26));
        g.protect_amount = std::int32_t(in.u32(30));
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        for (std::size_t at = 34; at + 17 <= length; at += 17) {
            g.materials.push_back({std::int32_t(in.u32(at)), std::int32_t(in.u32(at + 4)),
                                   std::int32_t(in.u32(at + 8)), in.u32(at + 12) != 0, in.u8(at + 16) != 0});
        }
        ui.grade = std::move(g);
        ++ui_version;
        return true;
    }
    case zc_grade_enchant_ack:
        ui.grade_result = EnchantUiState::GradeResult{in.u16(2), in.u16(4), in.u32(6)};
        if (in.u32(6) == 0) {
            // EnchantGrade.js onResult: the item's grade changes and its
            // refine goes back to 0; rathena sends no item packet for it.
            auto& e = extras[in.u16(2)];
            e.grade = std::uint8_t(in.u16(4));
            e.refine = 0;
        }
        ++ui_version;
        return true;
    case zc_grade_enchant_broadcast_result: {
        // EnchantGrade onBroadcast: msg 3718 / 3719 (announce colour #FFB563).
        static constexpr const char* letters[]{"", "D", "C", "B", "A"};
        const auto grade = in.u16(30);
        const std::string who = in.str(2, 24);
        const std::string what = name(in.u32(26)) + " " + (grade < 5 ? letters[grade] : "") + " 級";
        notice(in.u8(32) == 1 ? msg(3718, who + " 的 " + what + " 等級強化成功！")
                              : msg(3719, who + " 的 " + what + " 等級強化失敗"),
               {255, 181, 99, 255});
        return true;
    }
    case zc_open_reform_ui:
        ui.reform_open = true;
        ui.reform_item = in.u32(2);
        ui.reform_result.reset();
        ++ui_version;
        return true;
    case zc_item_reform_ack:
        ui.reform_result = in.u8(4);
        if (in.u8(4) == 0) notice(msg(0, "改造完成"), green);
        ++ui_version;
        return true;

    // --- Laphine (LaphineSys.js, LaphineUpg.js) --------------------------------
    case zc_random_combine_item_ui_open:
        ui.synthesis_open = true;
        ui.synthesis_box = in.u32(2);
        ui.synthesis_result.reset();
        ++ui_version;
        return true;
    case zc_ack_random_combine_item: {
        const auto r = in.u16(2);
        ui.synthesis_result = r;
        // LAPHINE_SYNTHESIS_SUCCESS 0, _AMOUNT 5, _ITEM 7 (clif.cpp).
        notice(r == 0 ? "合成完成" : r == 5 ? "材料數量不對" : "材料不符合條件", r == 0 ? green : red);
        if (r == 0) {
            // onSuccess closes and tells the server, which only then forgets
            // the window (sd->state.laphine_synthesis).
            synthesis_close();
        }
        ++ui_version;
        return true;
    }
    case zc_random_upgrade_item_ui_open:
        ui.upgrade_open = true;
        ui.upgrade_box = in.u32(2);
        ui.upgrade_result.reset();
        ++ui_version;
        return true;
    case zc_ack_random_upgrade_item: {
        const auto r = in.u16(2);
        ui.upgrade_result = r;
        notice(r == 0 ? "升級完成" : "升級失敗", r == 0 ? green : red);
        if (r == 0) upgrade_close();
        ++ui_version;
        return true;
    }

    // --- carts (CartDecoration.js) -------------------------------------------
    case zc_selectcart: {
        SelectCart s;
        s.identity = in.u32(4);
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        for (std::size_t at = 8; at < length; ++at) s.types.push_back(in.u8(at));
        if (s.types.empty()) s.types = {10, 11, 12}; // CartDecoration.onSelectCart fallback
        select_cart_offer = std::move(s);
        ++select_cart_version;
        return true;
    }
    default: return false;
    }
}

// --- requests ----------------------------------------------------------------

void ShopEnchantData::cash_open(std::uint32_t tab) {
    // CashShopIcon onClick (PACKETVER >= 20191224: CZ_SE_CASHSHOP_OPEN2), and
    // the item list once per session (MapEngine.js onMapReady sends it).
    if (!cash.list_asked) {
        cash.list_asked = true;
        for (auto& t : cash.tabs) t.clear();
        outbox_.push_back(Out(2, cz_pc_cash_point_itemlist).b);
    }
    outbox_.push_back(Out(6, cz_se_cashshop_open2).u32(2, tab).b);
}

void ShopEnchantData::cash_close() {
    outbox_.push_back(Out(2, cz_cash_shop_close).b);
    cash.open = false;
    ++cash_version;
}

void ShopEnchantData::cash_buy(const std::vector<BuyLine>& lines, std::uint32_t kafra) {
    if (lines.empty()) return;
    Out out(10 + 10 * lines.size(), cz_se_pc_buy_cashitem_list);
    out.u16(2, std::uint16_t(out.b.size())).u16(4, std::uint16_t(lines.size())).u32(6, kafra);
    for (std::size_t i = 0; i < lines.size(); ++i) {
        out.u32(10 + 10 * i, lines[i].item).u32(14 + 10 * i, lines[i].amount).u16(18 + 10 * i, lines[i].tab);
    }
    cash.results.clear();
    outbox_.push_back(std::move(out.b));
}

void ShopEnchantData::roulette_open() { outbox_.push_back(Out(2, cz_req_open_roulette).b); }

void ShopEnchantData::roulette_close() {
    outbox_.push_back(Out(2, cz_req_close_roulette).b);
    roulette.open = false;
    ++roulette_version;
}

void ShopEnchantData::roulette_spin() { outbox_.push_back(Out(2, cz_req_generate_roulette).b); }

void ShopEnchantData::roulette_claim(bool losing) {
    outbox_.push_back(Out(3, cz_recv_roulette_item).u8(2, losing ? 1 : 0).b);
}

void ShopEnchantData::enchant_random(std::uint16_t index) {
    outbox_.push_back(Out(12, cz_request_random_enchant).u64(2, ui.enchant_group).u16(10, index).b);
}

void ShopEnchantData::enchant_perfect(std::uint16_t index, std::uint32_t item) {
    outbox_.push_back(Out(16, cz_request_perfect_enchant).u64(2, ui.enchant_group).u16(10, index).u32(12, item).b);
}

void ShopEnchantData::enchant_upgrade(std::uint16_t index, std::uint16_t slot) {
    outbox_.push_back(Out(14, cz_request_upgrade_enchant).u64(2, ui.enchant_group).u16(10, index).u16(12, slot).b);
}

void ShopEnchantData::enchant_reset(std::uint16_t index) {
    outbox_.push_back(Out(12, cz_request_reset_enchant).u64(2, ui.enchant_group).u16(10, index).b);
}

void ShopEnchantData::enchant_close() {
    if (ui.enchant_open) outbox_.push_back(Out(2, cz_close_ui_enchant).b);
    ui.enchant_open = false;
    ui.enchant_result.reset();
    ++ui_version;
}

void ShopEnchantData::grade_select(std::uint16_t index) {
    ui.grade_result.reset();
    outbox_.push_back(Out(4, cz_grade_enchant_select_equipment).u16(2, index).b);
}

void ShopEnchantData::grade_request(std::uint16_t index, std::uint32_t material, std::uint32_t blessings) {
    ui.grade_result.reset();
    ++ui_version;
    outbox_.push_back(Out(14, cz_grade_enchant_request)
                          .u16(2, index)
                          .u32(4, material)
                          .u8(8, blessings ? 1 : 0)
                          .u32(9, blessings)
                          .u8(13, 0)
                          .b);
}

void ShopEnchantData::grade_close() {
    if (ui.grade_open) outbox_.push_back(Out(2, cz_grade_enchant_close_ui).b);
    ui.grade_open = false;
    ui.grade.reset();
    ui.grade_result.reset();
    ++ui_version;
}

void ShopEnchantData::reform(std::uint16_t index) {
    outbox_.push_back(Out(8, cz_item_reform).u32(2, ui.reform_item).u16(6, index).b);
}

void ShopEnchantData::reform_close() {
    if (ui.reform_open) outbox_.push_back(Out(2, cz_close_reform_ui).b);
    ui.reform_open = false;
    ++ui_version;
}

void ShopEnchantData::synthesis(const std::vector<std::pair<std::uint16_t, std::uint16_t>>& items) {
    Out out(8 + 4 * items.size(), cz_req_random_combine_item);
    out.u16(2, std::uint16_t(out.b.size())).u32(4, ui.synthesis_box);
    for (std::size_t i = 0; i < items.size(); ++i) out.u16(8 + 4 * i, items[i].first).u16(10 + 4 * i, items[i].second);
    outbox_.push_back(std::move(out.b));
}

void ShopEnchantData::synthesis_close() {
    if (ui.synthesis_open) outbox_.push_back(Out(2, cz_random_combine_item_ui_close).b);
    ui.synthesis_open = false;
    ++ui_version;
}

void ShopEnchantData::upgrade(std::uint16_t index) {
    outbox_.push_back(Out(8, cz_req_random_upgrade_item).u32(2, ui.upgrade_box).u16(6, index).b);
}

void ShopEnchantData::upgrade_close() {
    if (ui.upgrade_open) outbox_.push_back(Out(2, cz_random_upgrade_item_ui_close).b);
    ui.upgrade_open = false;
    ++ui_version;
}

void ShopEnchantData::change_cart(std::uint16_t type) {
    outbox_.push_back(Out(4, cz_req_changecart).u16(2, type).b);
}

void ShopEnchantData::select_cart(std::uint8_t type) {
    if (!select_cart_offer) return;
    outbox_.push_back(Out(7, cz_selectcart).u32(2, select_cart_offer->identity).u8(6, type).b);
    select_cart_offer.reset();
    ++select_cart_version;
}

void ShopEnchantData::guild_create(const std::string& name) {
    outbox_.push_back(ro::protocol::encode_guild_create(char_id, name));
}

void ShopEnchantData::guild_break(const std::string& name) {
    outbox_.push_back(ro::protocol::encode_guild_break(name));
}
