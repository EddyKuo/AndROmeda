#pragma once

#include "windows/shop_enchant_db.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// What the server tells the client for the cash shop, the roulette, the
// enchant / enchant grade / item reform / Laphine windows, the cart change
// and cart decoration choices, the vending report and the guild create /
// disband dialog, and the requests those windows send.
//
// Packets at PACKETVER 20260219 (Main); layouts from rathena
// src/map/packets.hpp and packets_struct.hpp, senders and parsers in
// src/map/clif.cpp (named next to each opcode). None of the client→server
// opcodes here is redefined later in clif_packetdb.hpp or shuffled in
// clif_shuffle.hpp at this version. roBrowserLegacy counterparts:
// src/UI/Components/{CashShop,CashShopIcon,Roulette,Enchant,EnchantGrade,
// ItemReform,LaphineSys,LaphineUpg,ChangeCart,CartDecoration,VendingReport,
// GuildCompanion}/*.js and src/Engine/MapEngine/{CashShop,Roulette,UIOpen}.js.
// The windows are in cash_shop_window.hpp, enchant_window.hpp,
// laphine_window.hpp and cart_windows.hpp.
namespace shop_enchant {

// --- cash shop -------------------------------------------------------------
inline constexpr std::uint16_t cz_se_cashshop_open2 = 0x0b6d, // <tab>.L (clif_parse_cashshop_open_request reads OPEN2 from 20191224)
    zc_se_cashshop_open = 0x0b6e,                             // <cash>.L <kafra>.L <tab>.L (clif_cashshop_open)
    cz_cash_shop_close = 0x084a,                              // clif_parse_cashshop_close (no answer)
    cz_pc_cash_point_itemlist = 0x08c9,                       // clif_parse_cashshop_list_request (once per login)
    zc_ack_scheduler_cashitem = 0x08ca,                       // len.W count.W tab.W {item.L price.L}* (clif_cashshop_list)
    cz_se_pc_buy_cashitem_list = 0x0848,                      // len.W count.W kafra.L {item.L amount.L tab.W}*
    zc_se_pc_buy_cashitem_result = 0x0849,                    // item.L result.W cash.L kafra.L (clif_cashshop_result)
    zc_notify_bargain_sale_selling = 0x09b2,                  // item.L remaining seconds.L
    zc_notify_bargain_sale_close = 0x09b3,                    // item.L
    zc_ack_count_bargain_sale_item = 0x09c4;                  // item.L amount.L

// --- roulette --------------------------------------------------------------
inline constexpr std::uint16_t cz_req_open_roulette = 0x0a19, // clif_parse_roulette_open
    zc_ack_open_roulette = 0x0a1a,     // result.B serial.L step.B idx.B bonus.L gold.L silver.L bronze.L (clif_roulette_open)
    cz_req_roulette_info = 0x0a1b,     // clif_parse_roulette_info
    zc_ack_roulette_info = 0x0a1c,     // len.W serial.L {row.W pos.W item.L count.W pad.W}* (clif_roulette_info)
    cz_req_close_roulette = 0x0a1d,    // clif_parse_roulette_close (no answer)
    cz_req_generate_roulette = 0x0a1f, // clif_parse_roulette_generate
    zc_ack_generate_roulette = 0x0a20, // result.B step.W idx.W bonus.L gold.L silver.L bronze.L
    cz_recv_roulette_item = 0x0a21,    // condition.B (clif_parse_roulette_item)
    zc_recv_roulette_item = 0x0a22;    // result.B bonus.L (clif_roulette_recvitem_ack)

// --- enchant / enchant grade / item reform (ZC_UI_OPEN types: clif.hpp out_ui_type)
inline constexpr std::uint16_t zc_ui_open = 0x0ae2, // type.B data.L (clif_ui_open; 8 = enchant grade)
    zc_ui_open_v3 = 0x0b9a,                          // type.B data.Q (clif_enchantwindow_open; 10 = enchant)
    cz_grade_enchant_select_equipment = 0x0b59,      // index.W (clif_parse_enchantgrade_add)
    zc_grade_enchant_material_list = 0x0b5a,         // clif_enchantgrade_add
    cz_grade_enchant_request = 0x0b5b,               // index.W material.L blessing.B blessing amount.L protect.B
    cz_grade_enchant_close_ui = 0x0b5c,
    zc_grade_enchant_ack = 0x0b5d,                   // index.W grade.W result.L (clif_enchantgrade_result)
    zc_grade_enchant_broadcast_result = 0x0b5e,      // name.24B item.L grade.W status.B (clif_enchantgrade_announce)
    zc_open_reform_ui = 0x0b8f,                      // item.L (clif_item_reform_open)
    cz_close_reform_ui = 0x0b90,
    cz_item_reform = 0x0b91,                         // opener item.L index.W (clif_parse_item_reform_start)
    zc_item_reform_ack = 0x0b92,                     // index.W result.B (only 0 is ever sent)
    cz_request_random_enchant = 0x0b9b,              // group.Q index.W
    cz_request_perfect_enchant = 0x0b9c,             // group.Q index.W enchant item.L
    cz_request_upgrade_enchant = 0x0b9d,             // group.Q index.W slot.W
    cz_request_reset_enchant = 0x0b9e,               // group.Q index.W
    zc_response_enchant = 0x0b9f,                    // msg.L item.L (clif_enchantwindow_result)
    cz_close_ui_enchant = 0x0ba0;
inline constexpr std::uint8_t ui_enchantgrade = 8, ui_enchant = 10;
// msgstringtable lines rathena sends in ZC_RESPONSE_ENCHANT (clif.hpp).
inline constexpr std::uint32_t msi_enchant_success = 3857, msi_enchant_failed = 3858;

// --- Laphine ---------------------------------------------------------------
inline constexpr std::uint16_t zc_random_combine_item_ui_open = 0x0a4e, // item.L (clif_laphine_synthesis_open)
    cz_req_random_combine_item = 0x0a4f,                                // len.W item.L {index.W count.W}*
    zc_ack_random_combine_item = 0x0a50,                                // result.W (0 ok, 5 amount, 7 item)
    cz_random_combine_item_ui_close = 0x0a70,
    zc_random_upgrade_item_ui_open = 0x0ab4,                            // item.L (clif_laphine_upgrade_open)
    cz_random_upgrade_item_ui_close = 0x0ab5,
    cz_req_random_upgrade_item = 0x0ab6,                                // item.L index.W
    zc_ack_random_upgrade_item = 0x0ab7;                                // result.W (0 ok, 1 failed)

// --- carts -----------------------------------------------------------------
inline constexpr std::uint16_t cz_req_changecart = 0x01af, // num.W (clif_parse_ChangeCart)
    zc_selectcart = 0x097f,                                // len.W identity.L types.B* (clif_SelectCart)
    cz_selectcart = 0x0980;                                // identity.L type.B (clif_parse_SelectCart)

// --- items (only looked at: cards, options and grade of bag items) ---------
inline constexpr std::uint16_t zc_inventory_itemlist_equip = 0x0b39, zc_item_pickup_ack = 0x0b41,
    zc_change_item_option = 0x0b43, zc_ack_itemrefining = 0x0188;

// rathena skill IDs (db/re/skill_db.yml): MC_CHANGECART 154, MC_CARTDECORATE 2544.
inline constexpr std::uint16_t mc_changecart = 154, mc_cartdecorate = 2544;

} // namespace shop_enchant

