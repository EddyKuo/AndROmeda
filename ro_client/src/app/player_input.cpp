#include "app/player_input.hpp"

namespace client::player_input {

using game_api::Input;

std::optional<Input> act_of(std::uint16_t id) {
    switch (id) {
    case 0x035f: // CZ_REQUEST_MOVE2
    case 0x0361: // CZ_CHANGE_DIRECTION2: a click on the ground while sitting or with Shift
    case 0x0232: // CZ_REQUEST_MOVENPC: a companion's order
    case 0x0234: // CZ_REQUEST_MOVETOOWNER
        return Input::move;
    case 0x0437: // CZ_REQUEST_ACT2 (attack, sit, stand)
    case 0x0118: // CZ_CANCEL_LOCKON
    case 0x0233: // CZ_REQUEST_ACTNPC
        return Input::attack;
    case 0x0438: // CZ_USE_SKILL2
    case 0x0366: // CZ_USE_SKILL_TOGROUND2
    case 0x011b: // CZ_SELECT_WARPPOINT
    case 0x01ce: // CZ_SELECTAUTOSPELL
    case 0x0443: // CZ_SKILL_SELECT_RESPONSE
        return Input::skill;
    case 0x0439: // CZ_USE_ITEM2
    case 0x0362: // CZ_ITEM_PICKUP2
    case 0x0363: // CZ_ITEM_THROW2
    case 0x0998: // CZ_REQ_WEAR_EQUIP_V5
    case 0x00ab: // CZ_REQ_TAKEOFF_EQUIP
    case 0x012a: // CZ_REQ_CARTOFF
    case 0x0364: // CZ_MOVE_ITEM_FROM_BODY_TO_STORE2
    case 0x0365: // CZ_MOVE_ITEM_FROM_STORE_TO_BODY2
    case 0x0126: // CZ_MOVE_ITEM_FROM_BODY_TO_CART
    case 0x0127: // CZ_MOVE_ITEM_FROM_CART_TO_BODY
    case 0x0128: // CZ_MOVE_ITEM_FROM_STORE_TO_CART
    case 0x0129: // CZ_MOVE_ITEM_FROM_CART_TO_STORE
        return Input::item;
    case 0x0090: // CZ_CONTACTNPC
    case 0x00b8: // CZ_CHOOSE_MENU
    case 0x00b9: // CZ_REQ_NEXT_SCRIPT
    case 0x0143: // CZ_INPUT_EDITDLG
    case 0x01d5: // CZ_INPUT_EDITDLGSTR
    case 0x0146: // CZ_CLOSE_DIALOG
    case 0x00c5: // CZ_ACK_SELECT_DEALTYPE
    case 0x00c8: // CZ_PC_PURCHASE_ITEMLIST
    case 0x00c9: // CZ_PC_SELL_ITEMLIST
    case 0x09d4: // CZ_NPC_TRADE_QUIT
        return Input::dialog;

    // What the client asks for or answers by itself, or to fill a window.
    case 0x007d: // CZ_NOTIFY_ACTORINIT
    case 0x0360: // CZ_REQUEST_TIME2
    case 0x0b1c: // CZ_PING_LIVE
    case 0x02f1: // CZ_PROGRESS
    case 0x0368: // CZ_REQNAME2
    case 0x0369: // CZ_REQNAME_BYGID2
    case 0x00c1: // CZ_REQ_USER_COUNT
    case 0x014d: // CZ_REQ_GUILD_MENUINTERFACE
    case 0x014f: // CZ_REQ_GUILD_MENU
    case 0x0151: // CZ_REQ_GUILD_EMBLEM_IMG
    case 0x097c: // CZ_REQ_RANKING
    case 0x090a: // CZ_RANKING
    case 0x02d6: // CZ_EQUIPWIN_MICROSCOPE
    case 0x0a68: // CZ_OPEN_UI
    case 0x09ab: // CZ_REQ_BANKING_CHECK
    case 0x09b6: // CZ_REQ_OPEN_BANKING
    case 0x09b8: // CZ_REQ_CLOSE_BANKING
    case 0x0ac0: // CZ_OPEN_MAILBOX2
    case 0x0ac1: // CZ_REQ_REFRESH_MAIL_LIST2
    case 0x09e9: // CZ_CLOSE_MAILBOX
    case 0x09ea: // CZ_REQ_READ_MAIL
    case 0x08c9: // CZ_PC_CASH_POINT_ITEMLIST
    case 0x0b6d: // CZ_SE_CASHSHOP_OPEN2
    case 0x084a: // CZ_CASH_SHOP_CLOSE
    // Talk, gestures and settings.
    case 0x00f3: // CZ_REQUEST_CHAT
    case 0x0096: // CZ_WHISPER
    case 0x0108: // CZ_REQUEST_CHAT_PARTY
    case 0x017e: // CZ_GUILD_CHAT
    case 0x098d: // CZ_CLAN_CHAT
    case 0x00bf: // CZ_REQ_EMOTION
    case 0x01e7: // CZ_DORIDORI
    case 0x00cf: // CZ_SETTING_WHISPER_PC
    case 0x00d0: // CZ_SETTING_WHISPER_STATE
    case 0x00d3: // CZ_REQ_WHISPER_LIST
    case 0x02d8: // CZ_CONFIG
    case 0x02b6: // CZ_ACTIVE_QUEST
    case 0x0907: // CZ_INVENTORY_TAB
    case 0x0b21: // CZ_SHORTCUT_KEY_CHANGE2
    case 0x0b22: // CZ_SHORTCUTKEYBAR_ROTATE2
        return std::nullopt;
    default: return Input::other;
    }
}

std::optional<Input> act_between(const Hands& a, const Hands& b, const std::vector<std::uint16_t>& packets) {
    if (b.walk_held && !a.walk_held) return Input::move;
    constexpr std::uint16_t lock_off = 0x0118; // walking, casting and the rest drop the old target first
    std::optional<Input> found;
    bool dropped = false;
    for (const auto id : packets) {
        if (id == lock_off) {
            dropped = true;
            continue;
        }
        // The first one names the act: a click to attack may stand the character up.
        if (const auto act = act_of(id); act && (!found || *found == Input::other)) found = act;
    }
    if (found) return found;
    if (dropped) return Input::attack;
    if (a.gps != b.gps) return Input::move;
    if (b.aiming && a.aiming != b.aiming) return Input::skill;
    if (a.dialog_npc == b.dialog_npc && (a.dialog_choice != b.dialog_choice || a.dialog_input != b.dialog_input)) return Input::dialog;
    if (a.shop_mode != b.shop_mode || a.shop_total != b.shop_total) return Input::dialog;
    if (a.amount_prompts != b.amount_prompts || a.amount != b.amount || (b.dragging && !a.dragging)) return Input::item;
    return std::nullopt;
}

bool typing_now(bool chat_open, double last_key_ms, double now_ms) { return chat_open && now_ms - last_key_ms < typing_ms; }

} // namespace client::player_input
