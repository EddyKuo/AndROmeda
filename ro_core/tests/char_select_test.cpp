// Byte layouts of the character-screen packets (ro/char_select.hpp), against
// rathena/src/common/packets.hpp compiled at PACKETVER 20260219.
#include "ro/char_select.hpp"
#include "ro/net.hpp"

#include <cstring>
#include <iostream>
#include <stdexcept>
#include <string>

namespace {

using namespace ro::protocol;

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

void put16(Bytes& b, std::size_t at, std::uint16_t v) {
    b[at] = std::uint8_t(v);
    b[at + 1] = std::uint8_t(v >> 8);
}
void put32(Bytes& b, std::size_t at, std::uint32_t v) {
    put16(b, at, std::uint16_t(v));
    put16(b, at + 2, std::uint16_t(v >> 16));
}

// One CHARACTER_INFO (175 bytes) with the fields the screens read.
Bytes character(std::uint32_t id, const std::string& name, std::uint8_t slot, std::int32_t del_rev_date) {
    Bytes c(character_info_size);
    put32(c, 0, id);
    put16(c, 84, 0);  // job
    put16(c, 86, 5);  // head
    put16(c, 92, 12); // level
    std::memcpy(c.data() + 108, name.data(), name.size());
    c[138] = slot;
    std::memcpy(c.data() + 142, "prontera.gat", 12);
    put32(c, 158, std::uint32_t(del_rev_date));
    c[174] = 1;
    return c;
}

void test_make_char() {
    const auto b = encode_make_char("Abcd", 3, 7, 12, 0, 1);
    require(b.size() == 36, "CH_MAKE_CHAR is 36 bytes");
    require(b[0] == 0x39 && b[1] == 0x0a, "CH_MAKE_CHAR id 0x0a39");
    require(std::string(reinterpret_cast<const char*>(b.data() + 2)) == "Abcd", "name at 2");
    require(b[26] == 3, "slot at 26");
    require(b[27] == 7 && b[28] == 0, "hair colour at 27");
    require(b[29] == 12 && b[30] == 0, "hair style at 29");
    require(b[31] == 0 && b[35] == 1, "job at 31, sex at 35");
}

void test_delete_packets() {
    const auto reserve = encode_delete_reserve(150001);
    require(reserve.size() == 6 && reserve[0] == 0x27 && reserve[1] == 0x08, "CH_DELETE_CHAR3_RESERVED");
    const auto now = encode_delete_now(150001, "901231");
    require(now.size() == 12 && now[0] == 0x29 && now[6] == '9' && now[11] == '1', "CH_DELETE_CHAR3 with birth date");
    const auto empty = encode_delete_now(150001, "");
    require(empty[6] == 0 && empty[11] == 0, "CH_DELETE_CHAR3 with an empty birth date");
    const auto cancel = encode_delete_cancel(150001);
    require(cancel.size() == 6 && cancel[0] == 0x2b, "CH_DELETE_CHAR3_CANCEL");

    Bytes reserved(14);
    put16(reserved, 0, hc_delete_char3_reserved);
    put32(reserved, 2, 150001);
    put32(reserved, 6, 1);
    put32(reserved, 10, 86400);
    const auto answer = decode_delete_answer(reserved);
    require(answer.char_id == 150001 && answer.result == 1 && answer.seconds == 86400, "HC_DELETE_CHAR3_RESERVED");
    Bytes deleted(10);
    put16(deleted, 0, hc_delete_char3);
    put32(deleted, 2, 150001);
    put32(deleted, 6, 5);
    const auto refused = decode_delete_answer(deleted);
    require(refused.result == 5 && refused.seconds == 0, "HC_DELETE_CHAR3");
}

void test_lists() {
    Bytes list(27);
    put16(list, 0, hc_accept_enter);
    list[4] = 15;
    for (const auto& c : {character(150000, "Tester", 0, 0), character(150001, "Other", 1, -30)}) {
        list.insert(list.end(), c.begin(), c.end());
    }
    put16(list, 2, std::uint16_t(list.size()));
    const auto characters = decode_character_list(list);
    const auto dates = decode_delete_dates(list);
    require(characters.size() == 2 && dates.size() == 2, "two characters");
    require(dates[0] == 0 && dates[1] == -30, "DelRevDate at 158, signed");
    require(decode_accept_enter_total(list) == 15, "total slots at 4");

    Bytes made(2);
    put16(made, 0, hc_accept_makechar);
    const auto c = character(150002, "Made", 2, 0);
    made.insert(made.end(), c.begin(), c.end());
    require(made.size() == 177, "HC_ACCEPT_MAKECHAR is 177 bytes");
    const auto info = decode_made_character(made);
    require(info.info.char_id == 150002 && info.info.name == "Made" && info.info.slot == 2, "made character");
    require(info.info.base_level == 12 && info.info.look.hair == 5 && info.info.sex == 1, "made character look");

    Bytes enter2(29);
    put16(enter2, 0, hc_accept_enter2);
    put16(enter2, 2, 29);
    enter2[4] = 15;
    enter2[7] = 15;
    enter2[8] = 15;
    const auto slots = decode_accept_enter2(enter2);
    require(slots.normal == 15 && slots.producible == 15 && slots.total == 15, "HC_ACCEPT_ENTER2 slots");
}

void test_refusal() {
    Bytes p(26);
    put16(p, 0, ac_refuse_login);
    put32(p, 2, 6);
    std::memcpy(p.data() + 6, "2026-12-31 23:59:59", 19);
    const auto refusal = decode_login_refusal(p);
    require(refusal.error == 6 && refusal.unblock_time == "2026-12-31 23:59:59", "AC_REFUSE_LOGIN");
}

// char_manage.hpp: rename and slot move (rathena packets.hpp at 20260219).
void test_char_manage() {
    const auto rename = encode_rename(150001, "Renamed");
    require(rename.size() == 30 && rename[0] == 0xfc && rename[1] == 0x08, "CH_REQ_CHANGE_CHARACTERNAME header");
    require(rename[2] == 0xf1 && rename[3] == 0x49 && rename[4] == 0x02 && rename[5] == 0, "rename CID");
    require(std::memcmp(rename.data() + 6, "Renamed", 7) == 0 && rename[13] == 0, "rename name");
    bool threw = false;
    try {
        (void)encode_rename(1, std::string(24, 'a'));
    } catch (const ProtocolError&) {
        threw = true;
    }
    require(threw, "rename name too long");

    Bytes ack(6);
    put16(ack, 0, 0x08fd);
    put32(ack, 2, 4);
    require(decode_rename_result(ack) == 4, "HC_ACK_CHANGE_CHARACTERNAME");

    const auto move = encode_move_slot(0, 7, 1);
    require(move.size() == 8 && move[0] == 0xd4 && move[1] == 0x08 && move[2] == 0 && move[4] == 7 && move[6] == 1,
            "CH_REQ_CHANGE_CHARACTER_SLOT");
    Bytes moved(8);
    put16(moved, 0, 0x0b70);
    put16(moved, 2, 8);
    put16(moved, 4, 0);
    put16(moved, 6, 2);
    const auto answer = decode_move_slot_answer(moved);
    require(answer.reason == 0 && answer.moves == 2, "HC_ACK_CHANGE_CHARACTER_SLOT");

    auto record = character(150002, "Mover", 3, 0);
    put16(record, 140, 0);
    put32(record, 166, 2);
    put32(record, 170, 1);
    Bytes list(27 + character_info_size);
    put16(list, 0, 0x006b);
    put16(list, 2, std::uint16_t(list.size()));
    std::memcpy(list.data() + 27, record.data(), record.size());
    const auto addons = decode_list_addons(list);
    require(addons.size() == 1 && addons[0].name_changed == 0 && addons[0].slot_moves == 2 && addons[0].renames == 1,
            "CHARACTER_INFO add-ons");
}

template <typename Error, typename F> bool throws(F f) {
    try {
        f();
    } catch (const Error&) {
        return true;
    }
    return false;
}

// review C1 / C3: HC_CHARLIST_NOTIFY and HC_ACK_CHARINFO_PER_PAGE checks.
void test_pages() {
    require(charlist_page_requests(0) == 1 && charlist_page_requests(5) == 5 &&
                charlist_page_requests(0xffffffffu) == 96,
            "CH_CHARLIST_REQ count kept between 1 and 96");
    Bytes notify(6);
    put16(notify, 0, hc_charlist_notify);
    put32(notify, 2, 0xffffffffu);
    require(decode_charlist_notify(notify) == 0xffffffffu, "HC_CHARLIST_NOTIFY total");
    require(throws<ProtocolError>([&] { (void)decode_charlist_notify(Bytes{0xa0, 0x09, 1}); }),
            "short HC_CHARLIST_NOTIFY rejected");

    auto page = Bytes(4);
    put16(page, 0, hc_ack_charinfo_per_page);
    const auto one = character(150001, "Abc", 2, 0);
    page.insert(page.end(), one.begin(), one.end());
    put16(page, 2, std::uint16_t(page.size()));
    require(decode_character_list(charinfo_page_as_list(page)).size() == 1, "one-character page");
    auto cut = page;
    put16(cut, 2, std::uint16_t(page.size() - 1)); // not whole records
    require(throws<ProtocolError>([&] { (void)charinfo_page_as_list(cut); }), "partial record rejected");
    auto longer = page;
    put16(longer, 2, std::uint16_t(page.size() + character_info_size)); // more than the packet
    require(throws<ProtocolError>([&] { (void)charinfo_page_as_list(longer); }), "length past the packet rejected");
}

// review ro_core#40: requests on a session that never connected throw
// NetError instead of dereferencing a null connection.
void test_session_without_connection() {
    PacketLengths lengths;
    ro::net::CharSession session(LoginAccepted{}, CharServer{}, lengths);
    require(throws<ro::net::NetError>([&] { session.select(CharacterInfo{}); }), "select without a connection");
    require(throws<ro::net::NetError>([&] { session.make_char("a", 0, 0, 0, 0, 0); }), "make_char");
    require(throws<ro::net::NetError>([&] { session.reserve_delete(1); }), "reserve_delete");
    require(throws<ro::net::NetError>([&] { session.delete_now(1, ""); }), "delete_now");
    require(throws<ro::net::NetError>([&] { session.cancel_delete(1); }), "cancel_delete");
    require(throws<ro::net::NetError>([&] { session.rename(1, "b"); }), "rename");
    require(throws<ro::net::NetError>([&] { session.move_slot(0, 1, 1); }), "move_slot");
    require(throws<ro::net::NetError>([&] { (void)session.ticket(); }), "nothing selected after a failed select");
    require(session.poll().empty(), "poll without a connection");
}

} // namespace

int main() {
    try {
        test_make_char();
        test_delete_packets();
        test_lists();
        test_refusal();
        test_char_manage();
        test_pages();
        test_session_without_connection();
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "char_select: ok\n";
    return 0;
}