struct CashItem {
    std::uint32_t item = 0;
    std::uint32_t price = 0;
};

struct CashShopState {
    bool open = false;
    bool list_asked = false;          // CZ_PC_CASH_POINT_ITEMLIST went out this session
    std::uint32_t cash = 0, kafra = 0;
    std::array<std::vector<CashItem>, 9> tabs; // rathena CASHSHOP_TAB_NEW .. CASHSHOP_TAB_SALE
    struct Sale {
        std::uint32_t remaining_s = 0;
        std::uint32_t amount = 0;
    };
    std::map<std::uint32_t, Sale> sales;
    struct Result {
        std::uint32_t item = 0;
        std::uint16_t code = 0;
    };
    std::vector<Result> results;      // ZC_SE_PC_BUY_CASHITEM_RESULT since the last purchase
};

struct RouletteState {
    bool open = false;
    std::uint8_t step = 0, idx = 0xff;
    std::uint32_t bonus = 0;
    std::int32_t gold = 0, silver = 0, bronze = 0;
    struct Slot {
        std::uint16_t row = 0, pos = 0;
        std::uint32_t item = 0;
        std::uint16_t count = 0;
    };
    std::vector<Slot> grid;
    // Last spin (ZC_ACK_GENERATE_ROULETTE) and claim (ZC_RECV_ROULETTE_ITEM).
    struct Spin {
        std::uint8_t result = 0;
        std::uint16_t step = 0, idx = 0;
        unsigned serial = 0;
    };
    std::optional<Spin> spin;
    std::optional<std::uint8_t> claimed;
};

