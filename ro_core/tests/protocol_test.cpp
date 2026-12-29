// Byte layouts of the M1B packets (docs/5-research/53-server/535-m1b-packets-20260219.md).
#include "ro/pincode.hpp"
#include "ro/protocol.hpp"

#include <algorithm>
#include <array>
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

void put_text(Bytes& b, std::size_t at, const std::string& text) {
    for (std::size_t i = 0; i < text.size(); ++i) b[at + i] = std::uint8_t(text[i]);
}

void encoders() {
    const auto login = encode_login("tester", "secret");
    require(login.size() == 55 && login[0] == 0x64 && login[1] == 0x00, "CA_LOGIN header");
    require(login[2] == 0x7b && login[3] == 0x25 && login[4] == 0x35 && login[5] == 0x01, "CA_LOGIN version 20260219");
    require(std::string(reinterpret_cast<const char*>(&login[6])) == "tester", "CA_LOGIN user at 6");
    require(std::string(reinterpret_cast<const char*>(&login[30])) == "secret", "CA_LOGIN password at 30");
    bool threw = false;
    try {
        static_cast<void>(encode_login(std::string(24, 'x'), "p"));
    } catch (const ProtocolError&) {
        threw = true;
    }
    require(threw, "CA_LOGIN rejects a user name without room for NUL");

    const LoginAccepted accepted{0x11223344, 2000000, 0x55667788, 1, {}};
    const auto enter = encode_char_enter(accepted);
    require(enter.size() == 17 && enter[0] == 0x65 && enter[16] == 1, "CH_ENTER size and sex");
    require(enter[2] == 0x80 && enter[3] == 0x84 && enter[4] == 0x1e && enter[6] == 0x44 && enter[10] == 0x88,
            "CH_ENTER AID, login_id1, login_id2");

    const auto map = encode_map_enter(2000000, 150000, 0x11223344, 0xaabbccdd, 1);
    require(map.size() == 23 && map[0] == 0x36 && map[1] == 0x04, "CZ_ENTER2 0x0436, 23 bytes");
    require(map[14] == 0xdd && map[18] == 0xdd && map[22] == 1, "CZ_ENTER2 tick at 14 and 18, sex at 22");
    require(encode_map_enter(accepted, 150000, 0xaabbccdd) == encode_map_enter(2000000, 150000, 0x11223344, 0xaabbccdd, 1),
            "CZ_ENTER2 of a login carries the sex of the account");
    require(encode_select_char(2) == Bytes{0x66, 0x00, 2}, "CH_SELECT_CHAR");
    require(encode_actor_init() == Bytes{0x7d, 0x00}, "CZ_NOTIFY_ACTORINIT");
    require(encode_request_time(1).size() == 6 && encode_request_time(1)[0] == 0x60, "CZ_REQUEST_TIME2");
}

void decoders() {
    Bytes login(64 + 160);
    put16(login, 0, ac_accept_login);
    put16(login, 2, std::uint16_t(login.size()));
    put32(login, 4, 7);
    put32(login, 8, 2000000);
    put32(login, 12, 9);
    login[46] = 1;
    login[64] = 127, login[65] = 0, login[66] = 0, login[67] = 1;
    put16(login, 68, 6121);
    put_text(login, 70, "rAthena");
    const auto accepted = decode_login_accepted(login);
    require(accepted.login_id1 == 7 && accepted.account_id == 2000000 && accepted.login_id2 == 9 && accepted.sex == 1,
            "AC_ACCEPT_LOGIN header");
    require(accepted.servers.size() == 1 && accepted.servers[0].ip == "127.0.0.1" &&
                accepted.servers[0].port == 6121 && accepted.servers[0].name == "rAthena",
            "AC_ACCEPT_LOGIN char server: network-order IP, little-endian port");

    Bytes list(27 + character_info_size);
    put16(list, 0, hc_accept_enter);
    put16(list, 2, std::uint16_t(list.size()));
    auto* c = &list[27];
    const auto at = [&](std::size_t offset) { return std::size_t(c - list.data()) + offset; };
    put32(list, at(0), 150000);
    put32(list, at(50), 40);
    put32(list, at(58), 45);
    put16(list, at(84), 7);
    put16(list, at(92), 99);
    put_text(list, at(108), "Tester");
    list[at(138)] = 2;
    put_text(list, at(142), "prontera.gat");
    list[at(174)] = 1;
    put32(list, at(4), 1006);
    put32(list, at(12), 500);
    put32(list, at(16), 389);
    put32(list, at(24), 10);
    put16(list, at(48), 9);
    put16(list, at(94), 6);
    list[at(132)] = 5;
    list[at(137)] = 8;
    put32(list, at(36), 0x400000);
    const auto chars = decode_character_list(list);
    require(chars[0].base_exp == 1006 && chars[0].zeny == 500 && chars[0].job_exp == 389 && chars[0].job_level == 10 &&
                chars[0].status_point == 9 && chars[0].skill_point == 6 && chars[0].stats[0] == 5 &&
                chars[0].stats[5] == 8,
            "CHARACTER_INFO levels and points");
    require(chars[0].option == 0x400000, "CHARACTER_INFO effect state");
    require(chars.size() == 1, "HC_ACCEPT_ENTER count");
    require(chars[0].char_id == 150000 && chars[0].hp == 40 && chars[0].max_hp == 45 && chars[0].job == 7 &&
                chars[0].base_level == 99 && chars[0].name == "Tester" && chars[0].slot == 2 &&
                chars[0].map == "prontera.gat" && chars[0].sex == 1,
            "CHARACTER_INFO offsets");

    Bytes zone(156);
    put16(zone, 0, hc_notify_zonesvr);
    put32(zone, 2, 150000);
    put_text(zone, 6, "prontera.gat");
    zone[22] = 127, zone[25] = 1;
    put16(zone, 26, 5121);
    const auto server = decode_zone_server(zone);
    require(server.char_id == 150000 && server.map == "prontera.gat" && server.ip == "127.0.0.1" && server.port == 5121,
            "HC_NOTIFY_ZONESVR");

    // x=156, y=191, dir=4 packed like rathena WBUFPOS.
    Bytes accept(13);
    put16(accept, 0, zc_accept_enter);
    put32(accept, 2, 1234);
    accept[6] = std::uint8_t(156 >> 2);
    accept[7] = std::uint8_t((156 << 6) | ((191 >> 4) & 0x3f));
    accept[8] = std::uint8_t((191 << 4) | 4);
    const auto entered = decode_map_accepted(accept);
    require(entered.server_tick == 1234 && entered.x == 156 && entered.y == 191 && entered.direction == 4,
            "ZC_ACCEPT_ENTER position");

    Bytes move(22);
    put16(move, 0, zc_npcack_mapmove);
    put_text(move, 2, "prontera.gat");
    put16(move, 18, 156);
    put16(move, 20, 191);
    const auto moved = decode_map_move(move);
    require(moved.map == "prontera.gat" && moved.x == 156 && moved.y == 191, "ZC_NPCACK_MAPMOVE");
}

void stream() {
    PacketLengths lengths;
    const auto read = lengths.load_text("// Packet: 0x0999\n"
                                        "\tlength_list[0x0283] = 6;\n"
                                        "packetLen(0x0201, -1)\n"
                                        "packetLen(0x0b18, 4) // comment 0x1234\n");
    require(read == 3 && lengths.length(0x0283) == 6 && lengths.length(0x0201) == -1 && lengths.length(0x0b18) == 4 &&
                !lengths.length(0x0999),
            "Length table: roBrowser and Hercules lines, comments ignored");

    PacketReader reader(lengths);
    // 4 raw bytes, a fixed packet split across two reads, then a variable one.
    reader.feed(Bytes{0x80, 0x84, 0x1e, 0x00, 0x83, 0x02, 1});
    require(reader.take(4) == Bytes{0x80, 0x84, 0x1e, 0x00}, "Raw account ID");
    require(!reader.next(), "Waits for the rest of a fixed packet");
    reader.feed(Bytes{2, 3, 4, 0x01, 0x02, 0x05, 0x00, 9});
    require(reader.next() == Bytes{0x83, 0x02, 1, 2, 3, 4}, "Fixed packet reassembled");
    require(reader.next() == Bytes{0x01, 0x02, 0x05, 0x00, 9}, "Variable packet uses its length field");
    require(!reader.next() && reader.buffered() == 0, "Stream drained");

    reader.feed(Bytes{0x34, 0x12, 0, 0});
    bool threw = false;
    try {
        static_cast<void>(reader.next());
    } catch (const ProtocolError&) {
        threw = true;
    }
    require(threw, "Unknown packet stops instead of guessing");

    // ro_server's own packets are not in rathena's packet table: the fixed list must carry them, or the
    // client drops the connection on the first one (2026-12-19: 0x7f00 after boss55).
    PacketLengths known;
    add_known_lengths(known);
    require(known.length(0x7f00) == -1, "ZC_ROSERVER_BOSS_MARKS has a variable length");
}

