// Packet table (protocol/packets.yaml) and its generated codecs
// (ro/packets_gen.hpp), checked three ways:
//   1. The public protocol.hpp functions against the shared protocol/vectors
//      (.bin bytes, .json fields; see the comment above `public_api`).
//   2. Those vectors decode with the generated codec and encode back to the
//      same bytes; short, cut and oversized input is refused.
//   3. The table agrees with protocol.hpp's packet IDs and add_known_lengths().
//   4. Every protocol/vectors/*.bin (written by gen_packets.py's own Python
//      encoder, and read by ro_server's C# VectorTests too) decodes and encodes
//      back to the same bytes: one set of vectors for both languages (PRD M0-2).
//      Covers the M0-1 kinds: bit fields, counted text and lists mid-packet,
//      entries of different length and the packet without an id.
#include "ro/packets_gen.hpp"
#include "ro/protocol.hpp"

#include <nlohmann/json.hpp>

#include <algorithm>
#include <filesystem>
#include <format>
#include <fstream>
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

// protocol/vectors (argv[1]): the .bin bytes and .json fields gen_packets.py writes from
// protocol/packets.yaml with its own Python encoder; ro_server's VectorTests read the same files
// (PRD M0-2). Until 2026-12-16 this file kept 23 hex vectors of its own.
std::filesystem::path vector_dir;

Bytes v(const std::string& name) {
    std::ifstream in(vector_dir / (name + ".bin"), std::ios::binary);
    require(in.good(), std::format("{}: no protocol/vectors/{}.bin", name, name));
    return Bytes{std::istreambuf_iterator<char>(in), std::istreambuf_iterator<char>()};
}

nlohmann::json j(const std::string& name) {
    std::ifstream in(vector_dir / (name + ".json"));
    require(in.good(), std::format("{}: no protocol/vectors/{}.json", name, name));
    return nlohmann::json::parse(in);
}