// ZC_GRADE_ENCHANT_MATERIAL_LIST.
struct GradeMaterials {
    std::int16_t index = -1;
    std::int32_t chance = 0; // percent
    struct Blessing {
        std::int32_t item = 0, amount = 0, max = 0, bonus = 0;
    } blessing;
    std::int32_t protect_item = 0, protect_amount = 0;
    struct Material {
        std::int32_t item = 0, amount = 0, zeny = 0;
        bool downgrade = false, breakable = false;
    };
    std::vector<Material> materials;
};

struct EnchantUiState {
    // Enchant (ZC_UI_OPEN_V3 type 10).
    bool enchant_open = false;
    std::uint64_t enchant_group = 0;
    std::optional<std::pair<std::uint32_t, std::uint32_t>> enchant_result; // msg, new enchant item
    // Enchant grade (ZC_UI_OPEN type 8).
    bool grade_open = false;
    std::optional<GradeMaterials> grade;
    struct GradeResult {
        std::uint16_t index = 0, grade = 0;
        std::uint32_t result = 0;
    };
    std::optional<GradeResult> grade_result;
    // Item reform (ZC_OPEN_REFORM_UI).
    bool reform_open = false;
    std::uint32_t reform_item = 0;
    std::optional<std::uint8_t> reform_result;
    // Laphine synthesis / upgrade.
    bool synthesis_open = false, upgrade_open = false;
    std::uint32_t synthesis_box = 0, upgrade_box = 0;
    std::optional<std::uint16_t> synthesis_result, upgrade_result;
};

// What the bag lists do not keep: cards, option count and grade by bag
// index (from ZC_INVENTORY_ITEMLIST_EQUIP, ZC_ITEM_PICKUP_ACK and
// ZC_CHANGE_ITEM_OPTION).
struct ItemExtra {
    std::array<std::uint32_t, 4> cards{};
    int options = 0;
    std::uint8_t grade = 0;
    // The refine level when one of these packets carried it (-1: use the
    // bag's own value). ro_core's ZC_ITEM_PICKUP_ACK decode leaves refine 0.
    int refine = -1;
};

struct VendingSale {
    std::uint32_t item = 0;
    std::uint16_t amount = 0;
    std::uint32_t buyer = 0; // char id
    std::uint32_t date = 0;  // unix seconds
    std::int32_t zeny = 0;
    std::string buyer_name; // live-verify: the buyer's name when the sale came in (empty if out of sight)
};