void movement() {
    // CZ_REQUEST_MOVE2 packs the target like WBUFPOS (rathena clif.cpp).
    const auto move = encode_request_move({156, 191});
    require(move.size() == 5 && packet_id(move) == cz_request_move, "Move request header");
    require(move[2] == (156 >> 2) && move[3] == std::uint8_t((156 << 6) | ((191 >> 4) & 0x3f)) &&
                move[4] == std::uint8_t(191 << 4),
            "Move request position");

    // ZC_NOTIFY_PLAYERMOVE with WBUFPOS2 from (150, 180) to (1000, 513).
    Bytes walk(12, 0);
    put16(walk, 0, zc_notify_playermove);
    put32(walk, 2, 12345);
    const int x0 = 150, y0 = 180, x1 = 1000, y1 = 513;
    walk[6] = std::uint8_t(x0 >> 2);
    walk[7] = std::uint8_t((x0 << 6) | ((y0 >> 4) & 0x3f));
    walk[8] = std::uint8_t((y0 << 4) | ((x1 >> 6) & 0x0f));
    walk[9] = std::uint8_t((x1 << 2) | ((y1 >> 8) & 0x03));
    walk[10] = std::uint8_t(y1);
    walk[11] = 0x88;
    const auto moved = decode_player_move(walk);
    require(moved.start_time == 12345 && moved.from == Cell{150, 180} && moved.to == Cell{1000, 513},
            "Player move cells");

    // ZC_NOTIFY_STANDENTRY (0x09ff, 108 bytes) for an NPC facing west.
    Bytes idle(108, 0);
    put16(idle, 0, zc_unit_idle);
    put16(idle, 2, 108);
    idle[4] = 6;
    put32(idle, 5, 110000123);
    put16(idle, 13, 200);
    put16(idle, 23, 4000);
    put16(idle, 35, 17);
    put16(idle, 37, 5);
    put16(idle, 39, 22);
    put16(idle, 45, 1);
    put16(idle, 47, 3);
    idle[62] = 1;
    idle[63] = std::uint8_t(156 >> 2);
    idle[64] = std::uint8_t((156 << 6) | ((191 >> 4) & 0x3f));
    idle[65] = std::uint8_t((191 << 4) | 2);
    idle[68] = unit_sitting;
    put16(idle, 69, 99);
    put_text(idle, 84, "Guard");
    const auto npc = decode_unit_entry(idle);
    require(npc.kind == 6 && npc.id == 110000123 && npc.speed == 200 && npc.look.job == 4000, "Idle unit header");
    require(npc.look.head_bottom == 17 && npc.look.head_top == 5 && npc.look.head_mid == 22 && npc.look.robe == 3,
            "Idle unit headgear");
    require(npc.at == Cell{156, 191} && npc.direction == 2 && !npc.walking_to && npc.level == 99 &&
                npc.name == "Guard" && npc.head_direction == 1 && npc.look.sex == 1 && npc.state == unit_sitting,
            "Idle unit position and name");
    require(sprite_direction(npc.direction) == 2 && sprite_direction(0) == 4 && sprite_direction(6) == 6,
            "Server direction to sprite direction");

    // ZC_NOTIFY_MOVEENTRY (0x09fd, 114 bytes): moveStartTime shifts the rest by 4.
    Bytes walking(114, 0);
    put16(walking, 0, zc_unit_walking);
    put16(walking, 2, 114);
    put32(walking, 5, 2000001);
    put32(walking, 9, 150001);
    put16(walking, 35, 17);
    put32(walking, 37, 777);
    put16(walking, 41, 5);
    put16(walking, 51, 4);
    std::copy(walk.begin() + 6, walk.end(), walking.begin() + 67);
    put16(walking, 75, 12);
    put_text(walking, 90, "Walker");
    const auto walker = decode_unit_entry(walking);
    require(walker.id == 2000001 && walker.char_id == 150001 && walker.move_start_time == 777 &&
                walker.look.head_top == 5 && walker.look.robe == 4,
            "Walking unit fields");
    require(walker.at == Cell{150, 180} && walker.walking_to == Cell{1000, 513} && walker.level == 12 &&
                walker.name == "Walker",
            "Walking unit path and name");

    // HP of a damaged monster: maxHP and HP follow clevel and font.
    put32(walking, 79, 55);
    put32(walking, 83, 21);
    const auto hurt = decode_unit_entry(walking);
    require(hurt.max_hp == 55 && hurt.hp == 21, "Walking unit HP");
    put32(idle, 73, 0xffffffffu);
    put32(idle, 77, 0xffffffffu);
    require(decode_unit_entry(idle).hp == -1 && decode_unit_entry(idle).max_hp == -1, "Idle unit without HP");
    Bytes spawn(107, 0);
    put16(spawn, 0, zc_unit_spawn);
    put16(spawn, 2, 107);
    put16(spawn, 68, 7);
    put32(spawn, 72, 100);
    put32(spawn, 76, 40);
    put_text(spawn, 83, "Poring");
    const auto fresh = decode_unit_entry(spawn);
    require(fresh.level == 7 && fresh.max_hp == 100 && fresh.hp == 40 && fresh.name == "Poring", "Spawn unit fields");
    // isBoss (rathena e_mob_bosstype) right after HP: 80 in NEWENTRY, 81 in
    // STANDENTRY, 87 in MOVEENTRY (packets_struct.hpp; protocol/packets.yaml is_boss).
    require(fresh.is_boss == 0, "Spawn unit isBoss default");
    spawn[80] = 2;
    require(decode_unit_entry(spawn).is_boss == 2, "Spawn unit isBoss (MVP)");
    idle[81] = 1;
    require(decode_unit_entry(idle).is_boss == 1, "Idle unit isBoss (mini-boss)");
    walking[87] = 2;
    require(decode_unit_entry(walking).is_boss == 2, "Walking unit isBoss");

    Bytes hp(14, 0);
    put16(hp, 0, zc_hp_info);
    put32(hp, 2, 7);
    put32(hp, 6, 30);
    put32(hp, 10, 60);
    const auto info = decode_hp_info(hp);
    require(info.id == 7 && info.hp == 30 && info.max_hp == 60, "ZC_HP_INFO");

    // Combat.
    const auto attack = encode_attack(0x1234567b);
    require(attack.size() == 7 && packet_id(attack) == cz_request_act && attack[2] == 0x7b && attack[6] == dmg_repeat,
            "Attack request");
    require(encode_attack(1, false)[6] == dmg_normal && encode_stop_attack().size() == 2 &&
                encode_restart(0) == Bytes{0xb2, 0x00, 0},
            "Single attack, stop and restart");
    Bytes act(34, 0);
    put16(act, 0, zc_notify_act);
    put32(act, 2, 2000000);
    put32(act, 6, 110000123);
    put32(act, 14, 1872);
    put32(act, 18, 480);
    put32(act, 22, 17);
    put16(act, 27, 1);
    act[29] = dmg_critical;
    const auto hit = decode_damage(act);
    require(hit.source == 2000000 && hit.target == 110000123 && hit.attack_motion_ms == 1872 &&
                hit.damage_motion_ms == 480 && hit.damage == 17 && hit.hits == 1 && hit.type == dmg_critical,
            "ZC_NOTIFY_ACT");
    Bytes away(16, 0);
    put16(away, 0, zc_attack_failure_for_distance);
    put32(away, 2, 9);
    put16(away, 6, 100);
    put16(away, 8, 120);
    put16(away, 10, 90);
    put16(away, 12, 110);
    put16(away, 14, 1);
    const auto miss = decode_attack_out_of_range(away);
    require(miss.target == 9 && miss.target_at == Cell{100, 120} && miss.from == Cell{90, 110} && miss.range == 1,
            "Attack out of range");
    require(decode_attack_range(Bytes{0x3a, 0x01, 9, 0}) == 9, "Attack range");
    const auto sit = encode_sit(true), stand = encode_sit(false);
    require(sit.size() == 7 && packet_id(sit) == cz_request_act && sit[2] == 0 && sit[6] == dmg_sit_down &&
                stand[6] == dmg_stand_up,
            "Sit and stand requests");
    // CZ_CHANGE_DIRECTION2 0x0361: head dir u16 at 2, dir u8 at 4 (clif_parse_ChangeDir).
    require(encode_change_direction(2, 5) == Bytes{0x61, 0x03, 2, 0, 5}, "Change direction request");
    require(encode_change_direction(0, 9) == Bytes{0x61, 0x03, 0, 0, 1}, "Change direction keeps 0-7");
    Bytes refused(14, 0);
    put16(refused, 0, zc_ack_touseskill);
    put16(refused, 2, 1);
    put32(refused, 4, 2);
    refused[13] = 0;
    const auto failure = decode_skill_failure(refused);
    require(failure.skill == 1 && failure.btype == 2 && failure.cause == 0, "ZC_ACK_TOUSESKILL");

    // Items on the ground.
    Bytes entry(19, 0);
    put16(entry, 0, zc_item_entry);
    put32(entry, 2, 4001);
    put32(entry, 6, 909);
    entry[10] = 1;
    put16(entry, 11, 150);
    put16(entry, 13, 160);
    put16(entry, 15, 3);
    entry[17] = 6;
    entry[18] = 9;
    const auto lying = decode_ground_item(entry);
    require(lying.id == 4001 && lying.item_id == 909 && lying.identified && lying.at == Cell{150, 160} &&
                lying.amount == 3 && lying.sub_x == 6 && lying.sub_y == 9 && !lying.dropped,
            "ZC_ITEM_ENTRY");
    Bytes fall(24, 0);
    put16(fall, 0, zc_item_fall_entry);
    put32(fall, 2, 4002);
    put32(fall, 6, 512);
    put16(fall, 10, 0);
    fall[12] = 1;
    put16(fall, 13, 151);
    put16(fall, 15, 161);
    fall[17] = 3;
    fall[18] = 12;
    put16(fall, 19, 2);
    const auto dropped = decode_ground_item(fall);
    require(dropped.id == 4002 && dropped.item_id == 512 && dropped.identified && dropped.at == Cell{151, 161} &&
                dropped.sub_x == 3 && dropped.sub_y == 12 && dropped.amount == 2 && dropped.dropped,
            "ZC_ITEM_FALL_ENTRY");
    require(decode_item_disappear(Bytes{0xa1, 0x00, 0xa2, 0x0f, 0, 0}) == 4002, "ZC_ITEM_DISAPPEAR");
    require(encode_pickup(4001) == Bytes{0x62, 0x03, 0xa1, 0x0f, 0, 0}, "CZ_ITEM_PICKUP");
    Bytes ack(70, 0);
    put16(ack, 0, zc_item_pickup_ack);
    put16(ack, 2, 5);
    put16(ack, 4, 3);
    put32(ack, 6, 909);
    ack[10] = 1;
    ack[33] = 0;
    const auto got = decode_pickup_result(ack);
    require(got.inventory_index == 5 && got.amount == 3 && got.item_id == 909 && got.identified && got.result == 0,
            "ZC_ITEM_PICKUP_ACK");
    // A +9 weapon with a card, an option and grade (clif_additem fields).
    Bytes gear_ack(70, 0);
    put16(gear_ack, 0, zc_item_pickup_ack);
    put16(gear_ack, 2, 7);
    put16(gear_ack, 4, 1);
    put32(gear_ack, 6, 1201);
    gear_ack[10] = 1;
    gear_ack[11] = 1;
    put32(gear_ack, 12, 4001);
    put32(gear_ack, 24, 4002);
    put32(gear_ack, 28, 2);
    gear_ack[32] = it_weapon;
    put32(gear_ack, 34, 1234);
    put16(gear_ack, 38, 2);
    put16(gear_ack, 40, 1);
    put16(gear_ack, 42, 5);
    gear_ack[44] = 3;
    gear_ack[65] = 1;
    put16(gear_ack, 66, 2);
    gear_ack[68] = 9;
    gear_ack[69] = 2;
    const auto picked = decode_pickup_result(gear_ack);
    const auto slot = picked.as_item();
    require(slot.index == 7 && slot.item_id == 1201 && slot.refine == 9 && slot.grade == 2 && slot.damaged &&
                slot.cards[0] == 4001 && slot.cards[3] == 4002 && slot.location == 2 && slot.equipment &&
                slot.expire_time == 1234 && slot.bind_on_equip == 2 && slot.options[0].index == 1 &&
                slot.options[0].value == 5 && slot.options[0].param == 3 && slot.option_count == 1 && slot.favorite &&
                slot.look == 2,
            "ZC_ITEM_PICKUP_ACK refine, cards and options");

    // Inventory: one normal entry (34 bytes) and one equipment entry (68).
    Bytes normal(5 + 34, 0);
    put16(normal, 0, zc_inventory_itemlist_normal);
    put16(normal, 2, std::uint16_t(normal.size()));
    put16(normal, 5, 2);
    put32(normal, 7, 512);
    normal[11] = it_healing;
    put16(normal, 12, 7);
    normal[38] = 1;
    const auto bag = decode_inventory_list(normal);
    require(bag.inventory_type == 0 && bag.items.size() == 1 && bag.items[0].index == 2 &&
                bag.items[0].item_id == 512 && bag.items[0].type == it_healing && bag.items[0].amount == 7 &&
                bag.items[0].identified && !bag.items[0].equipment,
            "Normal inventory list");
    Bytes worn(5 + 68, 0);
    put16(worn, 0, zc_inventory_itemlist_equip);
    put16(worn, 2, std::uint16_t(worn.size()));
    put16(worn, 5, 3);
    put32(worn, 7, 1201);
    worn[11] = it_weapon;
    put32(worn, 12, 2);
    put32(worn, 16, 2);
    put32(worn, 5 + 15, 4001);  // cards
    put16(worn, 5 + 37, 2);     // wItemSpriteNumber
    worn[5 + 39] = 1;           // option_count
    put16(worn, 5 + 40, 7);     // option 1 index
    worn[70] = 4;
    worn[71] = 1;               // grade
    worn[72] = 1 | 2;           // identified, damaged
    const auto gear = decode_inventory_list(worn);
    require(gear.items.size() == 1 && gear.items[0].item_id == 1201 && gear.items[0].type == it_weapon &&
                gear.items[0].location == 2 && gear.items[0].wear_state == 2 && gear.items[0].refine == 4 &&
                gear.items[0].amount == 1 && gear.items[0].identified && gear.items[0].equipment,
            "Equipment inventory list");
    require(gear.items[0].cards[0] == 4001 && gear.items[0].look == 2 && gear.items[0].option_count == 1 &&
                gear.items[0].options[0].index == 7 && gear.items[0].grade == 1 && gear.items[0].damaged,
            "Equipment inventory list cards and options");
    // review ro_core#39: an option_count above the five option slots.
    auto many_options = worn;
    many_options[5 + 39] = 200;
    require(decode_inventory_list(many_options).items.at(0).option_count == 5, "option_count clamped to 5");

    // cr-1205 P2: NORMALITEM_INFO WearState is where the ammo can go
    // (rathena clif_item_normal: id->equip), not where it is worn. Bytes as
    // rathena sends an unworn arrow: index 4, Arrow 1750, IT_AMMO (10),
    // count 500, WearState EQP_AMMO (0x8000), identified.
    const Bytes ammo_list{0x09, 0x0b, 0x27, 0x00, 0x00,  // ZC_INVENTORY_ITEMLIST_NORMAL, 39 bytes, invType 0
                          0x04, 0x00, 0xd6, 0x06, 0x00, 0x00, 0x0a, 0xf4, 0x01, 0x00, 0x80, 0x00, 0x00,
                          0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                          0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01};
    const auto quiver = decode_inventory_list(ammo_list);
    require(quiver.items.size() == 1 && quiver.items[0].index == 4 && quiver.items[0].item_id == 1750 &&
                quiver.items[0].type == 10 && quiver.items[0].amount == 500 &&
                quiver.items[0].location == equip::ammo && quiver.items[0].wear_state == 0 &&
                quiver.items[0].identified,
            "Ammo in the normal inventory list: location set, not worn");
    auto broken = normal;
    put16(broken, 2, 20);
    bool partial_rejected = false;
    try {
        static_cast<void>(decode_inventory_list(broken));
    } catch (const ProtocolError&) {
        partial_rejected = true;
    }
    require(partial_rejected, "Partial inventory entry accepted");
    const auto thrown = decode_item_removed(Bytes{0xaf, 0x00, 5, 0, 2, 0});
    Bytes deleted(8, 0);
    put16(deleted, 0, zc_delete_item_from_body);
    put16(deleted, 4, 6);
    put16(deleted, 6, 3);
    const auto removed = decode_item_removed(deleted);
    require(thrown.index == 5 && thrown.amount == 2 && removed.index == 6 && removed.amount == 3, "Item removed");
    require(encode_use_item(2, 2000000) == Bytes{0x39, 0x04, 2, 0, 0x80, 0x84, 0x1e, 0}, "CZ_USE_ITEM2");
    Bytes used(15, 0);
    put16(used, 0, zc_use_item_ack);
    put16(used, 2, 2);
    put32(used, 4, 512);
    put32(used, 8, 2000000);
    put16(used, 12, 6);
    used[14] = 1;
    const auto use = decode_use_item_result(used);
    require(use.index == 2 && use.item_id == 512 && use.user == 2000000 && use.amount == 6 && use.ok, "ZC_USE_ITEM_ACK");

    require(display_name("Guard#prt1") == "Guard" && display_name("Tester") == "Tester", "Name before #");
    require(display_name("\xe6\xb8\xac\xe8\xa9\xa6") == "\xe6\xb8\xac\xe8\xa9\xa6", "UTF-8 name kept");
    require(display_name("A\xb4\xfa") == "A??", "Non-UTF-8 bytes replaced");

    // Signs that rathena's scripts keep in EUC-KR.
    require(readable_text("Mansion Manager \xa5\xe1#172nw01") == "Mansion Manager \xce\xb1#172nw01", "Greek in EUC-KR");
    require(readable_text("\xa2\xba Storage 1") == "\xe2\x96\xb6 Storage 1", "a sign in EUC-KR");
    require(readable_text("Se\xf1orita") == "Se\xc3\xb1orita", "Latin-1, which is no EUC-KR");
    require(readable_text("\xe6\xb8\xac\xe8\xa9\xa6 ok") == "\xe6\xb8\xac\xe8\xa9\xa6 ok", "UTF-8 stays");
    require(readable_text("\xe6\xb8\xac\xe8\xa9") == "\xe6\xb8\xac\xe8\xa9", "UTF-8 cut to its field stays");
    const auto menu_text = std::string("\xa2\xba Storage 1::\xa2\xba Cancel");
    Bytes menu(8 + menu_text.size() + 1);
    put16(menu, 0, zc_menu_list);
    put16(menu, 2, std::uint16_t(menu.size()));
    std::copy(menu_text.begin(), menu_text.end(), menu.begin() + 8);
    require(decode_npc_dialog(menu).options == std::vector<std::string>{"\xe2\x96\xb6 Storage 1", "\xe2\x96\xb6 Cancel"},
            "a menu in EUC-KR");
}

