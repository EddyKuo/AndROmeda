// Packet table (protocol/packets.yaml) and its generated codecs
// (ro/packets_gen.hpp), checked three ways:
//   1. The public protocol.hpp functions against byte vectors built
//      independently from rathena's structs (Python struct.pack, see the
//      comment above `vectors`). They held for the hand-written codecs and
//      must keep holding now that those call the generated ones.
//   2. Every vector decodes with the generated codec and encodes back to the
//      same bytes.
//   3. The table agrees with protocol.hpp's packet IDs and add_known_lengths().
#include "ro/packets_gen.hpp"
#include "ro/protocol.hpp"

#include <format>
#include <iostream>
#include <map>
#include <stdexcept>
#include <string>

namespace {

using namespace ro::protocol;

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

Bytes hex(std::string_view text) {
    Bytes out;
    for (std::size_t i = 0; i + 1 < text.size(); i += 2) {
        out.push_back(std::uint8_t(std::stoul(std::string(text.substr(i, 2)), nullptr, 16)));
    }
    return out;
}

template <class F> bool throws(F&& f) {
    try {
        f();
    } catch (const ProtocolError&) {
        return true;
    }
    return false;
}

// Built with Python struct.pack from the rathena structs cited in
// protocol/packets.yaml (2026-12-08), not from either C++ codec. Values:
// skilltest1 / SkillTest1 (char 150008, account 2000006) at prontera 156,191.
const std::map<std::string, std::string> vectors{
    {"ca_login", "640078563412736b696c6c7465737431000000000000000000000000000074657374657200000000000000000000000000000000000002"},
    {"ac_accept_login", "c40a80011100000086841e002200000000000000000000000000000000000000000000000000000000000000000001746f6b31323300000000000000000000007f000001e91772417468656e610000000000000000000000000005000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000a010203ea175365636f6e6400000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000"},
    {"ac_refuse_login", "3e08010000000000000000000000000000000000000000000000"},
    {"ch_enter", "650086841e001100000022000000000001"},
    {"hc_accept_enter", "6b00ca000f00000000000000000000000000000000000000000000f8490200d20400000000000000ca9a3b37020000000000000300000000000000000000000000000000000000000000001c00191800000000000019180000000000007a010000000000007a010000000000009600d90f02000000010062000200050006000700080001000200536b696c6c546573743100000000000000000000000000000102030405060200000070726f6e746572612e676174000000000000000009000000000000000000000001"},
    {"hc_second_passwd_login", "b908efbeadde86841e000000"},
    {"ch_select_char", "660003"},
    {"ch_ping", "870186841e00"},
    {"hc_notify_zonesvr", "c50af849020070726f6e746572612e676174000000007f00000101140000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000"},
    {"cz_enter", "360486841e00f849020011000000090300000903000001"},
    {"zc_aid", "830286841e00"},
    {"zc_accept_enter", "eb02d2040000270bf405050000"},
    {"zc_npcack_mapmove", "91007072745f66696c6430382e6761740000aa007701"},
    {"cz_notify_actorinit", "7d00"},
    {"cz_request_time", "600392100000"},
    {"zc_notify_time", "7f009f860100"},
    {"cz_request_move", "5f03280c30"},
    {"zc_notify_playermove", "870088130000270bf280c388"},
    {"zc_stopmove", "8800f84902009e00c100"},
    {"zc_notify_vanish", "8000b0ad010001"},
    {"cz_request_chat", "f3001400536b696c6c5465737431203a20686900"},
    {"zc_notify_chat", "8d001800f349020054657374657234203a2068656c6c6f00"},
    {"zc_notify_playerchat", "8e001400536b696c6c5465737431203a20686900"},
};

Bytes v(const std::string& name) { return hex(vectors.at(name)); }

void public_api() {
    require(encode_login("skilltest1", "tester", 0x12345678, 2) == v("ca_login"), "encode_login");

    const auto login = decode_login_accepted(v("ac_accept_login"));
    require(login.login_id1 == 0x11 && login.account_id == 2000006 && login.login_id2 == 0x22 && login.sex == 1 &&
                login.web_token == "tok123",
            "decode_login_accepted header");
    require(login.servers.size() == 2 && login.servers[0].ip == "127.0.0.1" && login.servers[0].port == 6121 &&
                login.servers[0].name == "rAthena" && login.servers[0].users == 5 && login.servers[1].ip == "10.1.2.3" &&
                login.servers[1].port == 6122 && login.servers[1].name == "Second",
            "decode_login_accepted servers");
    require(decode_login_refused(v("ac_refuse_login")) == 1, "decode_login_refused");

    require(encode_char_enter(login) == v("ch_enter"), "encode_char_enter");
    const auto chars = decode_character_list(v("hc_accept_enter"));
    require(chars.size() == 1, "decode_character_list count");
    const auto& c = chars[0];
    require(c.char_id == 150008 && c.name == "SkillTest1" && c.slot == 2 && c.job == 4057 && c.base_level == 98 &&
                c.hp == 6169 && c.max_hp == 6169 && c.map == "prontera.gat" && c.sex == 1 && c.speed == 150,
            "decode_character_list main fields");
    require(c.base_exp == 1234 && c.zeny == 1000000000 && c.job_exp == 567 && c.job_level == 3 && c.status_point == 28 &&
                c.sp == 378 && c.max_sp == 378 && c.skill_point == 2 &&
                c.stats == std::array<std::uint8_t, 6>{1, 2, 3, 4, 5, 6},
            "decode_character_list stats");
    require(c.look == Look{4057, 2, 1, 6, 7, 8, 5, 9, 1, 2, 1}, "decode_character_list look");

    const auto pin = decode_pincode_state(v("hc_second_passwd_login"));
    require(pin.seed == 0xdeadbeef && pin.account_id == 2000006 && pin.result == 0, "decode_pincode_state");
    require(encode_select_char(3) == v("ch_select_char"), "encode_select_char");
    require(encode_char_ping(2000006) == v("ch_ping"), "encode_char_ping");
    const auto zone = decode_zone_server(v("hc_notify_zonesvr"));
    require(zone.char_id == 150008 && zone.map == "prontera.gat" && zone.ip == "127.0.0.1" && zone.port == 5121,
            "decode_zone_server");

    require(encode_map_enter(2000006, 150008, 0x11, 777, 1) == v("cz_enter"), "encode_map_enter");
    require(throws([] { (void)encode_map_enter(1, 2, 3, 4, 2); }), "encode_map_enter refuses sex 2");
    require(decode_account_id(v("zc_aid")) == 2000006, "decode_account_id");
    const auto entered = decode_map_accepted(v("zc_accept_enter"));
    require(entered.server_tick == 1234 && entered.x == 156 && entered.y == 191 && entered.direction == 4,
            "decode_map_accepted");
    const auto moved = decode_map_move(v("zc_npcack_mapmove"));
    require(moved.map == "prt_fild08.gat" && moved.x == 170 && moved.y == 375, "decode_map_move");
    require(encode_actor_init() == v("cz_notify_actorinit"), "encode_actor_init");
    require(encode_request_time(4242) == v("cz_request_time"), "encode_request_time");
    require(decode_server_time(v("zc_notify_time")) == 99999, "decode_server_time");

    require(encode_request_move({160, 195}) == v("cz_request_move"), "encode_request_move");
    const auto walk = decode_player_move(v("zc_notify_playermove"));
    require(walk.start_time == 5000 && walk.from == Cell{156, 191} && walk.to == Cell{160, 195}, "decode_player_move");
    const auto stop = decode_stop_move(v("zc_stopmove"));
    require(stop.id == 150008 && stop.at == Cell{158, 193}, "decode_stop_move");
    const auto gone = decode_vanish(v("zc_notify_vanish"));
    require(gone.id == 110000 && gone.type == 1, "decode_vanish");

    require(encode_chat("SkillTest1", "hi") == v("cz_request_chat"), "encode_chat");
    const auto said = decode_chat(v("zc_notify_chat"));
    require(said.id == 150003 && said.text == "Tester4 : hello" && said.color == 0, "decode_chat 0x008d");
    const auto own = decode_chat(v("zc_notify_playerchat"));
    require(own.id == 0 && own.text == "SkillTest1 : hi", "decode_chat 0x008e");
    // rathena caps a chat line at CHAT_SIZE_MAX 255 + NUL; the client cuts before sending.
    const auto long_chat = encode_chat("SkillTest1", std::string(400, 'a'));
    require(long_chat.size() == 4 + 255 + 1 && (long_chat[2] | long_chat[3] << 8) == 4 + 255 + 1 && long_chat.back() == 0, "encode_chat cut");
}

template <class T> void round_trip(const std::string& name) {
    const auto bytes = v(name);
    const auto packet = gen::decode_as<T>(bytes);
    require(gen::encode(packet) == bytes, std::format("{} encode(decode(bytes)) != bytes", T::name));
    require(bytes.size() >= 2 && std::uint16_t(bytes[0] | bytes[1] << 8) == T::id, std::format("{} id", T::name));
    if (T::length > 0) require(bytes.size() == std::size_t(T::length), std::format("{} length", T::name));
}

void generated_codecs() {
    round_trip<gen::CaLogin>("ca_login");
    round_trip<gen::AcAcceptLogin>("ac_accept_login");
    round_trip<gen::AcRefuseLogin>("ac_refuse_login");
    round_trip<gen::ChEnter>("ch_enter");
    round_trip<gen::HcAcceptEnter>("hc_accept_enter");
    round_trip<gen::HcSecondPasswdLogin>("hc_second_passwd_login");
    round_trip<gen::ChSelectChar>("ch_select_char");
    round_trip<gen::Ping>("ch_ping");
    round_trip<gen::HcNotifyZonesvr>("hc_notify_zonesvr");
    round_trip<gen::CzEnter2>("cz_enter");
    round_trip<gen::ZcAid>("zc_aid");
    round_trip<gen::ZcAcceptEnter>("zc_accept_enter");
    round_trip<gen::ZcNpcackMapmove>("zc_npcack_mapmove");
    round_trip<gen::CzNotifyActorinit>("cz_notify_actorinit");
    round_trip<gen::CzRequestTime2>("cz_request_time");
    round_trip<gen::ZcNotifyTime>("zc_notify_time");
    round_trip<gen::CzRequestMove2>("cz_request_move");
    round_trip<gen::ZcNotifyPlayermove>("zc_notify_playermove");
    round_trip<gen::ZcStopmove>("zc_stopmove");
    round_trip<gen::ZcNotifyVanish>("zc_notify_vanish");
    round_trip<gen::CzRequestChat>("cz_request_chat");
    round_trip<gen::ZcNotifyChat>("zc_notify_chat");
    round_trip<gen::ZcNotifyPlayerchat>("zc_notify_playerchat");

    // Short packets are refused, never read past the end.
    auto zone = v("hc_notify_zonesvr");
    zone.resize(100);
    require(throws([&] { (void)gen::decode_as<gen::HcNotifyZonesvr>(zone); }), "short HC_NOTIFY_ZONESVR refused");
    require(throws([] { (void)gen::decode_as<gen::AcAcceptLogin>(Bytes(63)); }), "short AC_ACCEPT_LOGIN refused");
    // A list stops at the bytes received when the declared length is larger,
    // and ignores a cut entry at the end.
    auto list = v("ac_accept_login");
    list.resize(64 + 160 + 50);
    require(gen::decode_as<gen::AcAcceptLogin>(list).char_servers.size() == 1, "cut AC_ACCEPT_LOGIN keeps whole entries");
    // Text that does not fit its field (NUL included) is refused.
    gen::CaLogin too_long;
    too_long.username = std::string(24, 'x');
    require(throws([&] { (void)gen::encode(too_long); }), "24-byte username refused");
    gen::HcNotifyZonesvr bad_ip;
    bad_ip.ip = "1.2.3";
    require(throws([&] { (void)gen::encode(bad_ip); }), "bad IP refused");
    // pos/pos2 carry the full 10-bit range rathena uses.
    gen::ZcNotifyPlayermove far;
    far.move_data = {1023, 1022, 0, 1, 15, 0};
    require(gen::decode_as<gen::ZcNotifyPlayermove>(gen::encode(far)) == far, "pos2 10-bit cells");
    gen::ZcAcceptEnter corner;
    corner.pos_dir = {1023, 1023, 7};
    require(gen::decode_as<gen::ZcAcceptEnter>(gen::encode(corner)) == corner, "pos 10-bit cells");
}

void table_matches_protocol() {
    const std::map<std::uint16_t, std::uint16_t> same_id{
        {gen::CaLogin::id, ca_login}, {gen::AcAcceptLogin::id, ac_accept_login},
        {gen::AcRefuseLogin::id, ac_refuse_login}, {gen::ChEnter::id, ch_enter},
        {gen::HcAcceptEnter::id, hc_accept_enter}, {gen::HcSecondPasswdLogin::id, hc_second_passwd_login},
        {gen::ChSelectChar::id, ch_select_char}, {gen::Ping::id, ch_ping},
        {gen::HcNotifyZonesvr::id, hc_notify_zonesvr}, {gen::CzEnter2::id, cz_enter}, {gen::ZcAid::id, zc_aid},
        {gen::ZcAcceptEnter::id, zc_accept_enter}, {gen::ZcNpcackMapmove::id, zc_npcack_mapmove},
        {gen::CzNotifyActorinit::id, cz_notify_actorinit}, {gen::CzRequestTime2::id, cz_request_time},
        {gen::ZcNotifyTime::id, zc_notify_time}, {gen::CzRequestMove2::id, cz_request_move},
        {gen::ZcNotifyPlayermove::id, zc_notify_playermove}, {gen::ZcStopmove::id, zc_stopmove},
        {gen::ZcNotifyVanish::id, zc_notify_vanish}, {gen::CzRequestChat::id, cz_request_chat},
        {gen::ZcNotifyChat::id, zc_notify_chat}, {gen::ZcNotifyPlayerchat::id, zc_notify_playerchat},
    };
    require(same_id.size() == gen::packets.size(), "every table packet is checked against protocol.hpp");
    for (const auto& [a, b] : same_id) require(a == b, std::format("table id 0x{:04x} != protocol.hpp 0x{:04x}", a, b));

    PacketLengths known;
    add_known_lengths(known);
    for (const auto& p : gen::packets) {
        const auto length = known.length(p.id);
        require(length && *length == p.length,
                std::format("{} 0x{:04x}: table length {} != add_known_lengths {}", p.name, p.id, p.length,
                            length ? *length : 0));
    }
}

} // namespace

int main() {
    try {
        public_api();
        generated_codecs();
        table_matches_protocol();
    } catch (const std::exception& e) {
        std::cerr << "FAIL: " << e.what() << '\n';
        return 1;
    }
    std::cout << "packets_gen ok (" << vectors.size() << " vectors, " << ro::protocol::gen::packets.size()
              << " packets)\n";
    return 0;
}