class ShopEnchantData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Every packet passes here first (only reads the item packets above).
    void observe(std::span<const std::uint8_t> packet);
    // Returns true when the packet was one of this class's.
    bool handle(std::span<const std::uint8_t> packet);

    // --- cash shop (CashShop.js, CashShopIcon.js) ---
    void cash_open(std::uint32_t tab = 0);
    void cash_close();
    // CZ_SE_PC_BUY_CASHITEM_LIST: (item, amount, tab) lines, kafra points used.
    struct BuyLine {
        std::uint32_t item = 0, amount = 0;
        std::uint16_t tab = 0;
    };
    void cash_buy(const std::vector<BuyLine>& lines, std::uint32_t kafra);

    // --- roulette (Roulette.js) ---
    void roulette_open();
    void roulette_close();
    void roulette_spin();
    void roulette_claim(bool losing);

    // --- enchant / grade / reform ---
    void enchant_random(std::uint16_t index);
    void enchant_perfect(std::uint16_t index, std::uint32_t item);
    void enchant_upgrade(std::uint16_t index, std::uint16_t slot);
    void enchant_reset(std::uint16_t index);
    void enchant_close();
    void grade_select(std::uint16_t index);
    void grade_request(std::uint16_t index, std::uint32_t material, std::uint32_t blessings);
    void grade_close();
    void grade_clear() { ui.grade.reset(); ++ui_version; }
    void reform(std::uint16_t index);
    void reform_close();

    // --- Laphine ---
    void synthesis(const std::vector<std::pair<std::uint16_t, std::uint16_t>>& items);
    void synthesis_close();
    void upgrade(std::uint16_t index);
    void upgrade_close();

    // --- carts ---
    void change_cart(std::uint16_t type);
    void select_cart(std::uint8_t type);
    // Called by main.cpp when the hero uses MC_CHANGECART (Skill.js
    // onUseSkill → ChangeCart.onChangeCartSkill).
    void change_cart_skill() {
        ++change_cart_asked;
    }

    // --- vending report (main.cpp at ZC_DELETEITEM_FROM_MCSTORE2) ---
    void vending_sold(const VendingSale& sale) {
        vending_sales.push_back(sale);
        ++vending_version;
    }

    // --- guild create / disband (GuildCompanion.js) ---
    void guild_create(const std::string& name);
    void guild_break(const std::string& name);

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    void notice(std::string text, ro::Rgba color = {200, 220, 255, 255}) {
        notices_.push_back({std::move(text), color});
    }
    // msgstringtable id → text: twRO's file reads as U+FFFD on these lines
    // (WindowData::msg), so the wording is this project's own; the id only
    // documents the source.
    [[nodiscard]] static std::string msg(std::size_t id, const std::string& text) {
        (void)id;
        return text;
    }

    // Set by the caller every frame (main.cpp window_context).
    std::int64_t zeny = 0;
    int base_level = 0;
    bool has_cart = false;
    int cart_type = 0;
    bool vending = false; // own shop open
    std::uint32_t char_id = 0, account_id = 0;
    std::string guild_name;
    bool guild_master = false, in_guild = false;
    bool chat_room = false;
    std::function<std::string(std::uint32_t)> item_name;
    std::function<std::string(std::uint32_t)> char_name; // by char id; may return empty

    ShopEnchantDb db;
    CashShopState cash;
    unsigned cash_version = 0;
    RouletteState roulette;
    unsigned roulette_version = 0;
    EnchantUiState ui;
    unsigned ui_version = 0;
    std::map<std::uint16_t, ItemExtra> extras;
    [[nodiscard]] ItemExtra extra(std::uint16_t index) const {
        const auto found = extras.find(index);
        return found == extras.end() ? ItemExtra{} : found->second;
    }
    // ZC_SELECTCART (CartDecoration.onSelectCart).
    struct SelectCart {
        std::uint32_t identity = 0;
        std::vector<std::uint8_t> types;
    };
    std::optional<SelectCart> select_cart_offer;
    unsigned select_cart_version = 0;
    unsigned change_cart_asked = 0;
    std::vector<VendingSale> vending_sales;
    unsigned vending_version = 0;

private:
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    unsigned spins_ = 0;
};