// The hand-written protocol.hpp functions on the shared vectors: decoders give the .json fields
// (narrowed to the type protocol.hpp keeps), encoders give the .bin bytes. Three encoders fix a
// field the vector sets to something else (CH_ENTER client_type 0, CZ_ENTER2 sex 0/1 and the tick
// twice, CZ_REQUEST_CHAT "name : text"); their expected bytes are the vector with only that field
// changed, written by the generated codec.
void public_api() {
    const auto ca = j("CA_LOGIN");
    require(encode_login(ca["username"].get<std::string>(), ca["password"].get<std::string>(), ca["version"].get<std::uint32_t>(),
                         ca["clienttype"].get<std::uint8_t>()) == v("CA_LOGIN"),
            "encode_login");

    const auto al = j("AC_ACCEPT_LOGIN");
    const auto login = decode_login_accepted(v("AC_ACCEPT_LOGIN"));
    require(login.login_id1 == al["login_id1"].get<std::uint32_t>() && login.account_id == al["aid"].get<std::uint32_t>() &&
                login.login_id2 == al["login_id2"].get<std::uint32_t>() && login.sex == al["sex"].get<std::uint8_t>() &&
                login.web_token == al["token"].get<std::string>(),
            "decode_login_accepted header");
    require(login.servers.size() == al["char_servers"].size(), "decode_login_accepted server count");
    for (std::size_t i = 0; i < login.servers.size(); ++i) {
        const auto& s = login.servers[i];
        const auto& e = al["char_servers"][i];
        require(s.ip == e["ip"].get<std::string>() && s.port == e["port"].get<std::uint16_t>() &&
                    s.name == e["name"].get<std::string>() && s.users == e["users"].get<std::uint16_t>(),
                std::format("decode_login_accepted server {}", i));
    }
    require(decode_login_refused(v("AC_REFUSE_LOGIN")) == j("AC_REFUSE_LOGIN")["error"].get<std::uint32_t>(), "decode_login_refused");

    const auto ce = j("CH_ENTER");
    LoginAccepted for_char;
    for_char.account_id = ce["aid"].get<std::uint32_t>();
    for_char.login_id1 = ce["login_id1"].get<std::uint32_t>();
    for_char.login_id2 = ce["login_id2"].get<std::uint32_t>();
    for_char.sex = ce["sex"].get<std::uint8_t>();
    auto ch_enter = gen::decode_as<gen::ChEnter>(v("CH_ENTER"));
    ch_enter.client_type = 0;
    require(encode_char_enter(for_char) == gen::encode(ch_enter), "encode_char_enter");

    const auto ha = j("HC_ACCEPT_ENTER");
    const auto chars = decode_character_list(v("HC_ACCEPT_ENTER"));
    require(chars.size() == ha["characters"].size(), "decode_character_list count");
    for (std::size_t i = 0; i < chars.size(); ++i) {
        const auto& c = chars[i];
        const auto& e = ha["characters"][i];
        auto u16 = [&](const char* k) { return std::uint16_t(e[k].get<std::int64_t>()); };
        require(c.char_id == e["gid"].get<std::uint32_t>() && c.name == e["name"].get<std::string>() &&
                    c.slot == e["char_num"].get<std::uint8_t>() && c.job == u16("job") && c.base_level == u16("level") &&
                    c.hp == e["hp"].get<std::int64_t>() && c.max_hp == e["maxhp"].get<std::int64_t>() &&
                    c.map == e["map_name"].get<std::string>() && c.sex == e["sex"].get<std::uint8_t>() && c.speed == u16("speed"),
                std::format("decode_character_list {} main fields", i));
        require(c.base_exp == e["exp"].get<std::int64_t>() && c.zeny == e["money"].get<std::int32_t>() &&
                    c.job_exp == e["jobexp"].get<std::int64_t>() && c.job_level == e["joblevel"].get<std::int32_t>() &&
                    c.status_point == e["jobpoint"].get<std::int16_t>() && c.sp == e["sp"].get<std::int64_t>() &&
                    c.max_sp == e["maxsp"].get<std::int64_t>() && c.skill_point == e["sppoint"].get<std::int16_t>() &&
                    c.stats == std::array<std::uint8_t, 6>{e["str"].get<std::uint8_t>(), e["agi"].get<std::uint8_t>(),
                                                           e["vit"].get<std::uint8_t>(), e["int_"].get<std::uint8_t>(),
                                                           e["dex"].get<std::uint8_t>(), e["luk"].get<std::uint8_t>()},
                std::format("decode_character_list {} stats", i));
        // accessory is the lower headgear, accessory2 the top, accessory3 the middle (protocol.cpp)
        const Look look{u16("job"), u16("head"), std::uint32_t(u16("weapon")), std::uint32_t(u16("shield")), u16("accessory2"),
                        u16("accessory3"), u16("accessory"), u16("robe_palette"), u16("headpalette"), u16("bodypalette"),
                        e["sex"].get<std::uint8_t>()};
        require(c.look == look, std::format("decode_character_list {} look", i));
    }

    const auto hp = j("HC_SECOND_PASSWD_LOGIN");
    const auto pin = decode_pincode_state(v("HC_SECOND_PASSWD_LOGIN"));
    require(pin.seed == hp["seed"].get<std::uint32_t>() && pin.account_id == hp["aid"].get<std::uint32_t>() &&
                pin.result == hp["result"].get<std::uint16_t>(),
            "decode_pincode_state");
    require(encode_select_char(j("CH_SELECT_CHAR")["slot"].get<std::uint8_t>()) == v("CH_SELECT_CHAR"), "encode_select_char");
    require(encode_char_ping(j("PING")["aid"].get<std::uint32_t>()) == v("PING"), "encode_char_ping");
    const auto hz = j("HC_NOTIFY_ZONESVR");
    const auto zone = decode_zone_server(v("HC_NOTIFY_ZONESVR"));
    require(zone.char_id == hz["cid"].get<std::uint32_t>() && zone.map == hz["mapname"].get<std::string>() &&
                zone.ip == hz["ip"].get<std::string>() && zone.port == hz["port"].get<std::uint16_t>(),
            "decode_zone_server");

    const auto cz = j("CZ_ENTER2");
    const auto sex = std::uint8_t(cz["sex"].get<std::uint8_t>() & 1);
    auto enter = gen::decode_as<gen::CzEnter2>(v("CZ_ENTER2"));
    enter.sex = sex;
    enter.unused = enter.client_time; // the tick at 14 and 18 (protocol.hpp)
    require(encode_map_enter(cz["aid"].get<std::uint32_t>(), cz["gid"].get<std::uint32_t>(), cz["auth_code"].get<std::uint32_t>(),
                             cz["client_time"].get<std::uint32_t>(), sex) == gen::encode(enter),
            "encode_map_enter");
    require(throws([] { (void)encode_map_enter(1, 2, 3, 4, 2); }), "encode_map_enter refuses sex 2");
    require(decode_account_id(v("ZC_AID")) == j("ZC_AID")["aid"].get<std::uint32_t>(), "decode_account_id");
    const auto za = j("ZC_ACCEPT_ENTER");
    const auto entered = decode_map_accepted(v("ZC_ACCEPT_ENTER"));
    require(entered.server_tick == za["start_time"].get<std::uint32_t>() && entered.x == za["pos_dir"]["x"].get<std::uint16_t>() &&
                entered.y == za["pos_dir"]["y"].get<std::uint16_t>() && entered.direction == za["pos_dir"]["dir"].get<std::uint8_t>(),
            "decode_map_accepted");
    const auto zm = j("ZC_NPCACK_MAPMOVE");
    const auto moved = decode_map_move(v("ZC_NPCACK_MAPMOVE"));
    require(moved.map == zm["map_name"].get<std::string>() && moved.x == zm["x"].get<std::uint16_t>() &&
                moved.y == zm["y"].get<std::uint16_t>(),
            "decode_map_move");
    require(encode_actor_init() == v("CZ_NOTIFY_ACTORINIT"), "encode_actor_init");
    require(encode_request_time(j("CZ_REQUEST_TIME2")["client_time"].get<std::uint32_t>()) == v("CZ_REQUEST_TIME2"), "encode_request_time");
    require(decode_server_time(v("ZC_NOTIFY_TIME")) == j("ZC_NOTIFY_TIME")["time"].get<std::uint32_t>(), "decode_server_time");

    const auto dest = j("CZ_REQUEST_MOVE2")["dest"];
    require(dest["dir"].get<int>() == 0, "CZ_REQUEST_MOVE2 vector has dir 0, what encode_request_move writes");
    require(encode_request_move({dest["x"].get<std::uint16_t>(), dest["y"].get<std::uint16_t>()}) == v("CZ_REQUEST_MOVE2"),
            "encode_request_move");
    const auto pm = j("ZC_NOTIFY_PLAYERMOVE")["move_data"];
    const auto walk = decode_player_move(v("ZC_NOTIFY_PLAYERMOVE"));
    require(walk.start_time == j("ZC_NOTIFY_PLAYERMOVE")["move_start_time"].get<std::uint32_t>() &&
                walk.from == Cell{pm["x0"].get<std::uint16_t>(), pm["y0"].get<std::uint16_t>()} &&
                walk.to == Cell{pm["x1"].get<std::uint16_t>(), pm["y1"].get<std::uint16_t>()},
            "decode_player_move");
    const auto zs = j("ZC_STOPMOVE");
    const auto stop = decode_stop_move(v("ZC_STOPMOVE"));
    require(stop.id == zs["aid"].get<std::uint32_t>() && stop.at == Cell{zs["x"].get<std::uint16_t>(), zs["y"].get<std::uint16_t>()},
            "decode_stop_move");
    const auto zv = j("ZC_NOTIFY_VANISH");
    const auto gone = decode_vanish(v("ZC_NOTIFY_VANISH"));
    require(gone.id == zv["gid"].get<std::uint32_t>() && gone.type == zv["type"].get<std::uint8_t>(), "decode_vanish");

    auto chat = gen::decode_as<gen::CzRequestChat>(v("CZ_REQUEST_CHAT"));
    const auto text = j("CZ_REQUEST_CHAT")["message"].get<std::string>();
    require(chat.message == text, "CZ_REQUEST_CHAT message");
    chat.message = "SkillTest1 : " + text;
    require(encode_chat("SkillTest1", text) == gen::encode(chat), "encode_chat");
    const auto said = decode_chat(v("ZC_NOTIFY_CHAT"));
    require(said.id == j("ZC_NOTIFY_CHAT")["gid"].get<std::uint32_t>() && said.text == j("ZC_NOTIFY_CHAT")["message"].get<std::string>() &&
                said.color == 0,
            "decode_chat 0x008d");
    const auto own = decode_chat(v("ZC_NOTIFY_PLAYERCHAT"));
    require(own.id == 0 && own.text == j("ZC_NOTIFY_PLAYERCHAT")["message"].get<std::string>(), "decode_chat 0x008e");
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
    round_trip<gen::CaLogin>("CA_LOGIN");
    round_trip<gen::AcAcceptLogin>("AC_ACCEPT_LOGIN");
    round_trip<gen::AcRefuseLogin>("AC_REFUSE_LOGIN");
    round_trip<gen::ChEnter>("CH_ENTER");
    round_trip<gen::HcAcceptEnter>("HC_ACCEPT_ENTER");
    round_trip<gen::HcSecondPasswdLogin>("HC_SECOND_PASSWD_LOGIN");
    round_trip<gen::ChSelectChar>("CH_SELECT_CHAR");
    round_trip<gen::Ping>("PING");
    round_trip<gen::HcNotifyZonesvr>("HC_NOTIFY_ZONESVR");
    round_trip<gen::CzEnter2>("CZ_ENTER2");
    round_trip<gen::ZcAid>("ZC_AID");
    round_trip<gen::ZcAcceptEnter>("ZC_ACCEPT_ENTER");
    round_trip<gen::ZcNpcackMapmove>("ZC_NPCACK_MAPMOVE");
    round_trip<gen::CzNotifyActorinit>("CZ_NOTIFY_ACTORINIT");
    round_trip<gen::CzRequestTime2>("CZ_REQUEST_TIME2");
    round_trip<gen::ZcNotifyTime>("ZC_NOTIFY_TIME");
    round_trip<gen::CzRequestMove2>("CZ_REQUEST_MOVE2");
    round_trip<gen::ZcNotifyPlayermove>("ZC_NOTIFY_PLAYERMOVE");
    round_trip<gen::ZcStopmove>("ZC_STOPMOVE");
    round_trip<gen::ZcNotifyVanish>("ZC_NOTIFY_VANISH");
    round_trip<gen::CzRequestChat>("CZ_REQUEST_CHAT");
    round_trip<gen::ZcNotifyChat>("ZC_NOTIFY_CHAT");
    round_trip<gen::ZcNotifyPlayerchat>("ZC_NOTIFY_PLAYERCHAT");

    // Short packets are refused, never read past the end.
    auto zone = v("HC_NOTIFY_ZONESVR");
    zone.resize(100);
    require(throws([&] { (void)gen::decode_as<gen::HcNotifyZonesvr>(zone); }), "short HC_NOTIFY_ZONESVR refused");
    require(throws([] { (void)gen::decode_as<gen::AcAcceptLogin>(Bytes(63)); }), "short AC_ACCEPT_LOGIN refused");
    // A list stops at the bytes received when the declared length is larger,
    // and ignores a cut entry at the end.
    auto list = v("AC_ACCEPT_LOGIN");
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
    // The table also serves ro_server and grows past what protocol.hpp names; the
    // packets both sides know must agree, and every one of them must be in the table.
    for (const auto& [a, b] : same_id)
        require(std::ranges::any_of(gen::packets, [&](const auto& p) { return p.id == a; }),
                std::format("protocol.hpp packet 0x{:04x} is in the table", a));
    for (const auto& [a, b] : same_id) require(a == b, std::format("table id 0x{:04x} != protocol.hpp 0x{:04x}", a, b));

    PacketLengths known;
    add_known_lengths(known);
    for (const auto& p : gen::packets) {
        // Packets the C++ side has no length for yet are checked by ro_server's
        // tests against protocol/packet_lengths_20260219.txt instead.
        const auto length = known.length(p.id);
        if (!length) continue;
        require(*length == p.length,
                std::format("{} 0x{:04x}: table length {} != add_known_lengths {}", p.name, p.id, p.length,
                            length ? *length : 0));
    }
}

