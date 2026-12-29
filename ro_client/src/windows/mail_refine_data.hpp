#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// What the server tells the client for the RODEX mail box and the refine UI
// (2016+ "renewal" refining window), and the requests those windows send.
// Packets at PACKETVER 20260219 (Main); layouts from rathena
// src/map/packets_struct.hpp and the senders in src/map/clif.cpp
// (clif_Mail_*, clif_mail_*, clif_refineui_*), client→server opcodes checked
// against the compiled packet table (clif_packetdb.hpp + clif_shuffle.hpp,
// last definition wins). roBrowserLegacy counterparts:
// src/Engine/MapEngine/Rodex.js, src/UI/Components/Rodex/*.js and
// src/UI/Components/Refine/Refine.js. The windows are in mail_window.hpp and
// refine_window.hpp.
namespace mail_refine {

// --- RODEX ---------------------------------------------------------------
inline constexpr std::uint16_t zc_notify_unreadmail = 0x09e7, // clif_Mail_new (rodexicon)
    cz_open_mailbox2 = 0x0ac0,          // <mail id>.Q <unknown>.16B (clif_parse_Mail_refreshinbox)
    cz_refresh_mail_list2 = 0x0ac1,     // same layout; forces a reload from the char server
    cz_close_mailbox = 0x09e9,          // clif_parse_dull
    zc_ack_mail_list3 = 0x0ac2,         // clif_Mail_refreshinbox (PACKETVER >= 20170419)
    cz_req_read_mail = 0x09ea,          // <tab>.B <mail id>.Q
    zc_ack_read_rodex = 0x0b63,         // clif_Mail_read
    cz_req_zeny_from_mail = 0x09f1,     // <mail id>.Q <tab>.B
    zc_ack_zeny_from_mail = 0x09f2,     // <mail id>.Q <tab>.B <result>.B
    cz_req_item_from_mail = 0x09f3,     // <mail id>.Q <tab>.B
    zc_ack_item_from_mail = 0x09f4,     // <mail id>.Q <tab>.B <result>.B
    cz_req_delete_mail = 0x09f5,        // <tab>.B <mail id>.Q
    zc_ack_delete_mail = 0x09f6,        // <tab>.B <mail id>.Q (success only)
    cz_req_open_write_mail = 0x0a08,    // <receiver>.24B
    zc_ack_open_write_mail = 0x0a12,    // <receiver>.24B <result>.B
    cz_req_cancel_write_mail = 0x0a03,
    cz_req_add_item_to_mail = 0x0a04,   // <index>.W <count>.W
    zc_ack_add_item_rodex = 0x0b3f,     // clif_Mail_setattachment
    cz_req_remove_item_mail = 0x0a06,   // <index>.W <count>.W
    zc_ack_remove_item_mail = 0x0a07,   // <result>.B <index>.W <count>.W <weight>.W
    cz_checkname2 = 0x0b97,             // <name>.24B <own char>.B
    zc_checkname = 0x0a51,              // <char id>.L <class>.W <base level>.W <name>.24B
    cz_req_write_mail2 = 0x0a6e,        // clif_parse_Mail_send
    zc_write_mail_result = 0x09ed;      // <result>.B (rathena mail_send_result)

// --- refine UI -----------------------------------------------------------
inline constexpr std::uint16_t zc_open_refining_ui = 0x0aa0, // clif_refineui_open
    cz_refining_select_item = 0x0aa1,                         // <index>.W
    zc_refining_material_list = 0x0aa2,                       // clif_refineui_info
    cz_req_refining = 0x0aa3,                                 // <index>.W <material>.L <blessing>.B
    cz_close_refining_ui = 0x0aa4,
    zc_broadcast_itemrefining_result = 0x0ada,                // clif_broadcast_refine_result
    zc_ack_itemrefining = 0x0188;                             // clif_refine (also read by WindowData)

// rathena db item id of Blacksmith's Blessing (itemdb.hpp
// ITEMID_BLACKSMITH_BLESSING; roBrowserLegacy Refine.js BSB_ITID).
inline constexpr std::uint32_t blacksmith_blessing = 6635;
// rathena conf/battle/misc.conf: mail_attachment_price 2500, mail_zeny_fee 2
// (percent), mail_attachment_weight 2000; roBrowserLegacy WriteRodex.js
// updateTax uses the same numbers.
inline constexpr std::int64_t mail_item_fee = 2500, mail_zeny_fee_percent = 2, mail_weight_limit = 2000;
// rathena common/mmo.hpp (PACKETVER >= 20150513): MAIL_MAX_ITEM 5,
// MAIL_TITLE_LENGTH 40, MAIL_BODY_LENGTH 500 (bytes, with the NUL).
inline constexpr std::size_t mail_max_items = 5, mail_title_bytes = 40, mail_body_bytes = 500;

} // namespace mail_refine