void status() {
    Bytes par(8, 0);
    put16(par, 0, zc_par_change);
    put16(par, 2, sp_base_level);
    put32(par, 4, 12);
    Bytes longlong(12, 0);
    put16(longlong, 0, zc_longlongpar_change);
    put16(longlong, 2, sp_base_exp);
    put32(longlong, 4, 5);
    put32(longlong, 8, 1); // 0x1'00000005
    Bytes cost{0xbe, 0x00, sp_ustr, 0, 3};
    const auto level = decode_parameter(par);
    const auto exp = decode_parameter(longlong);
    const auto next = decode_parameter(cost);
    require(level.id == sp_base_level && level.value == 12, "ZC_PAR_CHANGE");
    require(exp.id == sp_base_exp && exp.value == 0x100000005LL, "ZC_LONGLONGPAR_CHANGE");
    require(next.id == sp_ustr && next.value == 3, "ZC_STATUS_CHANGE");

    Bytes summary(44, 0);
    put16(summary, 0, zc_status);
    put16(summary, 2, 48);
    for (int i = 0; i < 6; ++i) {
        summary[4 + 2 * i] = std::uint8_t(1 + i);
        summary[5 + 2 * i] = 2;
    }
    put16(summary, 16, 25);
    put16(summary, 32, 9);
    put16(summary, 40, 156);
    const auto st = decode_status(summary);
    require(st.points == 48 && st.stats[0] == 1 && st.stats[5] == 6 && st.costs[3] == 2 && st.atk == 25 &&
                st.hit == 9 && st.aspd == 156,
            "ZC_STATUS");

    Bytes couple(14, 0);
    put16(couple, 0, zc_couplestatus);
    put32(couple, 2, sp_dex);
    put32(couple, 6, 9);
    put32(couple, 10, 2);
    const auto dex = decode_couple_status(couple);
    require(dex.id == sp_dex && dex.base == 9 && dex.bonus == 2, "ZC_COUPLESTATUS");

    require(encode_status_up(sp_str, 1) == Bytes{0xbb, 0x00, 13, 0, 1}, "CZ_STATUS_CHANGE");
    const auto ack = decode_status_up_result(Bytes{0xbc, 0x00, 13, 0, 1, 7});
    require(ack.id == sp_str && ack.ok && ack.value == 7, "ZC_STATUS_CHANGE_ACK");
    Bytes effect(10, 0);
    put16(effect, 0, zc_notify_effect);
    put32(effect, 2, 2000000);
    put32(effect, 6, 1);
    const auto fx = decode_notify_effect(effect);
    require(fx.id == 2000000 && fx.effect == 1, "ZC_NOTIFY_EFFECT");
}

