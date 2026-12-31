// social: party / guild / title / pet / misc packets of 421-client-coverage.md §8 items
// 2, 3 and 7 at PACKETVER 20260219 (rathena src/map/packets.hpp, clif.cpp).
#include "windows/social_data.hpp"
#include "windows/guild_window.hpp"
#include "windows/party_window.hpp"
#include "ui/window_data.hpp"

#include <cstdio>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
using Bytes = ro::protocol::Bytes;
Bytes bytes(std::initializer_list<int> list) {
    Bytes out;
    for (const int v : list) out.push_back(std::uint8_t(v));
    return out;
}
void put32(Bytes& b, std::uint32_t v) {
    for (int i = 0; i < 4; ++i) b.push_back(std::uint8_t(v >> (8 * i)));
}
} // namespace

int main() {
    using namespace social;
    // Encoders: opcodes and sizes from the compiled packet table.
    check(encode_change_leader(2000001) == bytes({0xda, 0x07, 0x81, 0x84, 0x1e, 0x00}), "CZ_CHANGE_GROUP_MASTER");
    check(encode_party_options(1, true, false) == bytes({0xd7, 0x07, 1, 0, 0, 0, 1, 0}), "CZ_GROUPINFO_CHANGE_V2");
    check(encode_guild_invite_aid(5, 6, 7).size() == 14 && encode_guild_invite_aid(5, 6, 7)[10] == 7, "CZ_REQ_JOIN_GUILD");
    check(encode_add_new_emblem(10, 3) == bytes({0x46, 0x0b, 10, 0, 0, 0, 3, 0, 0, 0}), "CZ_REQ_ADD_NEW_EMBLEM");
    check(encode_change_title(1034) == bytes({0x2e, 0x0a, 0x0a, 0x04, 0, 0}), "CZ_REQ_CHANGE_TITLE");
    check(encode_pet_act(32) == bytes({0xa9, 0x01, 32, 0, 0, 0}), "CZ_PET_ACT");
    check(encode_rodex_return(9).size() == 6 && encode_rodex_return(9)[0] == 0x98, "CZ_RODEX_RETURN");
    check(encode_reqname_bygid(150000) == bytes({0x69, 0x03, 0xf0, 0x49, 0x02, 0x00}), "CZ_REQNAME_BYGID2");
    check(encode_bare(cz_chopokgi) == bytes({0xed, 0x01}), "CZ_CHOPOKGI");
    check(encode_bare(cz_blocking_play_cancel) == bytes({0x47, 0x04}), "CZ_BLOCKING_PLAY_CANCEL");

    // Pet emotion table (PetEmotionTable.js) and states.
    check(pet_hunger_state(10) == 0 && pet_hunger_state(11) == 1 && pet_hunger_state(76) == 3 && pet_hunger_state(91) == 4,
          "pet hunger states");
    check(pet_friendly_state(100) == 0 && pet_friendly_state(250) == 1 && pet_friendly_state(901) == 4, "pet friendly states");
    check(pet_emotion(0, 0, 0) == 32 && pet_emotion(4, 4, 6) == 30 && pet_emotion(2, 0, 2) == -1, "pet emotion table");
    check(is_super_novice(23) && is_super_novice(4307) && !is_super_novice(0), "super novice jobs");

    // Emblem upload form and answer.
    const std::vector<std::uint8_t> gif{'G', 'I', 'F', '8', '9', 'a'};
    const auto [type, body] = emblem_form(7, "rAthena", "TOKEN", 2000000, gif);
    check(type.starts_with("multipart/form-data; boundary="), "emblem form type");
    check(body.find("name=\"ImgType\"\r\n\r\nGIF") != std::string::npos && body.find("TOKEN") != std::string::npos,
          "emblem form fields");
    check(emblem_version("HTTP/1.0 200 OK\r\n\r\n{\"Type\":1,\"version\":12}") == 12u, "emblem answer");
    check(!emblem_version("HTTP/1.0 400 Bad\r\n\r\n{\"Type\":2}"), "emblem refused");

    // Leaving a party in an instance is refused with the packet that tells of somebody who left.
    check(party_exit("Tester", 0).gone && party_exit("Tester", 0).line == "Tester 離開隊伍", "left the party");
    check(party_exit("Tester", 1).gone && party_exit("Tester", 1).line == "Tester 被踢出隊伍", "expelled");
    check(!party_exit("Tester", 2).gone && !party_exit("Tester", 3).gone, "a refusal changes nothing");

    // Handling.
    PartyState party;
    party.members[2000000].info.account_id = 2000000;
    party.members[2000000].info.leader = true;
    party.members[2000001].info.account_id = 2000001;
    SocialData data;
    data.party = &party;
    data.self_aid = 2000000;
    check(data.party_leader(), "party leader");
    check(data.handle(bytes({0xd8, 0x07, 1, 0, 0, 0, 1, 0})) && data.party_options.exp == 1 && data.party_options.pickup &&
              !data.party_options.division,
          "ZC_REQ_GROUPINFO_CHANGE_V2");
    check(data.take_notices().size() == 3, "party option lines");
    check(data.handle(bytes({0xc9, 0x02, 1})) && data.refuse_invites == true, "ZC_PARTY_CONFIG");
    check(data.handle(bytes({0xb2, 0x0a, 0x81, 0x84, 0x1e, 0x00, 1})) && party.members[2000001].dead, "ZC_GROUP_ISALIVE");
    data.change_leader(2000001);
    data.set_party_options(0, false, true);
    auto out = data.take_outbox();
    check(out.size() == 2 && out[0][0] == 0xda && out[1][0] == 0xd7, "leader actions");
    // The death menu's 原地復活 (generated CZ_STANDING_RESURRECTION, rathena clif_parse_AutoRevive).
    data.standing_resurrection();
    out = data.take_outbox();
    check(out.size() == 1 && out[0] == ro::protocol::Bytes{0x92, 0x02}, "CZ_STANDING_RESURRECTION");

    check(data.handle(bytes({0x4e, 0x01, 0xd7, 0, 0, 0})) && data.guild_menu == 0xd7, "ZC_ACK_GUILD_MENUINTERFACE");
    check(data.handle(bytes({0xeb, 0x01, 1, 0, 0, 0, 100, 0, 50, 0})) && data.guild_spots[1] == std::pair(100, 50),
          "ZC_NOTIFY_POSITION_TO_GUILDM");
    check(data.handle(bytes({0xeb, 0x01, 1, 0, 0, 0, 0xff, 0xff, 0xff, 0xff})) && !data.guild_spots.contains(1),
          "guild mark removed");
    Bytes bans{0x7c, 0x0b, 4 + 68, 0};
    put32(bans, 150001);
    for (int i = 0; i < 40; ++i) bans.push_back(i == 0 ? 'x' : 0);
    for (int i = 0; i < 24; ++i) bans.push_back(i == 0 ? 'T' : 0);
    check(data.handle(bans) && data.ban_list.size() == 1 && data.ban_list[0].char_id == 150001 && data.ban_list[0].name == "T",
          "ZC_BAN_LIST3");
    check(data.handle(bytes({0x27, 0x0b, 6, 0, 3, 17})) && data.castles == std::vector<std::int8_t>{3, 17}, "ZC_GUILD_AGIT_INFO");
    check(data.handle(bytes({0x2f, 0x0a, 0, 0x0a, 0x04, 0, 0})) && data.title == 1034u, "ZC_ACK_CHANGE_TITLE");
    check(data.handle(bytes({0xaa, 0x01, 5, 0, 0, 0, 32, 0, 0, 0})), "ZC_PET_ACT");
    const auto emotes = data.take_emotes();
    check(emotes.size() == 1 && emotes[0].first == 5 && emotes[0].second == 3, "pet emotion");
    Bytes name{0xf7, 0x0a, 3, 0};
    put32(name, 150000);
    for (const char c : std::string("Tester")) name.push_back(std::uint8_t(c));
    name.resize(32);
    check(data.char_name(150000).empty() && data.take_outbox().size() == 1, "name asked once");
    check(data.handle(name) && data.char_name(150000) == "Tester" && data.take_outbox().empty(), "ZC_ACK_REQNAME_BYGID");
    // A potion says who brewed it as soon as the server has answered; what we made ourselves needs no question.
    const std::array<std::uint32_t, 4> theirs{0x00fe, 0, 150001 & 0xffff, 150001 >> 16}, ours{0x00fe, 0, 150123 & 0xffff, 150123 >> 16};
    data.self_cid = 150123;
    data.self_name = "Me";
    check(data.name_on(501, ours, "P") == "Me製造物品 P" && data.take_outbox().empty(), "our own potion");
    check(data.name_on(501, {}, "P") == "P" && data.take_outbox().empty(), "one from a shop");
    check(data.name_on(501, theirs, "P") == "P" && data.take_outbox().size() == 1, "asked once, plain until then");
    Bytes gone{0xf7, 0x0a, 2, 0};
    put32(gone, 150001);
    gone.resize(32);
    check(data.name_on(501, theirs, "P") == "P" && data.take_outbox().empty(), "not asked again");
    check(data.handle(gone) && data.name_on(501, theirs, "P") == "不明製造物品 P", "a maker who is gone");
    data.self_cid = 0;
    check(data.handle(bytes({0xd6, 0x01, 19, 0})) && data.map_type == 19, "ZC_NOTIFY_MAPPROPERTY2");
    check(data.handle(bytes({0x74, 0x02, 9, 0, 0, 0, 0, 0})), "ZC_ACK_MAIL_RETURN");
    data.map_loaded();
    out = data.take_outbox();
    check(out.size() == 1 && out[0] == bytes({0x47, 0x04}), "map loaded");

    // The Super Novice chant (lines need the message table; with none the
    // empty-text lines never match, so nothing is sent).
    std::vector<std::string> messages(800);
    messages[790] = "A";
    messages[791] = "B";
    messages[792] = "C";
    messages[793] = "D";
    data.messages = &messages;
    data.job = 23;
    data.self_name = "Me";
    data.base_exp = 10;
    data.next_exp = 100;
    for (int i = 0; i < 8; ++i) data.said("hi");
    data.said("A");
    data.said("B Me C");
    data.said("D");
    data.said("anything");
    out = data.take_outbox();
    check(out.size() == 1 && out[0] == bytes({0xed, 0x01}), "CZ_CHOPOKGI after the chant");

    if (failures) return 1;
    std::puts("social_test: ok");
    return 0;
}