std::size_t shared_vectors(const std::filesystem::path& dir) {
    std::size_t n = 0;
    for (const auto& entry : std::filesystem::directory_iterator(dir)) {
        if (entry.path().extension() != ".bin") continue;
        std::ifstream in(entry.path(), std::ios::binary);
        const Bytes bytes{std::istreambuf_iterator<char>(in), std::istreambuf_iterator<char>()};
        const auto name = entry.path().stem().string();
        const auto again = gen::reencode(name, bytes);
        require(again.has_value(), std::format("{}: not in the packet table", name));
        require(*again == bytes, std::format("{}: encode(decode(vector)) != vector", name));
        ++n;
    }
    // the table, the packets sent under a table id with another layout (packets.yaml layout_of), HC_ACCOUNT_ID
    require(n == gen::packets.size() + gen::alternate_layouts.size() + 1,
            std::format("{} vectors for {} packets, {} other layouts and HC_ACCOUNT_ID", n, gen::packets.size(),
                        gen::alternate_layouts.size()));
    return n;
}

void m0_1_kinds() {
    // Bit fields: packet_maptypeproperty2 (rathena packets_struct.hpp:938-955), lowest bit first.
    gen::ZcMappropertyR2 prop;
    prop.set_party(1);
    prop.set_usecart(1);
    require(prop.flags == 0x201u && prop.usecart() == 1 && prop.guild() == 0, "bit fields set their own bits");
    prop.set_spare_bits(0x1fffff);
    require(prop.flags == 0xfffffa01u, "spare bits start at bit 11");
    // Counted text and list: ZC_ACK_READ_RODEX writes TextcontentsLength and ItemCnt from the data.
    gen::ZcAckReadRodex mail;
    mail.text = "hi";
    mail.items.resize(1);
    mail.items[0].itid = 501;
    const auto bytes = gen::encode(mail);
    require(bytes.size() == 24 + 3 + 60 && bytes[13] == 3 && bytes[23] == 1, "counted text and list");
    auto cut = bytes;
    cut[23] = 2; // two items announced, one sent
    require(throws([&] { (void)gen::decode_as<gen::ZcAckReadRodex>(cut); }), "a count past the end is refused");
    // Entries of different length: a quest with two objectives, then one with none.
    gen::ZcAllQuestList3 quests;
    quests.quests.resize(2);
    quests.quests[0].quest_id = 7578;
    quests.quests[0].hunts.resize(2);
    quests.quests[0].hunts[1].mob_name = "Poring";
    const auto list = gen::encode(quests);
    require(list.size() == 8 + 15 + 2 * 44 + 15 && list[4] == 2, "quest list size and count");
    require(gen::decode_as<gen::ZcAllQuestList3>(list) == [&] { auto q = quests; q.num = 2; q.quests[0].hunt_count = 2; return q; }(),
            "quest list round trip");
    // No packet id: the char server's bare account id (char_clif.cpp:850-853).
    gen::HcAccountId aid;
    aid.aid = 2000006;
    require(gen::encode(aid) == Bytes{0x86, 0x84, 0x1e, 0x00}, "bare account id");
}

} // namespace

int main(int argc, char** argv) {
    try {
        require(argc > 1, "usage: ro_packets_gen_test <protocol/vectors>");
        vector_dir = argv[1];
        public_api();
        generated_codecs();
        table_matches_protocol();
        m0_1_kinds();
        std::cout << "shared vectors: " << shared_vectors(vector_dir) << " round trips\n";
    } catch (const std::exception& e) {
        std::cerr << "FAIL: " << e.what() << '\n';
        return 1;
    }
    std::cout << "packets_gen ok (" << ro::protocol::gen::packets.size() << " packets)\n";
    return 0;
}
