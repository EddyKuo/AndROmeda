#pragma once

// The login and character-select steps one at a time, for a client that shows
// its own login form, server list and character screens (ro_client
// login_screen.cpp). ro::net::select_character (net.hpp) runs the same steps
// in one go. Packet layouts: rathena/src/common/packets.hpp compiled at
// PACKETVER 20260219 (Main); lengths match roBrowserLegacy
// src/Network/Packets/packets2025_len_main.js.

#include "ro/char_manage.hpp"
#include "ro/net.hpp"

#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <vector>

namespace ro::protocol {

enum CharSelectPacket : std::uint16_t {
    ch_make_char = 0x0a39,                // PACKETVER >= 20151001: name, slot, hair colour, style, job, sex
    hc_accept_makechar = 0x0b6f,          // PACKETVER_MAIN_NUM >= 20201007: one CHARACTER_INFO
    hc_refuse_makechar = 0x006e,
    ch_delete_char3_reserved = 0x0827,    // reserve a deletion (char_del_delay)
    hc_delete_char3_reserved = 0x0828,
    ch_delete_char3 = 0x0829,             // delete now, with the birth date YYMMDD
    hc_delete_char3 = 0x082a,
    ch_delete_char3_cancel = 0x082b,
    hc_delete_char3_cancel = 0x082c,
    hc_ack_charinfo_per_page = 0x0b72,
    ch_charlist_req = 0x09a1,
    hc_refuse_selectchar = 0x006c,        // same ID as HC_REFUSE_ENTER (rathena chclif_reject)
};

// HC_ACCEPT_ENTER2 (0x082d): slot counts (rathena chclif_mmo_send082d).
struct CharSlots {
    std::uint8_t normal = 0, premium = 0, billing = 0, producible = 0, total = 0;
};
[[nodiscard]] CharSlots decode_accept_enter2(std::span<const std::uint8_t> packet);

// HC_ACCEPT_ENTER (0x006b): total (MAX_CHARS) at offset 4, then premium start
// and end; 0 when the packet is too short.
[[nodiscard]] std::uint8_t decode_accept_enter_total(std::span<const std::uint8_t> packet);

// CHARACTER_INFO.DelRevDate (offset 158) of each character in HC_ACCEPT_ENTER,
// in the order decode_character_list returns them. With
// PACKETVER_CHAR_DELETEDATE it is the seconds left until the character may be
// deleted (negative once the time passed), 0 when no deletion is reserved
// (rathena/src/char/char.cpp char_mmo_char_tobuf).
[[nodiscard]] std::vector<std::int32_t> decode_delete_dates(std::span<const std::uint8_t> accept_enter);

// HC_ACCEPT_MAKECHAR (0x0b6f): the new character and its DelRevDate.
struct MadeCharacter {
    CharacterInfo info;
    std::int32_t delete_in = 0;
};
[[nodiscard]] MadeCharacter decode_made_character(std::span<const std::uint8_t> packet);

// CH_MAKE_CHAR (0x0a39, 36 bytes). sex: 0 female, 1 male (rathena SEX_*).
[[nodiscard]] Bytes encode_make_char(std::string_view name, std::uint8_t slot, std::uint16_t hair_color,
                                     std::uint16_t hair_style, std::uint32_t job, std::uint8_t sex);
[[nodiscard]] Bytes encode_delete_reserve(std::uint32_t char_id);
// birthdate: six digits YYMMDD, or empty (rathena accepts an empty one when
// the account has no birth date: char_clif.cpp chclif_delchar_check).
[[nodiscard]] Bytes encode_delete_now(std::uint32_t char_id, std::string_view birthdate);
[[nodiscard]] Bytes encode_delete_cancel(std::uint32_t char_id);
[[nodiscard]] Bytes encode_charlist_request();
// HC_CHARLIST_NOTIFY (0x09a0): the page count (char_list_pages.cpp).
// Throws ProtocolError when shorter than 6 bytes.
[[nodiscard]] std::uint32_t decode_charlist_notify(std::span<const std::uint8_t> packet);
// How many CH_CHARLIST_REQ to send for that count: at least 1, at most 96.
[[nodiscard]] std::uint32_t charlist_page_requests(std::uint32_t total);
// HC_ACK_CHARINFO_PER_PAGE (0x0b72) re-wrapped as an HC_ACCEPT_ENTER, for
// decode_character_list / decode_delete_dates / decode_list_addons. Throws
// ProtocolError when the length does not hold whole CHARACTER_INFO records.
[[nodiscard]] Bytes charinfo_page_as_list(std::span<const std::uint8_t> packet);

// HC_DELETE_CHAR3_RESERVED / HC_DELETE_CHAR3 / HC_DELETE_CHAR3_CANCEL.
struct DeleteAnswer {
    std::uint32_t char_id = 0;
    std::int32_t result = 0;
    std::int32_t seconds = 0; // HC_DELETE_CHAR3_RESERVED only: seconds until the deletion is allowed
};
[[nodiscard]] DeleteAnswer decode_delete_answer(std::span<const std::uint8_t> packet);

// AC_REFUSE_LOGIN (0x083e): error code and unblock_time[20].
struct LoginRefusal {
    std::uint32_t error = 0;
    std::string unblock_time;
};
[[nodiscard]] LoginRefusal decode_login_refusal(std::span<const std::uint8_t> packet);

} // namespace ro::protocol