void skills() {
    Bytes list(4 + 2 * 37, 0);
    put16(list, 0, zc_skillinfo_list);
    put16(list, 2, std::uint16_t(list.size()));
    put16(list, 4, 1);
    put16(list, 10, 9);
    put_text(list, 16, "NV_BASIC");
    put16(list, 41, 142);
    put32(list, 43, inf_self);
    put16(list, 47, 0);
    put16(list, 49, 5);
    put16(list, 51, 1);
    put_text(list, 53, "NV_FIRSTAID");
    list[77] = 1;
    const auto got = decode_skill_list(list);
    require(got.size() == 2 && got[0].id == 1 && got[0].level == 9 && got[0].name == "NV_BASIC" &&
                !got[0].upgradable && got[1].id == 142 && got[1].target == inf_self && got[1].sp == 5 &&
                got[1].range == 1 && got[1].upgradable,
            "ZC_SKILLINFO_LIST");
    Bytes update{0x0e, 0x01, 142, 0, 1, 0, 3, 0, 1, 0, 0};
    const auto up = decode_skill_entry(update);
    require(up.id == 142 && up.level == 1 && up.sp == 3 && up.range == 1 && !up.upgradable, "ZC_SKILLINFO_UPDATE");
    require(encode_upgrade_skill(142) == Bytes{0x12, 0x01, 142, 0}, "CZ_UPGRADE_SKLVL");
    require(encode_use_skill(1, 142, 2000000) == Bytes{0x38, 0x04, 1, 0, 142, 0, 0x80, 0x84, 0x1e, 0},
            "CZ_USE_SKILL");
    require(encode_use_skill_ground(3, 18, {150, 180}) == Bytes{0x66, 0x03, 3, 0, 18, 0, 150, 0, 180, 0},
            "CZ_USE_SKILL_TOGROUND");

    Bytes cast(29, 0);
    put16(cast, 0, zc_useskill_ack);
    put32(cast, 2, 2000000);
    put32(cast, 6, 110000);
    put16(cast, 10, 150);
    put16(cast, 12, 180);
    put16(cast, 14, 19);
    put32(cast, 20, 1500);
    const auto c = decode_skill_cast(cast);
    require(c.source == 2000000 && c.target == 110000 && c.at.x == 150 && c.at.y == 180 && c.skill == 19 &&
                c.delay == 1500,
            "ZC_USESKILL_ACK");
    Bytes hit(33, 0);
    put16(hit, 0, zc_notify_skill);
    put16(hit, 2, 5);
    put32(hit, 4, 2000000);
    put32(hit, 8, 110000);
    put32(hit, 24, 42);
    put16(hit, 28, 3);
    put16(hit, 30, 1);
    hit[32] = 8;
    const auto h = decode_skill_hit(hit);
    require(h.skill == 5 && h.source == 2000000 && h.target == 110000 && h.damage == 42 && h.level == 3 &&
                h.count == 1 && h.action == 8,
            "ZC_NOTIFY_SKILL");
    Bytes used(17, 0);
    put16(used, 0, zc_use_skill);
    put16(used, 2, 142);
    put32(used, 4, 1);
    put32(used, 8, 2000000);
    put32(used, 12, 2000000);
    used[16] = 1;
    const auto u = decode_skill_used(used);
    require(u.skill == 142 && u.level == 1 && u.target == 2000000 && u.source == 2000000 && u.ok, "ZC_USE_SKILL");
    const auto heal = decode_recovery(Bytes{0x27, 0x0a, sp_hp, 0, 5, 0, 0, 0});
    require(heal.id == sp_hp && heal.amount == 5, "ZC_RECOVERY");
    const auto delay = decode_skill_delay(Bytes{0x3d, 0x04, 142, 0, 0xe8, 0x03, 0, 0});
    require(delay.skill == 142 && delay.delay == 1000, "ZC_SKILL_POSTDELAY");
}

void chat() {
    const auto line = encode_chat("Tester", "hi");
    require(line.size() == 4 + 11 + 1 && line[0] == 0xf3 && line[2] == 16 &&
                std::string(line.begin() + 4, line.end() - 1) == "Tester : hi" && line.back() == 0,
            "CZ_REQUEST_CHAT");
    const auto wis = encode_whisper("Bob", "yo");
    require(wis.size() == 31 && wis[0] == 0x96 && wis[2] == 31 && wis[4] == 'B' && wis[7] == 0 && wis[28] == 'y' &&
                wis[30] == 0,
            "CZ_WHISPER");

    Bytes notify{0x8d, 0x00, 0, 0, 0x80, 0x84, 0x1e, 0, 'A', ' ', ':', ' ', 'x', 0};
    notify[2] = std::uint8_t(notify.size());
    const auto other = decode_chat(notify);
    require(other.id == 2000000 && other.text == "A : x", "ZC_NOTIFY_CHAT");
    Bytes npc{0xc1, 0x02, 0, 0, 1, 0, 0, 0, 0x00, 0x00, 0xff, 0, 'h', 'e', 'y', 0};
    npc[2] = std::uint8_t(npc.size());
    const auto said = decode_chat(npc);
    require(said.id == 1 && said.text == "hey" && said.color == 0x0000ff, "ZC_NPC_CHAT (BGR to RGB)");

    Bytes whisper(33 + 3, 0);
    put16(whisper, 0, zc_whisper);
    put16(whisper, 2, std::uint16_t(whisper.size()));
    put32(whisper, 4, 2000001);
    put_text(whisper, 8, "Bob");
    put_text(whisper, 33, "yo");
    const auto heard = decode_whisper(whisper);
    require(heard.from_id == 2000001 && heard.from == "Bob" && heard.text == "yo" && !heard.admin, "ZC_WHISPER");
    require(decode_whisper_result(Bytes{0xdf, 0x09, 1, 0, 0, 0, 0}) == 1, "ZC_ACK_WHISPER");
    const auto msg = decode_table_message(Bytes{0xcd, 0x09, 0x10, 0x07, 0xff, 0, 0, 0});
    require(msg.id == 0x0710 && msg.color == 0xff0000, "ZC_MSG_COLOR");
}

void npc() {
    require(encode_contact_npc(110000) == Bytes{0x90, 0x00, 0xb0, 0xad, 0x01, 0x00, 1}, "CZ_CONTACTNPC");
    require(encode_choose_menu(5, 2) == Bytes{0xb8, 0x00, 5, 0, 0, 0, 2}, "CZ_CHOOSE_MENU");
    require(encode_next_dialog(5) == Bytes{0xb9, 0x00, 5, 0, 0, 0}, "CZ_REQ_NEXT_SCRIPT");
    require(encode_input_number(5, 7) == Bytes{0x43, 0x01, 5, 0, 0, 0, 7, 0, 0, 0}, "CZ_INPUT_EDITDLG");
    require(encode_input_text(5, "ab") == Bytes{0xd5, 0x01, 11, 0, 5, 0, 0, 0, 'a', 'b', 0}, "CZ_INPUT_EDITDLGSTR");
    require(encode_close_dialog(5) == Bytes{0x46, 0x01, 5, 0, 0, 0}, "CZ_CLOSE_DIALOG");
    Bytes say{0xb4, 0x00, 0, 0, 5, 0, 0, 0, '^', 'f', 'f', '0', '0', '0', '0', 'H', 'i', 0};
    say[2] = std::uint8_t(say.size());
    const auto line = decode_npc_dialog(say);
    require(line.kind == NpcDialog::Kind::say && line.npc == 5 && line.message == "^ff0000Hi", "ZC_SAY_DIALOG");
    Bytes menu{0xb7, 0x00, 0, 0, 5, 0, 0, 0, 'A', ':', 'B', ':', ':', 'C', 0};
    menu[2] = std::uint8_t(menu.size());
    const auto list = decode_npc_dialog(menu);
    require(list.kind == NpcDialog::Kind::menu && list.options.size() == 3 && list.options[1] == "B" &&
                list.options[2] == "C",
            "ZC_MENU_LIST, an empty option is none");
    require(decode_npc_dialog(Bytes{0xb5, 0x00, 5, 0, 0, 0}).kind == NpcDialog::Kind::next, "ZC_WAIT_DIALOG");
}