// One line of the mail list (ZC_ACK_MAIL_LIST3 entry).
struct MailSummary {
    std::uint8_t tab = 0;   // openType: 0 normal, 1 account, 2 returned (rathena mail_inbox_type)
    std::uint64_t id = 0;
    bool read = false;
    std::uint8_t type = 0;  // rathena mail_type bits: 2 zeny, 4 item, 8 from an NPC
    std::string sender, title;
    std::uint32_t expire_s = 0; // seconds until the server deletes or returns it
    bool deleted = false;       // ZC_ACK_DELETE_MAIL arrived (Rodex.updateDeletedMailContent)
};

// An item inside a mail (ZC_ACK_READ_RODEX sub) or on a mail being written
// (ZC_ACK_ADD_ITEM_RODEX).
struct MailItem {
    std::uint16_t index = 0; // bag index (written mails only)
    std::uint16_t count = 0;
    std::uint32_t item_id = 0;
    std::uint8_t type = 0, refine = 0, grade = 0;
    bool identified = true, damaged = false;
    std::array<std::uint32_t, 4> cards{};
    ro::protocol::ItemOptions options{};
};

struct OpenedMail {
    bool known = false;
    std::uint8_t tab = 0;
    std::uint64_t id = 0;
    std::string sender, title, body;
    std::int64_t zeny = 0;
    std::vector<MailItem> items;
};

struct MailDraft {
    bool open = false;
    std::string receiver;       // the name the server echoed in ZC_ACK_OPEN_WRITE_MAIL
    struct Receiver {
        std::uint32_t char_id = 0;
        std::uint16_t job = 0, level = 0;
        std::string name;
    };
    std::optional<Receiver> checked; // ZC_CHECKNAME with a char id (WriteRodex.characterInfo)
    std::vector<MailItem> items;
    std::uint16_t weight = 0;        // what the server counts against mail_attachment_weight
};

struct RefineMaterial {
    std::uint32_t item_id = 0;
    std::uint8_t chance = 0; // percent
    std::int32_t zeny = 0;
};

struct RefineState {
    bool open = false;
    std::optional<std::uint16_t> index;      // the item in the window (ZC_REFINING_MATERIAL_LIST)
    std::vector<RefineMaterial> materials;
    std::uint8_t blessing = 0;               // Blacksmith's Blessings that may be added
    std::optional<std::uint16_t> result;     // last ZC_ACK_ITEMREFINING result while open
    bool cannot_refine = false;              // a list with no materials (msg 2970)
    unsigned materials_seen = 0;             // counts material lists
};

class MailRefineData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Returns true when the packet was one of the above. ZC_ACK_ITEMREFINING
    // is only looked at (returns false) so WindowData still applies it.
    bool handle(std::span<const std::uint8_t> packet);

    // --- RODEX requests (Rodex.js) ---
    void open_mailbox();
    void refresh_mailbox();
    void close_mailbox();
    void read(const MailSummary& mail);
    void take_zeny(std::uint8_t tab, std::uint64_t id);
    void take_items(std::uint8_t tab, std::uint64_t id);
    void remove(std::uint8_t tab, std::uint64_t id);
    void open_write(const std::string& receiver);
    void cancel_write();
    void add_item(std::uint16_t index, std::uint16_t count);
    void remove_item(std::uint16_t index, std::uint16_t count);
    void check_name(const std::string& name);
    // CZ_REQ_WRITE_MAIL2; title and body are cut to the server's byte limits.
    void send_mail(const std::string& receiver, std::int64_t zeny, const std::string& title,
                   const std::string& body);

    // --- refine UI requests (Refine.js) ---
    void refine_select(std::uint16_t index);
    void refine(std::uint16_t index, std::uint32_t material, std::uint8_t blessing);
    void refine_close();
    void refine_clear_item(); // the item was taken out of the window (onRemoveItem)
    // The server has ended it by itself (a map change): gone without a word to it.
    void refine_drop();

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }

    // Set by the caller every frame (ro_client main.cpp window_context).
    std::int64_t zeny = 0;
    std::string self_name;

    bool unread = false;          // ZC_NOTIFY_UNREADMAIL (RodexIcon)
    unsigned unread_version = 0;
    std::vector<MailSummary> mails;
    unsigned list_version = 0;
    OpenedMail opened;
    unsigned opened_version = 0;
    MailDraft draft;
    unsigned draft_version = 0;
    // Results the mail windows react to (cleared by them).
    std::optional<std::uint8_t> sent_result;
    RefineState refine_state;
    unsigned refine_version = 0;
    unsigned refine_lists = 0; // every material list of this session, over all openings

    // Text of a notice: roBrowserLegacy takes it from msgstringtable line id
    // (named by its MSI_ key in twRO's data/msgstringtable.csv). Those lines
    // read as U+FFFD in twRO's file (as WindowData::msg notes), so the
    // wording here is this project's own; id only documents the source.
    [[nodiscard]] static std::string msg(std::size_t id, const std::string& text) {
        (void)id;
        return text;
    }

    // Item names for notices (set by the caller; may be empty).
    std::function<std::string(std::uint32_t)> item_name;

    // A line for the chat box.
    void notice(std::string text, ro::Rgba color = {200, 220, 255, 255}) {
        notices_.push_back({std::move(text), color});
    }

private:
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
};