namespace ro::net {

// Why a step ended, as data the screen can turn into a message.
struct Refusal {
    enum class Source {
        connect,        // the TCP connection failed
        timeout,        // no answer
        login_refused,  // AC_REFUSE_LOGIN: code, unblock_time
        banned,         // SC_NOTIFY_BAN: code
        char_refused,   // HC_REFUSE_ENTER: code
        no_char_server, // AC_ACCEPT_LOGIN without servers
        pincode,        // the PIN step failed or was cancelled
        other,
    };
    Source source = Source::other;
    std::uint32_t code = 0;
    std::string unblock_time;
};

class RefusedError : public NetError {
public:
    RefusedError(const std::string& what, Refusal refusal) : NetError(what), refusal(std::move(refusal)) {}
    Refusal refusal;
};

// The login server step (packet document §2): CA_LOGIN and its answer.
// Throws RefusedError.
[[nodiscard]] protocol::LoginAccepted login(const Account& account, const protocol::PacketLengths& lengths,
                                            const Log& log = {}, const Log& trace = {});

// One character on the select screen.
struct CharEntry {
    protocol::CharacterInfo info;
    // When a deletion is reserved: the moment it may be carried out.
    std::optional<Clock::time_point> delete_at;
    // Rename and slot-move counts (char_manage.hpp).
    protocol::CharAddons addons;
};

// A char server connection kept open while the character screen is shown.
class CharSession {
public:
    CharSession(protocol::LoginAccepted login, protocol::CharServer server, const protocol::PacketLengths& lengths,
                Log trace = {});

    // Connects, sends CH_ENTER and waits for the list and the PIN state,
    // answering PIN requests with account.pincode / ask_pincode(_keypad)
    // (same rules as select_character). Blocking; throws RefusedError.
    void enter(const Account& account, const Log& log = {});

    [[nodiscard]] const std::vector<CharEntry>& characters() const { return characters_; }
    [[nodiscard]] const protocol::CharSlots& slots() const { return slots_; }
    // Slots the account may use (HC_ACCEPT_ENTER2 producible, else 9).
    [[nodiscard]] int usable_slots() const;
    [[nodiscard]] const protocol::LoginAccepted& login() const { return login_; }
    [[nodiscard]] const protocol::CharServer& server() const { return server_; }
    [[nodiscard]] const std::string& pincode() const { return pincode_; }

    // Requests; answers arrive through poll().
    void make_char(std::string_view name, std::uint8_t slot, std::uint16_t hair_style, std::uint16_t hair_color,
                   std::uint32_t job, std::uint8_t sex);
    void reserve_delete(std::uint32_t char_id);
    void delete_now(std::uint32_t char_id, std::string_view birthdate);
    void cancel_delete(std::uint32_t char_id);
    void select(const protocol::CharacterInfo& character);
    // CH_REQ_CHANGE_CHARACTERNAME / CH_REQ_CHANGE_CHARACTER_SLOT (char_manage.hpp).
    void rename(std::uint32_t char_id, std::string_view new_name);
    void move_slot(std::uint16_t from, std::uint16_t to, std::uint16_t remaining);

    struct Event {
        enum class Type {
            list,             // HC_ACCEPT_ENTER again (after a deletion): characters() changed
            made,             // HC_ACCEPT_MAKECHAR: character added (info)
            make_refused,     // HC_REFUSE_MAKECHAR: code
            delete_reserved,  // HC_DELETE_CHAR3_RESERVED: code (1 ok), char_id, seconds
            deleted,          // HC_DELETE_CHAR3: code (1 ok), char_id
            delete_cancelled, // HC_DELETE_CHAR3_CANCEL: code (1 ok), char_id
            zone,             // HC_NOTIFY_ZONESVR: ticket() is ready
            select_refused,   // HC_REFUSE_ENTER after CH_SELECT_CHAR: code
            map_unavailable,  // HC_NOTIFY_ACCESSIBLE_MAPNAME
            banned,           // SC_NOTIFY_BAN: code
            closed,           // the connection dropped
            renamed,          // HC_ACK_CHANGE_CHARACTERNAME: code (0 ok); a list follows on success
            slot_moved,       // HC_ACK_CHANGE_CHARACTER_SLOT: code (0 ok), seconds = moves left
        };
        Type type = Type::list;
        std::int32_t code = 0;
        std::uint32_t char_id = 0;
        std::int32_t seconds = 0;
        protocol::CharacterInfo info;
    };
    // Packets received since the last call; never blocks. Sends CH_PING every
    // 10 seconds (rathena drops idle char sessions after stall_time).
    [[nodiscard]] std::vector<Event> poll();

    // After a zone event: everything the map server needs.
    [[nodiscard]] Ticket ticket() const;

private:
    // The char-server connection; NetError when there is none (never
    // entered, or poll() saw it close). review ro_core#40.
    Connection& link();
    void apply_list(std::span<const std::uint8_t> packet);
    // final-polish: one HC_ACK_CHARINFO_PER_PAGE, merged by slot (char_list_pages.cpp).
    void apply_page(std::span<const std::uint8_t> packet);

    protocol::LoginAccepted login_;
    protocol::CharServer server_;
    const protocol::PacketLengths* lengths_;
    Log trace_;
    std::unique_ptr<Connection> connection_;
    std::vector<CharEntry> characters_;
    protocol::CharSlots slots_;
    std::uint8_t total_slots_ = 0;
    std::string pincode_;
    std::optional<protocol::CharacterInfo> selected_;
    std::optional<protocol::ZoneServer> zone_;
    Clock::time_point next_ping_{};
};

} // namespace ro::net