void equipment() {
    require(encode_wear_equip(5, 0x2) == Bytes{0x98, 0x09, 5, 0, 2, 0, 0, 0}, "CZ_REQ_WEAR_EQUIP");
    require(encode_takeoff_equip(5) == Bytes{0xab, 0x00, 5, 0}, "CZ_REQ_TAKEOFF_EQUIP");
    require(encode_drop_item(5, 3) == Bytes{0x63, 0x03, 5, 0, 3, 0}, "CZ_ITEM_THROW");
    const auto wear = decode_wear_result(Bytes{0x99, 0x09, 5, 0, 0x22, 0, 0, 0, 1, 0, 0});
    require(wear.index == 5 && wear.location == 0x22 && wear.sprite == 1 && wear.result == 0, "ZC_REQ_WEAR_EQUIP_ACK");
    const auto off = decode_takeoff_result(Bytes{0x9a, 0x09, 5, 0, 0x02, 0, 0, 0, 0});
    require(off.index == 5 && off.location == 2 && off.ok, "ZC_REQ_TAKEOFF_EQUIP_ACK");
    const auto change = decode_sprite_change(Bytes{0xd7, 0x01, 0x80, 0x84, 0x1e, 0, 2, 1, 0, 0, 0, 7, 0, 0, 0});
    require(change.id == 2000000 && change.type == 2 && change.value == 1 && change.value2 == 7, "ZC_SPRITE_CHANGE");
    Look look;
    require(apply_sprite_change(look, change) && look.weapon == 1 && look.shield == 7, "LOOK_WEAPON");
    require(!apply_sprite_change(look, {0, 9, 1, 0}), "LOOK_SHOES is not kept");
    require(decode_resurrection(Bytes{0x48, 0x01, 0x80, 0x84, 0x1e, 0, 0, 0}) == 2000000, "ZC_RESURRECTION");

    Bytes list(271, 0);
    put16(list, 0, zc_shortcut_key_list);
    list[2] = 1;
    list[5 + 7 * 3] = 1;
    put32(list, 5 + 7 * 3 + 1, 142);
    put16(list, 5 + 7 * 3 + 5, 1);
    put32(list, 5 + 1, 501);
    const auto keys = decode_hotkey_list(list);
    require(keys.row == 1 && keys.keys.size() == 38 && !keys.keys[0].skill && keys.keys[0].id == 501 &&
                keys.keys[3] == Hotkey{true, 142, 1},
            "ZC_SHORTCUT_KEY_LIST");
    require(encode_hotkey_change(0, 3, {true, 142, 1}) == Bytes{0x21, 0x0b, 0, 0, 3, 0, 1, 142, 0, 0, 0, 1, 0},
            "CZ_SHORTCUT_KEY_CHANGE2");
    require(encode_hotkey_row(0, 2) == Bytes{0x22, 0x0b, 0, 0, 2}, "CZ_SHORTCUTKEYBAR_ROTATE2");

    require(decode_deal_type(Bytes{0xc4, 0x00, 5, 0, 0, 0}) == 5, "ZC_SELECT_DEALTYPE");
    require(encode_deal_type(5, true) == Bytes{0xc5, 0x00, 5, 0, 0, 0, 1}, "CZ_ACK_SELECT_DEALTYPE");
    Bytes buy(4 + 19, 0);
    put16(buy, 0, zc_pc_purchase_itemlist);
    put16(buy, 2, std::uint16_t(buy.size()));
    put32(buy, 4, 501);
    put32(buy, 8, 50);
    put32(buy, 12, 45);
    buy[16] = 0;
    const auto stock = decode_buy_list(buy);
    require(stock.size() == 1 && stock[0].item_id == 501 && stock[0].price == 50 && stock[0].discount_price == 45,
            "ZC_PC_PURCHASE_ITEMLIST");
    Bytes sell(4 + 10, 0);
    put16(sell, 0, zc_pc_sell_itemlist);
    put16(sell, 2, std::uint16_t(sell.size()));
    put16(sell, 4, 7);
    put32(sell, 6, 3);
    put32(sell, 10, 4);
    const auto offer = decode_sell_list(sell);
    require(offer.size() == 1 && offer[0].index == 7 && offer[0].price == 3 && offer[0].overcharge == 4,
            "ZC_PC_SELL_ITEMLIST");
    const BuyOrder orders[]{{2, 501}};
    require(encode_buy(orders) == Bytes{0xc8, 0x00, 10, 0, 2, 0, 0xf5, 0x01, 0, 0}, "CZ_PC_PURCHASE_ITEMLIST");
    const SellOrder sales[]{{7, 1}};
    require(encode_sell(sales) == Bytes{0xc9, 0x00, 8, 0, 7, 0, 1, 0}, "CZ_PC_SELL_ITEMLIST");
    // review ro_core#10: (32768 - 4) / 6 = 5460 orders fit; one more would
    // pass rathena's 32768-byte limit (and 10923 would wrap the length).
    const auto throws = [](auto make) {
        try {
            static_cast<void>(make());
        } catch (const ProtocolError&) {
            return true;
        }
        return false;
    };
    const std::vector<BuyOrder> most_buys(5460, BuyOrder{1, 501}), too_many_buys(5461, BuyOrder{1, 501});
    require(encode_buy(most_buys).size() == 4 + 5460 * 6 && throws([&] { return encode_buy(too_many_buys); }),
            "CZ_PC_PURCHASE_ITEMLIST size limit");
    const std::vector<SellOrder> most_sales(8191, SellOrder{1, 1}), too_many_sales(16384, SellOrder{1, 1});
    require(encode_sell(most_sales).size() == 4 + 8191 * 4 && throws([&] { return encode_sell(too_many_sales); }),
            "CZ_PC_SELL_ITEMLIST size limit");
    require(decode_shop_result(Bytes{0xca, 0x00, 1}) == 1, "ZC_PC_PURCHASE_RESULT");
    require(encode_emotion(2) == Bytes{0xbf, 0x00, 2}, "CZ_REQ_EMOTION");
    const auto emote = decode_emotion(Bytes{0xc0, 0x00, 0x80, 0x84, 0x1e, 0, 18});
    require(emote.id == 2000000 && emote.type == 18, "ZC_EMOTION");

    require(encode_storage_put(5, 3) == Bytes{0x64, 0x03, 5, 0, 3, 0, 0, 0}, "CZ_MOVE_ITEM_FROM_BODY_TO_STORE");
    require(encode_storage_take(1, 2) == Bytes{0x65, 0x03, 1, 0, 2, 0, 0, 0}, "CZ_MOVE_ITEM_FROM_STORE_TO_BODY");
    Bytes added(58, 0);
    put16(added, 0, zc_add_item_to_store);
    put16(added, 2, 1);
    put32(added, 4, 3);
    put32(added, 8, 501);
    added[13] = 1;
    added[14] = 1;
    put32(added, 15, 4001);
    put16(added, 31, 9);
    added[56] = 4;
    added[57] = 3;
    const auto stored = decode_storage_added(added);
    require(stored.index == 1 && stored.amount == 3 && stored.item_id == 501 && stored.identified && stored.refine == 4,
            "ZC_ADD_ITEM_TO_STORE");
    require(stored.damaged && stored.cards[0] == 4001 && stored.options[0].index == 9 && stored.option_count == 1 &&
                stored.grade == 3,
            "ZC_ADD_ITEM_TO_STORE cards, options and grade");
    {
        Bytes list(28 + 54, 0);
        put16(list, 0, zc_group_list);
        put16(list, 2, std::uint16_t(list.size()));
        std::copy_n("Team", 4, list.begin() + 4);
        put32(list, 28, 2000000);
        put32(list, 32, 150000);
        std::copy_n("Tester", 6, list.begin() + 28 + 8);
        std::copy_n("prontera", 8, list.begin() + 28 + 32);
        list[28 + 48] = 0;
        list[28 + 49] = 0;
        put16(list, 28 + 52, 5);
        const auto party = decode_party_list(list);
        require(party.name == "Team" && party.members.size() == 1 && party.members[0].name == "Tester" &&
                    party.members[0].map == "prontera" && party.members[0].leader && party.members[0].online &&
                    party.members[0].level == 5,
                "ZC_GROUP_LIST");
        const auto create = encode_party_create("Team");
        require(create.size() == 28 && create[0] == 0xe8 && create[1] == 0x01 && create[2] == 'T', "CZ_MAKE_GROUP2");
        require(encode_party_reply(7, true) == Bytes{0xc7, 0x02, 7, 0, 0, 0, 1}, "CZ_PARTY_JOIN_REQ_ACK");
        require(encode_party_leave() == Bytes{0x00, 0x01}, "CZ_REQ_LEAVE_GROUP");
        const auto chat = encode_party_chat("A", "b");
        require(chat == Bytes{0x08, 0x01, 10, 0, 'A', ' ', ':', ' ', 'b', 0}, "CZ_REQUEST_CHAT_PARTY");
    }
    {
        require(encode_trade_request(2000001) == Bytes{0xe4, 0x00, 0x81, 0x84, 0x1e, 0x00}, "CZ_REQ_EXCHANGE_ITEM");
        require(encode_trade_answer(true) == Bytes{0xe6, 0x00, 3}, "CZ_ACK_EXCHANGE_ITEM");
        require(encode_trade_add(0, 100000) == Bytes{0xe8, 0x00, 0, 0, 0xa0, 0x86, 0x01, 0x00}, "CZ_ADD_EXCHANGE_ITEM");
        Bytes item(62, 0);
        put16(item, 0, zc_add_exchange_item);
        put32(item, 2, 909);
        item[6] = 3;
        put32(item, 7, 2);
        item[11] = 1;
        const auto offered = decode_trade_item(item);
        require(offered.item.item_id == 909 && offered.item.amount == 2 && offered.zeny == 0, "ZC_ADD_EXCHANGE_ITEM");
        Bytes zeny(62, 0);
        put16(zeny, 0, zc_add_exchange_item);
        put32(zeny, 7, 100000);
        require(decode_trade_item(zeny).zeny == 100000, "ZC_ADD_EXCHANGE_ITEM zeny");
    }
    {
        Bytes cutin(67, 0);
        put16(cutin, 0, zc_show_image);
        std::copy_n("kafra_06", 8, cutin.begin() + 2);
        cutin[66] = 2;
        const auto shown = decode_cutin(cutin);
        require(shown.image == "kafra_06" && shown.type == 2, "ZC_SHOW_IMAGE");
        Bytes compass(23, 0);
        put16(compass, 0, zc_compass);
        put32(compass, 6, 1);
        put32(compass, 10, 150);
        put32(compass, 14, 290);
        compass[18] = 2;
        put32(compass, 19, 0xff0000);
        const auto mark = decode_compass(compass);
        require(mark.type == 1 && mark.x == 150 && mark.y == 290 && mark.id == 2 && mark.color == 0xff0000, "ZC_COMPASS");
        const auto where = decode_party_position(Bytes{0x07, 0x01, 0x81, 0x84, 0x1e, 0x00, 158, 0, 191, 0});
        require(where.account_id == 2000001 && where.x == 158 && where.y == 191, "ZC_NOTIFY_POSITION_TO_GROUPM");
    }
    {
        const auto create = encode_chatroom_create("Hi", 20);
        require(create == Bytes{0xd5, 0x00, 17, 0, 20, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 'H', 'i'}, "CZ_CREATE_CHATROOM");
        require(encode_chatroom_enter(7).size() == 14 && encode_chatroom_enter(7)[2] == 7, "CZ_REQ_ENTER_ROOM");
        const auto settings = encode_chatroom_settings("Hi", 5, "pw");
        require(settings[0] == 0xde && settings[4] == 5 && settings[6] == 0 && settings[7] == 'p' && settings[15] == 'H',
                "CZ_CHANGE_CHATROOM");
        const auto give = encode_chatroom_give("Tester2");
        require(give.size() == 30 && give[0] == 0xe0 && give[6] == 'T', "CZ_REQ_ROLE_CHANGE");
        require(encode_friend_add("Tester2")[2] == 'T' && encode_friend_add("Tester2").size() == 26, "CZ_ADD_FRIENDS");
        const auto reply = encode_friend_reply(2000001, 150001, true);
        require(reply.size() == 14 && reply[0] == 0x08 && reply[1] == 0x02 && reply[10] == 1, "CZ_ACK_REQ_ADD_FRIENDS");
        Bytes list(4 + 32, 0);
        put16(list, 0, zc_friends_list);
        put16(list, 2, 36);
        put32(list, 4, 2000001);
        put32(list, 8, 150001);
        std::copy_n("Tester2", 7, list.begin() + 12);
        const auto friends = decode_friends(list);
        require(friends.size() == 1 && friends[0].char_id == 150001 && friends[0].name == "Tester2", "ZC_FRIENDS_LIST");
        Bytes state(35, 0);
        put16(state, 0, zc_friends_state);
        put32(state, 6, 150001);
        state[10] = 1;
        require(!decode_friend_state(state).online && decode_friend_state(state).who.char_id == 150001, "ZC_FRIENDS_STATE");
        require(encode_cart_put(3, 2) == Bytes{0x26, 0x01, 3, 0, 2, 0, 0, 0}, "CZ_MOVE_ITEM_FROM_BODY_TO_CART");
        const auto cart = decode_cart_count(Bytes{0x21, 0x01, 2, 0, 100, 0, 0x2c, 0x01, 0, 0, 0x40, 0x1f, 0, 0});
        require(cart.count == 2 && cart.max_count == 100 && cart.weight == 300 && cart.max_weight == 8000,
                "ZC_NOTIFY_CARTITEM_COUNTINFO");
        const auto open = encode_vend_open("Shop", {{2, 3, 50, 909}});
        require(open.size() == 93 && open[0] == 0xb2 && open[4] == 'S' && open[84] == 1 && open[85] == 2 && open[87] == 3 &&
                    open[89] == 50,
                "CZ_REQ_OPENSTORE2");
        // Cancel: result 0, no items, empty title (clif_parse_OpenVending
        // clears prevend, then returns on the empty title).
        const auto cancel = encode_vend_cancel();
        require(cancel.size() == 85 && cancel[0] == 0xb2 && cancel[1] == 0x01 && cancel[2] == 85 && cancel[3] == 0 &&
                    cancel[4] == 0 && cancel[84] == 0,
                "CZ_REQ_OPENSTORE2 cancel");
        const auto buy = encode_vend_buy(2000002, 9, {{2, 1}});
        require(buy.size() == 16 && buy[0] == 0x01 && buy[1] == 0x08 && buy[8] == 9 && buy[12] == 1 && buy[14] == 2,
                "CZ_PC_PURCHASE_ITEMLIST_FROMMC2");
        Bytes vend(12 + 64, 0);
        put16(vend, 0, zc_pc_purchase_itemlist_frommc);
        put16(vend, 2, std::uint16_t(vend.size()));
        put32(vend, 4, 2000002);
        put32(vend, 8, 9);
        put32(vend, 12, 50);
        put16(vend, 16, 3);
        put16(vend, 18, 2);
        put32(vend, 21, 909);
        const auto shop = decode_vend_list(vend);
        require(shop.vend_id == 9 && shop.items.size() == 1 && shop.items[0].price == 50 && shop.items[0].amount == 3 &&
                    shop.items[0].index == 2 && shop.items[0].item_id == 909,
                "ZC_PC_PURCHASE_ITEMLIST_FROMMC");
        // shoptip56: cards 15 (4 x u32), random options 31 (5 x 5 bytes,
        // index 0 = empty), refine 62, grade 63 (rathena packets_struct.hpp
        // PACKET_ZC_PC_PURCHASE_ITEMLIST_FROMMC_sub, PACKETVER_MAIN_NUM >= 20200916).
        put32(vend, 12 + 15, 4001);
        put32(vend, 12 + 19, 4002);
        put16(vend, 12 + 31, 1);
        put16(vend, 12 + 33, 300);
        put16(vend, 12 + 36, 3);
        put16(vend, 12 + 38, std::uint16_t(-5));
        vend[12 + 40] = 9;
        vend[12 + 62] = 7;
        vend[12 + 63] = 4;
        const auto vend_carded = decode_vend_list(vend);
        require(vend_carded.items.size() == 1 && vend_carded.items[0].cards == std::array<std::uint32_t, 4>{4001, 4002, 0, 0} &&
                    vend_carded.items[0].options[0].index == 1 && vend_carded.items[0].options[0].value == 300 &&
                    vend_carded.items[0].options[1].index == 3 && vend_carded.items[0].options[1].value == -5 &&
                    vend_carded.items[0].options[1].param == 9 && vend_carded.items[0].options[2].index == 0 && vend_carded.items[0].refine == 7 && vend_carded.items[0].grade == 4,
                "ZC_PC_PURCHASE_ITEMLIST_FROMMC cards, options, refine, grade");
        require(encode_storage_to_cart(3, 2) == Bytes{0x28, 0x01, 3, 0, 2, 0, 0, 0}, "CZ_MOVE_ITEM_FROM_STORE_TO_CART");
        require(encode_cart_to_storage(4, 1) == Bytes{0x29, 0x01, 4, 0, 1, 0, 0, 0}, "CZ_MOVE_ITEM_FROM_CART_TO_STORE");
        const auto opened = encode_buystore_open(100, "Buy", {{909, 2, 10}});
        require(opened.size() == 99 && opened[0] == 0x11 && opened[1] == 0x08 && opened[2] == 99 && opened[4] == 100 &&
                    opened[8] == 1 && opened[9] == 'B' && opened[89] == 0x8d && opened[90] == 0x03 && opened[93] == 2 &&
                    opened[95] == 10,
                "CZ_REQ_OPEN_BUYING_STORE");
        const auto sale = encode_buystore_sell(2000002, 5, {{3, 909, 1}});
        require(sale.size() == 20 && sale[0] == 0x19 && sale[8] == 5 && sale[12] == 3 && sale[14] == 0x8d && sale[18] == 1,
                "CZ_REQ_TRADE_BUYING_STORE");
        Bytes wanted(16 + 11, 0);
        put16(wanted, 0, zc_ack_itemlist_buying_store);
        put16(wanted, 2, std::uint16_t(wanted.size()));
        put32(wanted, 4, 2000002);
        put32(wanted, 8, 5);
        put32(wanted, 12, 20);
        put32(wanted, 16, 10);
        put16(wanted, 20, 2);
        put32(wanted, 23, 909);
        const auto buying = decode_buystore_list(wanted);
        require(buying.account_id == 2000002 && buying.store_id == 5 && buying.zeny_limit == 20 &&
                    buying.items.size() == 1 && buying.items[0].item_id == 909 && buying.items[0].amount == 2 &&
                    buying.items[0].price == 10,
                "ZC_ACK_ITEMLIST_BUYING_STORE");
        const auto search = encode_store_search(true, 5, 100, {909, 512});
        require(search.size() == 23 && search[0] == 0x35 && search[1] == 0x08 && search[4] == 1 && search[5] == 100 &&
                    search[9] == 5 && search[13] == 2 && search[14] == 0 && search[15] == 0x8d && search[19] == 0x00 &&
                    search[20] == 0x02,
                "CZ_SEARCH_STORE_INFO");
        const auto carded = encode_store_search(false, 0, 0, {1201}, {4001});
        require(carded.size() == 23 && carded[13] == 1 && carded[14] == 1 && carded[15] == 0xb1 && carded[16] == 0x04 &&
                    carded[19] == 0xa1 && carded[20] == 0x0f,
                "CZ_SEARCH_STORE_INFO cards");
        Bytes found(7 + 142, 0);
        put16(found, 0, zc_search_store_info_ack);
        put16(found, 2, std::uint16_t(found.size()));
        found[4] = 1;
        found[6] = 9;
        put32(found, 7, 3);
        put32(found, 11, 2000000);
        found[15] = 'S';
        put32(found, 7 + 88, 909);
        put32(found, 7 + 93, 10);
        put16(found, 7 + 97, 2);
        const auto hits = decode_store_search(found);
        require(hits.first_page && !hits.more && hits.uses == 9 && hits.hits.size() == 1 && hits.hits[0].store_id == 3 &&
                    hits.hits[0].account_id == 2000000 && hits.hits[0].shop == "S" && hits.hits[0].item_id == 909 &&
                    hits.hits[0].price == 10 && hits.hits[0].amount == 2,
                "ZC_SEARCH_STORE_INFO_ACK");
        const auto renamed = encode_guild_change_positions({{3, guild_perm_invite | guild_perm_expel, 3, 5, "Officer"}});
        require(renamed.size() == 44 && renamed[0] == 0x61 && renamed[1] == 0x01 && renamed[2] == 44 && renamed[4] == 3 &&
                    renamed[8] == 0x11 && renamed[12] == 3 && renamed[16] == 5 && renamed[20] == 'O',
                "CZ_REG_CHANGE_GUILD_POSITIONINFO");
        const auto moved = encode_guild_change_member_positions({{2000001, 150001, 3}});
        require(moved.size() == 16 && moved[0] == 0x55 && moved[4] == 0x81 && moved[8] == 0xf1 && moved[12] == 3,
                "CZ_REQ_CHANGE_MEMBERPOS");
        Bytes acked(4 + 40, 0);
        put16(acked, 0, zc_ack_change_guild_positioninfo);
        put16(acked, 2, std::uint16_t(acked.size()));
        put32(acked, 4, 3);
        put32(acked, 8, 0x11);
        put32(acked, 16, 5);
        acked[20] = 'O';
        const auto positions = decode_guild_positions(acked);
        require(positions.size() == 1 && positions[0].id == 3 && positions[0].mode == 0x11 && positions[0].pay_rate == 5 &&
                    positions[0].name == "O",
                "ZC_ACK_CHANGE_GUILD_POSITIONINFO");
        Bytes guild_skills(6 + 37, 0);
        put16(guild_skills, 0, zc_guild_skillinfo);
        put16(guild_skills, 2, std::uint16_t(guild_skills.size()));
        put16(guild_skills, 4, 2);
        put16(guild_skills, 6, 10004);
        put16(guild_skills, 12, 3);
        guild_skills[8] = 4; // inf: INF_SELF_SKILL (GD_EMERGENCYCALL and the other active ones)
        guild_skills[18] = 'G';
        guild_skills[42] = 1;
        const auto learned = decode_guild_skills(guild_skills);
        require(learned.points == 2 && learned.skills.size() == 1 && learned.skills[0].id == 10004 &&
                    learned.skills[0].level == 3 && learned.skills[0].upgradable && learned.skills[0].name == "G" &&
                    learned.skills[0].inf == 4,
                "ZC_GUILD_SKILLINFO");
        const std::vector<std::uint8_t> plain{'B', 'M', 1, 2, 3, 3, 3, 3, 3, 3, 3, 3};
        const auto packed = deflate_bytes(plain);
        require(inflate_bytes(packed, 64) == plain && inflate_bytes(packed, 4).empty(), "emblem zlib");
        const auto upload = encode_guild_emblem_upload(packed);
        require(upload.size() == packed.size() + 4 && upload[0] == 0x53 && upload[1] == 0x01 && upload[2] == upload.size(),
                "CZ_REGISTER_GUILD_EMBLEM_IMG");
        const auto ask = encode_guild_emblem_request(9);
        require(ask.size() == 6 && ask[0] == 0x51 && ask[2] == 9, "CZ_REQ_GUILD_EMBLEM_IMG");
        Bytes picture(12 + 3, 0);
        put16(picture, 0, zc_guild_emblem_img);
        put16(picture, 2, std::uint16_t(picture.size()));
        put32(picture, 4, 9);
        put32(picture, 8, 2);
        picture[12] = 7;
        const auto emblem = decode_guild_emblem(picture);
        require(emblem.guild_id == 9 && emblem.emblem == 2 && emblem.data.size() == 3 && emblem.data[0] == 7,
                "ZC_GUILD_EMBLEM_IMG");
        Bytes cell_change(24, 0);
        put16(cell_change, 0, zc_update_mapinfo);
        put16(cell_change, 2, 150);
        put16(cell_change, 4, 190);
        put16(cell_change, 6, 5);
        const std::string ice_map = "prontera.gat";
        std::copy(ice_map.begin(), ice_map.end(), cell_change.begin() + 8);
        const auto iced = decode_map_cell(cell_change);
        require(iced.at == Cell{150, 190} && iced.type == 5 && iced.map == "prontera.gat", "ZC_UPDATE_MAPINFO");
        Bytes ground_unit(23, 0);
        put16(ground_unit, 0, zc_skill_entry5);
        put16(ground_unit, 2, 23);
        put32(ground_unit, 4, 77);
        put32(ground_unit, 8, 2000002);
        put16(ground_unit, 12, 154);
        put16(ground_unit, 14, 191);
        put32(ground_unit, 16, 126);
        ground_unit[20] = 1;
        ground_unit[21] = 1;
        ground_unit[22] = 3;
        const auto wall = decode_skill_unit(ground_unit);
        require(wall.id == 77 && wall.creator == 2000002 && wall.at == Cell{154, 191} && wall.type == 126 &&
                    wall.range == 1 && wall.visible && wall.level == 3,
                "ZC_SKILL_ENTRY5");
        Bytes special(18, 0);
        put16(special, 0, zc_notify_effect3);
        put32(special, 2, 2000000);
        put32(special, 6, 29);
        const auto shown = decode_unit_effect(special);
        require(shown.id == 2000000 && shown.effect == 29, "ZC_NOTIFY_EFFECT3");
        Bytes spheres(8, 0);
        put16(spheres, 0, zc_spirits);
        put32(spheres, 2, 2000002);
        put16(spheres, 6, 5);
        const auto spirits = decode_spirits(spheres);
        require(spirits.id == 2000002 && spirits.count == 5, "ZC_SPIRITS");
        // ZC_SPIRITS_ATTRIBUTE 0x08cf: AID 2, type 6 (3 fire), count 8.
        Bytes charm_packet(10, 0);
        put16(charm_packet, 0, zc_spirits_attribute);
        put32(charm_packet, 2, 2000003);
        put16(charm_packet, 6, 3);
        put16(charm_packet, 8, 7);
        const auto charm = decode_spirit_charms(charm_packet);
        require(charm.id == 2000003 && charm.type == 3 && charm.count == 7, "ZC_SPIRITS_ATTRIBUTE");
        Bytes emblem_change(14, 0);
        put16(emblem_change, 0, zc_change_guild);
        put32(emblem_change, 2, 9);
        put32(emblem_change, 6, 2);
        put32(emblem_change, 10, 2000000);
        const auto changed_guild = decode_guild_change(emblem_change);
        require(changed_guild.guild_id == 9 && changed_guild.emblem == 2 && changed_guild.account_id == 2000000,
                "ZC_CHANGE_GUILD");
        const auto ally = encode_guild_ally_request(2000001, 2000000, 150000);
        require(ally.size() == 14 && ally[0] == 0x70 && ally[1] == 0x01 && ally[2] == 0x81 && ally[6] == 0x80 && ally[10] == 0xf0,
                "CZ_REQ_ALLY_GUILD");
        const auto unally = encode_guild_delete_relation(7, 1);
        require(unally.size() == 10 && unally[0] == 0x83 && unally[2] == 7 && unally[6] == 1, "CZ_REQ_DELETE_RELATED_GUILD");
        Bytes related(4 + 32, 0);
        put16(related, 0, zc_myguild_basic_info);
        put16(related, 2, std::uint16_t(related.size()));
        put32(related, 4, 1);
        put32(related, 8, 7);
        related[12] = 'B';
        const auto relations = decode_guild_relations(related);
        require(relations.size() == 1 && relations[0].relation == 1 && relations[0].guild_id == 7 && relations[0].name == "B",
                "ZC_MYGUILD_BASIC_INFO");
        Bytes changed(15, 0);
        put16(changed, 0, 0x0229);
        put32(changed, 2, 2000002);
        put16(changed, 6, 2);
        put16(changed, 8, 1);
        put32(changed, 10, 0x4000);
        const auto unit_state = decode_unit_state(changed);
        require(unit_state.id == 2000002 && unit_state.body_state == 2 && unit_state.health_state == 1 && unit_state.option == 0x4000,
                "ZC_STATE_CHANGE");
        Bytes enter(28, 0);
        put16(enter, 0, zc_efst_set_enter);
        put32(enter, 2, 2000002);
        put16(enter, 6, efst_on_push_cart);
        put32(enter, 16, 1);
        const auto icon = decode_status_icon(enter);
        require(icon.id == 2000002 && icon.type == efst_on_push_cart && icon.on && icon.val1 == 1, "ZC_EFST_SET_ENTER");
        Bytes change(9, 0);
        put16(change, 0, zc_msg_state_change);
        put16(change, 2, efst_on_push_cart);
        put32(change, 4, 2000002);
        require(!decode_status_icon(change).on && decode_status_icon(change).id == 2000002, "ZC_MSG_STATE_CHANGE");
        require(encode_name_request(2000001) == Bytes{0x68, 0x03, 0x81, 0x84, 0x1e, 0x00}, "CZ_REQNAME");
        Bytes names(106, 0);
        put16(names, 0, zc_ack_reqnameall2);
        put32(names, 2, 2000001);
        std::copy_n("Tester2", 7, names.begin() + 6);
        std::copy_n("Testers", 7, names.begin() + 54);
        std::copy_n("Member", 6, names.begin() + 78);
        const auto all = decode_name_all(names);
        require(all.id == 2000001 && all.name == "Tester2" && all.guild == "Testers" && all.position == "Member" &&
                    all.party.empty(),
                "ZC_ACK_REQNAMEALL2");
        const auto expel = encode_guild_expel(7, 2000001, 150001, "bye");
        require(expel.size() == 54 && expel[0] == 0x5b && expel[10] == 0xf1 && expel[14] == 'b', "CZ_REQ_BAN_GUILD");
        const auto notice = encode_guild_set_notice(7, "Hi", "Body");
        require(notice.size() == 186 && notice[0] == 0x6e && notice[6] == 'H' && notice[66] == 'B', "CZ_GUILD_NOTICE");
        const auto made = encode_guild_create(150000, "Testers");
        require(made.size() == 30 && made[0] == 0x65 && made[2] == 0xf0 && made[6] == 'T', "CZ_REQ_MAKE_GUILD");
        require(encode_guild_reply(7, true) == Bytes{0x6b, 0x01, 7, 0, 0, 0, 1, 0, 0, 0}, "CZ_JOIN_GUILD");
        Bytes members(4 + 58, 0);
        put16(members, 0, zc_membermgr_info);
        put16(members, 2, std::uint16_t(members.size()));
        put32(members, 4, 2000000);
        put32(members, 8, 150000);
        put16(members, 4 + 16, 12);
        put32(members, 4 + 22, 1);
        std::copy_n("Tester", 6, members.begin() + 4 + 34);
        const auto roster = decode_guild_members(members);
        require(roster.size() == 1 && roster[0].char_id == 150000 && roster[0].level == 12 && roster[0].online &&
                    roster[0].name == "Tester",
                "ZC_MEMBERMGR_INFO");
        const auto kick = encode_chatroom_kick("Tester2");
        require(kick.size() == 26 && kick[0] == 0xe2 && kick[2] == 'T', "CZ_REQ_EXPEL_MEMBER");
        Bytes sign{0xd7, 0x00, 19, 0, 0x80, 0x84, 0x1e, 0, 7, 0, 0, 0, 20, 0, 1, 0, 1, 'H', 'i'};
        const auto room = decode_chatroom(sign);
        require(room.owner == 2000000 && room.id == 7 && room.limit == 20 && room.users == 1 && room.title == "Hi",
                "ZC_ROOM_NEWENTRY");
        Bytes entered(8 + 56, 0);
        put16(entered, 0, zc_enter_room);
        put16(entered, 2, std::uint16_t(entered.size()));
        put32(entered, 4, 7);
        std::copy_n("Tester", 6, entered.begin() + 8 + 4);
        put32(entered, 8 + 28, 1);
        std::copy_n("Tester2", 7, entered.begin() + 8 + 28 + 4);
        const auto inside = decode_chatroom_entered(entered);
        require(inside.id == 7 && inside.members.size() == 2 && inside.members[0].owner && !inside.members[1].owner &&
                    inside.members[1].name == "Tester2",
                "ZC_ENTER_ROOM");
    }
    const auto count = decode_storage_count(Bytes{0xf2, 0x00, 1, 0, 0x58, 0x02});
    require(count.amount == 1 && count.max == 600, "ZC_NOTIFY_STOREITEM_COUNTINFO");
}

// PIN scrambling and packets (ro/pincode.hpp). The expected digits come from
// an independent transcription of rathena/src/char/char.cpp
// char_pincode_decrypt and roBrowserLegacy PincodeWindow.js generateKeypad
// (32-bit wrap-around), not from the code under test.
void pincode() {
    using A = std::array<std::uint8_t, 10>;
    require(pincode_table(0) == A{3, 0, 6, 1, 9, 8, 4, 5, 2, 7}, "pincode table, seed 0");
    require(pincode_keypad(0) == A{1, 3, 8, 0, 6, 7, 2, 9, 5, 4}, "pincode keypad, seed 0");
    require(pincode_keypad(12345) == A{1, 3, 5, 9, 7, 2, 6, 8, 4, 0}, "pincode keypad, seed 12345");
    require(pincode_keypad(0xfffe) == A{1, 3, 7, 5, 6, 0, 8, 4, 9, 2}, "pincode keypad, seed 0xfffe");
    require(encrypt_pincode("1357", 0) == "3079", "encrypt 1357 with seed 0");
    require(encrypt_pincode("1357", 12345) == "3928", "encrypt 1357 with seed 12345");
    require(encrypt_pincode("1357", 40000) == "5879", "encrypt 1357 with seed 40000");
    require(encrypt_pincode("0000", 0xfffe) == "1111", "encrypt 0000");
    for (std::uint32_t seed : {0u, 1u, 777u, 12345u, 40000u, 0xfffeu, 0xffffffffu}) {
        for (const char* pin : {"0000", "1234", "9876", "5050", "1357"}) {
            require(decrypt_pincode(*encrypt_pincode(pin, seed), seed) == std::string(pin),
                    "rathena's decrypt undoes the client's encrypt");
        }
    }
    require(!encrypt_pincode("123", 0) && !encrypt_pincode("12345", 0) && !encrypt_pincode("12a4", 0),
            "only four digits are a PIN");

    const auto check = encode_pincode_check(2000000, "1357", 12345);
    require(check == Bytes{0xb8, 0x08, 0x80, 0x84, 0x1e, 0x00, '3', '9', '2', '8'},
            "CH_SECOND_PASSWD_ACK 0x08b8: AID, 4 scrambled ASCII digits, 10 bytes");
    const auto set = encode_pincode_set(2000000, "1357", 0);
    require(set == Bytes{0xba, 0x08, 0x80, 0x84, 0x1e, 0x00, '3', '0', '7', '9'}, "CH_MAKE_SECOND_PASSWD 0x08ba");
    const auto change = encode_pincode_change(2000000, "1357", "0000", 0xfffe);
    require(change == Bytes{0xbe, 0x08, 0x80, 0x84, 0x1e, 0x00, '3', '5', '0', '4', '1', '1', '1', '1'},
            "CH_EDIT_SECOND_PASSWD 0x08be: old then new, 14 bytes");
    require(encode_pincode_window_request(2000000) == Bytes{0xc5, 0x08, 0x80, 0x84, 0x1e, 0x00},
            "CH_AVAILABLE_SECOND_PASSWD 0x08c5");
    bool threw = false;
    try {
        static_cast<void>(encode_pincode_check(1, "12", 0));
    } catch (const ProtocolError&) {
        threw = true;
    }
    require(threw, "a short PIN is refused");

    Bytes state(12);
    put16(state, 0, 0x08b9);
    put32(state, 2, 40000);
    put32(state, 6, 2000000);
    put16(state, 10, 1);
    const auto decoded = decode_pincode_state(state);
    require(decoded.seed == 40000 && decoded.account_id == 2000000 && PincodeStep(decoded.result) == PincodeStep::ask,
            "HC_SECOND_PASSWD_LOGIN 0x08b9: seed, AID, state");
}

} // namespace

int main() try {
    encoders();
    decoders();
    stream();
    movement();
    status();
    skills();
    chat();
    npc();
    equipment();
    pincode();
    std::cout << "protocol encode, decode and stream checks passed\n";
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
