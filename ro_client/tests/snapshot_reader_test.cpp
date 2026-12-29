// The sections and events of a plugin host from real packets: an Online with a loopback link, its handlers
// called as the client calls them, and SnapshotReader on top (ro_client/src/game_api/snapshot_reader.hpp).
// Linked from ro_client's own objects; no window, no GL context, no game server.
#ifdef _WIN32
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN // rpcndr.h has a macro named small
#include <winsock2.h>
#include <ws2tcpip.h>
#else
#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/socket.h>
#endif

#include "game_api/snapshot_reader.hpp"
#include "locale/twro_text.hpp"
#include "net/online.hpp"
#include "net/online_localize.hpp"
#include "ro/packets_gen.hpp"
#include "ui/npc_dialog.hpp"
#include "windows/shop_window.hpp"

#include <algorithm>
#include <chrono>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <memory>
#include <string>
#include <vector>

namespace {

using ro::protocol::Bytes;
namespace protocol = ro::protocol;
using client::game_api::GameEvent;
using client::game_api::Json;

int failures = 0;
void check(bool ok, const std::string& what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}

constexpr std::uint32_t self = 2000000, mate = 2000001, stranger = 2000002, poring = 110000001;

Bytes packet(std::uint16_t id, std::size_t size) {
    Bytes out(size, 0);
    out[0] = std::uint8_t(id), out[1] = std::uint8_t(id >> 8);
    return out;
}
Bytes& put(Bytes& out, std::size_t at, std::uint32_t value, int bytes) {
    for (int i = 0; i < bytes; ++i) out[at + std::size_t(i)] = std::uint8_t(value >> (8 * i));
    return out;
}
void text(Bytes& out, std::size_t at, const std::string& value) { std::memcpy(out.data() + at, value.data(), value.size()); }

// ZC_NOTIFY_STANDENTRY, the offsets of ro_core/tests/protocol_test.cpp.
Bytes unit(std::uint8_t kind, std::uint32_t id, std::uint32_t character, std::uint16_t job, unsigned x, unsigned y,
           const std::string& name, std::int32_t hp = -1, std::int32_t max_hp = -1) {
    auto out = packet(protocol::zc_unit_idle, 108);
    put(out, 2, 108, 2);
    out[4] = kind;
    put(out, 5, id, 4), put(out, 9, character, 4), put(out, 13, 200, 2), put(out, 23, job, 2);
    out[63] = std::uint8_t(x >> 2);
    out[64] = std::uint8_t((x << 6) | ((y >> 4) & 0x3f));
    out[65] = std::uint8_t(y << 4);
    put(out, 69, 1, 2), put(out, 73, std::uint32_t(max_hp), 4), put(out, 77, std::uint32_t(hp), 4);
    text(out, 84, name);
    return out;
}
Bytes hit(std::uint32_t source, std::uint32_t target, std::uint32_t damage, std::uint8_t type = 0) {
    auto out = packet(protocol::zc_notify_act, 34);
    put(out, 2, source, 4), put(out, 6, target, 4), put(out, 14, 400, 4), put(out, 18, 288, 4), put(out, 22, damage, 4);
    put(out, 27, 1, 2);
    out[29] = type;
    return out;
}
Bytes ground_hit(std::uint32_t source, std::uint32_t target, std::uint16_t skill, std::uint32_t damage) {
    auto out = packet(0x01de, 33); // ZC_NOTIFY_SKILL
    put(out, 2, skill, 2), put(out, 4, source, 4), put(out, 8, target, 4), put(out, 24, damage, 4);
    put(out, 28, 5, 2), put(out, 30, 3, 2);
    out[32] = 8; // DMG_MULTI_HIT, as ro_server and rathena send a storm's
    return out;
}
Bytes ground_unit(std::uint32_t id, std::uint32_t caster, unsigned x, unsigned y) {
    auto out = packet(0x09ca, 23); // ZC_SKILL_ENTRY5
    put(out, 2, 23, 2), put(out, 4, id, 4), put(out, 8, caster, 4), put(out, 12, x, 2), put(out, 14, y, 2);
    put(out, 16, 297, 4), out[20] = 4, out[21] = 1, out[22] = 5;
    return out;
}
Bytes vanish(std::uint32_t id, std::uint8_t type) {
    auto out = packet(protocol::zc_notify_vanish, 7);
    put(out, 2, id, 4);
    out[6] = type;
    return out;
}
Bytes bag_item(std::uint16_t index, std::uint32_t item, std::uint16_t amount) {
    auto out = packet(protocol::zc_inventory_itemlist_normal, 5 + 34);
    put(out, 2, 5 + 34, 2), put(out, 5, index, 2), put(out, 7, item, 4);
    out[11] = protocol::it_healing;
    put(out, 12, amount, 2);
    return out;
}

// Somewhere for the client's requests to go.
class Loopback {
public:
    Loopback() {
#ifdef _WIN32
        WSADATA data;
        (void)WSAStartup(MAKEWORD(2, 2), &data);
#endif
        socket_ = ::socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        ok_ = ::bind(socket_, reinterpret_cast<sockaddr*>(&address), sizeof address) == 0 && ::listen(socket_, 16) == 0;
#ifdef _WIN32
        int size = sizeof address;
#else
        socklen_t size = sizeof address;
#endif
        ::getsockname(socket_, reinterpret_cast<sockaddr*>(&address), &size);
        port_ = ntohs(address.sin_port);
    }
    [[nodiscard]] bool ok() const { return ok_; }
    [[nodiscard]] std::unique_ptr<ro::net::Connection> connect() const {
        return std::make_unique<ro::net::Connection>("127.0.0.1", port_, lengths_, "test");
    }

private:
#ifdef _WIN32
    SOCKET socket_;
#else
    int socket_;
#endif
    bool ok_ = false;
    std::uint16_t port_ = 0;
    protocol::PacketLengths lengths_;
};

ro::GatMap flat(unsigned width, unsigned height) {
    std::vector<std::byte> out(14 + std::size_t(width) * height * 20);
    std::memcpy(out.data(), "GRAT\1\2", 6);
    std::memcpy(out.data() + 6, &width, 4);
    std::memcpy(out.data() + 10, &height, 4);
    return ro::GatMap(out);
}

struct Game {
    client::Options options;
    client::World world;
    client::Character hero;
    client::Online online;
    explicit Game(const Loopback& server) : online(options, ticket(), server.connect()) {
        world.name = "prontera";
        world.map.reset(new ro::MapScene{.scene = {}, .ground = {}, .altitude = flat(100, 100)});
    }
    static ro::net::Ticket ticket() {
        ro::net::Ticket t;
        t.login.account_id = self;
        t.character.char_id = 150000, t.character.name = "Tester", t.character.job = 7;
        t.character.base_level = 50, t.character.hp = 900, t.character.max_hp = 1000;
        t.character.option = 0x400000 | 0x100000 | 0x10; // logs in inside the madogear, with a falcon and a warg
        t.zone.map = "prontera.gat";
        return t;
    }
    void receive(const Bytes& bytes) {
        const auto id = std::uint16_t(bytes[0] | bytes[1] << 8);
        check(client::Online::dispatcher().dispatch(id, online, bytes, world, hero, [](const std::string&) {}),
              "no handler for packet " + std::to_string(id));
    }
    void enter(unsigned x, unsigned y) {
        auto out = packet(protocol::zc_npcack_mapmove, 22);
        text(out, 2, "prontera.gat");
        put(out, 18, x, 2), put(out, 20, y, 2);
        receive(out);
    }
};

const GameEvent* find(const std::vector<GameEvent>& events, const std::string& type) {
    for (const auto& event : events) {
        if (event.type == type) return &event;
    }
    return nullptr;
}

} // namespace

int main() {
    using namespace client::game_api;
    const Loopback server;
    if (!server.ok()) {
        std::cerr << "no loopback socket\n";
        return 1;
    }
    { // nobody listens: nothing is recorded, nothing is needed
        Game game(server);
        game.enter(50, 50);
        game.receive(unit(5, poring, 0, 1002, 52, 50, "Poring"));
        game.receive(vanish(poring, 1));
        check(!game.online.feed && !game.online.unit_keys, "no plugin: the tap stays out");
    }
    { // ready again after a map load: at once when the server has answered for a warp inside the map
        Game game(server);
        const auto property = [&] {
            check(game.online.world_info.handle(packet(0x099b, 8)), "ZC_MAPPROPERTY_R2");
        };
        const auto stat = [&] {
            auto out = packet(protocol::zc_couplestatus, 14);
            put(out, 2, protocol::sp_str, 4), put(out, 6, 9, 4);
            game.receive(out);
        };
        game.enter(50, 50);
        property(), stat();
        check(!game.online.ready(), "the first load: the character may not be read yet");
        game.enter(60, 60);
        stat();
        check(!game.online.ready(), "a warp inside the map: no answer to the load yet");
        property();
        check(!game.online.ready(), "the units in sight are still to come");
        stat();
        check(game.online.ready(), "everything in sight has been told");
        auto away = packet(protocol::zc_npcack_mapmove, 22);
        text(away, 2, "geffen.gat");
        put(away, 18, 50, 2), put(away, 20, 50, 2);
        game.receive(away);
        stat();
        check(!game.online.ready(), "another map: no answer to the load yet");
        property();
        check(!game.online.ready(), "another map: the units in sight are still to come");
        stat();
        check(game.online.ready(), "another map: everything in sight has been told, no fixed second to wait");
    }
    Game game(server);
    NpcWindow dialog;
    ShopWindow shop;
    SnapshotReader reader;
    ReaderContext context;
    context.online = &game.online, context.world = &game.world, context.hero = &game.hero;
    context.dialog = &dialog, context.shop = &shop;
    reader.set_context(context);
    double now = 1000;
    const auto step = [&](double ms = 16) {
        reader.update(now += ms);
        return reader.take_events();
    };
    { // before the map
        const auto events = step();
        check(events.size() == 1 && events[0].type == "SessionChanged", "a new session");
        check(!reader.section("self") && !reader.section("units"), "nothing to tell before the map");
        const auto session = reader.section("session");
        check(session && session->value["scene"].as_string() == "map" && session->value["connected"].as_bool() &&
                  !session->value["ready"].as_bool(true) && session->value["map"].is_null(), "session before the map");
    }
    game.enter(50, 50);
    {
        const auto events = step();
        const auto* moved = find(events, "MapChanged");
        check(moved && moved->data["map"].as_string() == "prontera" && !moved->data["expected"].as_bool(true), "map entered");
        for (const auto& event : events) check(event.type[0] != '_', "evidence stays inside: " + event.type);
        const auto me = reader.section("self");
        check(me && me->value["x"].as_number() == 50 && me->value["hp"].as_number() == 900, "self");
        check(me && me->value["mounts"].as_array().size() == 1 && me->value["mounts"].as_array()[0].as_string() == "mado",
              "mounted from the start, though no state change came");
        check(me && me->value["falcon"].as_bool(), "the falcon is told of, and is no mount");
        check(me && me->value["warg"].as_bool(), "so is the warg that runs beside us");
        check(me && me->value["ap"].is_null() && me->value["globalReadyAtMs"].as_number(-1) == 0, "unknown is null, ready is 0");
        check(me && me->value["attackTarget"].is_null() && me->value["alive"].as_bool(), "no target");
        check(reader.unit_id("self") == self, "self as a key");
    }
    std::string key;
    { // a monster: seen, hits us, dies
        game.receive(unit(5, poring, 0, 1002, 52, 50, "Poring"));
        auto events = step();
        const auto* seen = find(events, "UnitSeen");
        check(seen && reader.unit_id(seen->key) == poring, "seen");
        if (seen) key = seen->key;
        auto units = *reader.section("units");
        check(units.keyed && units.records.size() == 1 && units.records.contains(key), "one unit");
        auto monster = units.records[key];
        check(monster["kind"].as_string() == "monster" && monster["classId"].as_number() == 1002 && monster["x"].as_number() == 52,
              "what it is");
        check(monster["hp"].is_null() && monster["race"].is_null(), "HP not told yet, race in no table");
        check(monster["attackingUs"].is_null(), "just seen: cannot tell whom it is after");
        check(!monster["engagedByOthers"].as_bool(true), "but nobody else is here, and it is not hurt: free at once");
        (void)step(3000);
        monster = reader.section("units")->records[key];
        check(!monster["attackingUs"].as_bool(true) && !monster["engagedByOthers"].as_bool(true), "free");
        game.receive(hit(poring, self, 12));
        now = double(SDL_GetTicks()); // the handlers stamp with SDL's clock
        events = step();
        const auto* damage = find(events, "DamageObserved");
        check(damage && damage->data["source"].as_string() == key && damage->data["target"].as_string() == "self", "it hit us");
        check(reader.section("units")->records[key]["attackingUs"].as_bool(), "it is after us");
        const auto option = [](std::uint32_t bits) {
            auto out = packet(0x0229, 15); // ZC_STATE_CHANGE
            put(out, 2, poring, 4), put(out, 10, bits, 4);
            return out;
        };
        game.receive(option(0x4));
        (void)step();
        check(reader.section("units")->records.empty(), "a cloaked one is not told: nobody sees it");
        game.receive(option(0));
        (void)step();
        check(reader.section("units")->records.contains(key), "there again, the same one");
        { // frozen on the way: it stays where it is, as the server has stopped it without a word
            auto& body = game.online.actors().at(poring).motion;
            body.walk({{52, 50}, {53, 50}, {54, 50}, {55, 50}, {56, 50}});
            body.update(body.speed * 1.2);
            check(body.walking(), "on its way");
            auto frozen = option(0);
            put(frozen, 6, 2, 2); // body state: freeze
            game.receive(frozen);
            check(!body.walking(), "a frozen monster does not walk on");
            (void)step();
            const auto stays = reader.section("units")->records[key]["x"].as_number();
            check(stays == 53 || stays == 54, "and it is told to be where it stopped");
            game.receive(option(0));
            game.receive(unit(5, poring, 0, 1002, 52, 50, "Poring"));
            (void)step();
        }
        auto last_hp = packet(0x0977, 14); // ZC_HP_INFO, a moment before the vanish
        put(last_hp, 2, poring, 4), put(last_hp, 6, 0, 4), put(last_hp, 10, 60, 4);
        check(reader.section("units")->records[key]["alive"].as_bool(), "alive");
        game.receive(last_hp);
        (void)step();
        check(!reader.section("units")->records[key]["alive"].as_bool(true), "no HP left: dead");
        game.receive(hit(self, poring, 60));
        game.receive(vanish(poring, 1));
        events = step();
        const auto *death = find(events, "Death"), *lost = find(events, "UnitLost");
        check(death && death->key == key && death->data["by"].as_string() == "self", "we killed it");
        check(lost && lost->data["reason"].as_string() == "died" && !reader.unit_id(key), "and its key is gone");
        check(reader.section("units")->records.empty(), "a falling body is no unit");
    }
    { // gone and back between two frames
        game.receive(unit(5, poring, 0, 1002, 52, 50, "Poring"));
        (void)step();
        const auto before = *reader.unit_key(poring);
        game.receive(vanish(poring, 0));
        game.receive(unit(5, poring, 0, 1002, 60, 50, "Poring"));
        const auto events = step();
        check(find(events, "UnitLost") && find(events, "UnitSeen") && !reader.unit_id(before), "a new key, both events");
        // somebody else's fight
        game.receive(unit(0, stranger, 150002, 7, 61, 50, "Stranger"));
        game.receive(hit(stranger, poring, 5));
        (void)step();
        const auto units = reader.section("units")->records;
        check(units.at(*reader.unit_key(poring))["engagedByOthers"].as_bool(), "somebody else fights it");
        check(units.at(*reader.unit_key(stranger))["kind"].as_string() == "player" &&
                  !units.at(*reader.unit_key(stranger)).has("attackingUs"), "a player has no such field");
        game.receive(unit(5, poring + 7, 0, 1002, 62, 50, "Poring"));
        (void)step();
        check(reader.section("units")->records.at(*reader.unit_key(poring + 7))["engagedByOthers"].is_null(),
              "just seen, with a stranger in sight: cannot tell");
        game.receive(vanish(poring + 7, 0));
        (void)step();
    }
    { // a party member dies and is revived
        game.online.party.name = "Team";
        game.online.party.members[mate].info = {.account_id = mate, .char_id = 150001, .name = "Mate", .map = "prontera.gat", .online = true};
        game.receive(unit(0, mate, 150001, 8, 48, 50, "Mate"));
        (void)step();
        const auto body = *reader.unit_key(mate);
        game.receive(vanish(mate, 1));
        auto events = step();
        check(find(events, "Death") && !find(events, "UnitLost") && reader.unit_id(body) == mate, "the body keeps its key");
        auto party = reader.section("party")->records;
        check(party.contains("150001") && !party["150001"]["alive"].as_bool(true) &&
                  party["150001"]["unitKey"].as_string() == body, "dead, and where to aim the resurrection");
        check(party["150001"]["hp"].is_null() && party["150001"]["map"].as_string() == "prontera", "HP nobody told");
        auto risen = packet(protocol::zc_resurrection, 8);
        put(risen, 2, mate, 4);
        game.receive(risen);
        (void)step();
        check(reader.section("party")->records["150001"]["alive"].as_bool() &&
                  reader.section("units")->records[body]["alive"].as_bool(), "alive again");
        auto grown = packet(protocol::gen::ZcNotifyMemberinfoToGroupm::id, 10);
        put(grown, 2, mate, 4), put(grown, 6, 4256, 2), put(grown, 8, 210, 2);
        game.receive(grown);
        (void)step();
        party = reader.section("party")->records;
        check(party["150001"]["jobId"].as_number() == 4256 && party["150001"]["level"].as_number() == 210, "a new job and level");
        auto info = reader.section("party_info")->value;
        check(info["name"].as_string() == "Team" && info["exp"].is_null() && info["invitation"].is_null(), "options nobody told");
        std::uint64_t cursor = 0;
        (void)reader.feed().read(cursor);
        auto options = packet(protocol::zc_party_option, 8);
        put(options, 2, 1, 4);
        // A module keeps these, and the frame loop alone may call Online::handle.
        check(game.online.social.handle(options), "party options");
        game.online.tap().party_options(1);
        auto made = packet(protocol::zc_ack_make_group, 3), answer = packet(protocol::zc_party_join_req_ack, 30);
        put(made, 2, 1, 1), text(answer, 2, "Mate"), put(answer, 26, 5, 4);
        game.receive(made);
        game.receive(answer);
        const auto told = reader.feed().read(cursor);
        const auto *shared = find(told, "_party_options"), *taken = find(told, "_party_made"), *no = find(told, "_party_answer");
        check(shared && shared->data["exp"].as_number() == 1 && taken && taken->data["result"].as_number() == 1, "what the server answered");
        check(no && no->data["name"].as_string() == "Mate" && no->data["result"].as_number() == 5, "and who will not come");
        game.online.party_invite = protocol::PartyInvite{7, "Other"};
        info = reader.section("party_info")->value;
        check(info["exp"].as_string() == "even" && info["invitation"]["party"].as_string() == "Other" && info["invitation"]["from"].is_null(),
              "an invitation");
        game.online.party_invite.reset();
    }
    { // the bag: the list is no find, a change is
        auto begin = packet(protocol::zc_inventory_start, 6), end = packet(protocol::zc_inventory_end, 4);
        game.receive(begin);
        game.receive(bag_item(2, 501, 20));
        check(!find(step(), "BagChanged") && !reader.section("bag"), "half a list");
        game.receive(end);
        check(!find(step(), "BagChanged"), "the first list");
        auto bag = reader.section("bag");
        check(bag && bag->records.contains("2") && bag->records["2"]["amount"].as_number() == 20 &&
                  bag->records["2"]["category"].as_string() == "healing", "a potion");
        game.receive(begin);
        game.receive(bag_item(2, 501, 17));
        game.receive(end);
        const auto events = step();
        const auto* change = find(events, "BagChanged");
        check(change && change->data["delta"].as_number() == -3, "three fewer");
        check(reader.section("bag")->records["2"]["amount"].as_number() == 17, "and the section says so");
    }
    { // a ground skill and an item on the ground
        auto fire = packet(protocol::zc_skill_entry5, 23);
        put(fire, 2, 23, 2), put(fire, 4, 900, 4), put(fire, 8, poring, 4), put(fire, 12, 51, 2), put(fire, 14, 50, 2);
        put(fire, 16, 0x7f, 4);
        fire[21] = 1;
        game.receive(fire);
        auto drop = packet(protocol::zc_item_fall_entry, 24);
        put(drop, 2, 700, 4), put(drop, 6, 909, 4), put(drop, 13, 53, 2), put(drop, 15, 50, 2), put(drop, 19, 2, 2);
        game.receive(drop);
        (void)step();
        const auto hazards = reader.section("hazards")->records;
        check(hazards.size() == 1 && hazards.begin()->second["hostile"].as_bool() && hazards.begin()->second["skillId"].is_null(),
              "a monster's fire; which skill is in no table");
        const auto items = reader.section("ground_items")->records;
        check(items.size() == 1 && items.begin()->second["itemId"].as_number() == 909 && items.begin()->second["ours"].as_bool() &&
                  reader.item_id(items.begin()->first) == 700u, "an item where we killed the poring: ours");
    }
    { // what falls where a monster died belongs to whoever fought it
        const auto fall = [&](std::uint32_t id, int x) {
            auto drop = packet(protocol::zc_item_fall_entry, 24);
            put(drop, 2, id, 4), put(drop, 6, 909, 4), put(drop, 13, std::uint32_t(x), 2), put(drop, 15, 70, 2), put(drop, 19, 1, 2);
            game.receive(drop);
            (void)step();
            return reader.section("ground_items")->records.at(*reader.floor_items().key_of(id))["ours"];
        };
        const auto kill = [&](std::uint32_t mob, int x, std::vector<std::uint32_t> by) {
            game.receive(unit(5, mob, 0, 1002, x, 70, "Poring"));
            (void)step();
            for (const auto who : by) game.receive(hit(who, mob, 5));
            (void)step();
            game.receive(vanish(mob, 1));
            (void)step();
        };
        game.receive(unit(0, stranger, 150002, 7, 61, 50, "Stranger"));
        kill(9001, 40, {game.online.self()});
        check(fall(701, 41).as_bool(), "ours: we alone fought it");
        check(fall(702, 48).is_null(), "too far from where it died");
        kill(9002, 60, {stranger});
        const auto theirs = fall(703, 60);
        check(!theirs.is_null() && !theirs.as_bool(), "somebody else's");
        kill(9003, 80, {game.online.self(), stranger});
        check(fall(704, 80).is_null(), "both fought it: not known");
        // ro_server: the loot first, then the death
        game.receive(unit(5, 9004, 0, 1002, 100, 70, "Poring"));
        (void)step();
        game.receive(hit(game.online.self(), 9004, 5));
        check(fall(705, 101).is_null(), "it has not died yet");
        game.receive(vanish(9004, 1));
        (void)step();
        check(reader.section("ground_items")->records.at(*reader.floor_items().key_of(705))["ours"].as_bool(), "now it is ours");
        // rathena: the last HP, the loot, and the death a quarter of a second later
        const auto whose = [&](std::uint32_t id) { return reader.section("ground_items")->records.at(*reader.floor_items().key_of(id))["ours"]; };
        const auto hp = [&](std::uint32_t mob, std::uint32_t left) {
            auto out = packet(0x0977, 14); // ZC_HP_INFO
            put(out, 2, mob, 4), put(out, 6, left, 4), put(out, 10, 60, 4);
            game.receive(out);
            (void)step();
        };
        const auto fight = [&](std::uint32_t mob, int x, std::vector<std::uint32_t> by) {
            game.receive(unit(5, mob, 0, 1002, x, 70, "Poring"));
            (void)step();
            for (const auto who : by) game.receive(hit(who, mob, 5));
            (void)step();
        };
        fight(9005, 10, {game.online.self()});
        hp(9005, 20);
        check(fall(706, 10).is_null(), "hurt, not dead");
        hp(9005, 0);
        check(whose(706).as_bool() && fall(707, 11).as_bool(), "no HP left: ours without waiting for the death");
        game.receive(hit(stranger, 9005, 5));
        (void)step();
        game.receive(vanish(9005, 1));
        (void)step();
        check(whose(706).as_bool() && whose(707).as_bool(), "judged once: the death does not judge it again");
        fight(9006, 20, {game.online.self(), stranger});
        hp(9006, 0);
        check(fall(708, 20).is_null(), "both fought it: left to the death");
        game.receive(vanish(9006, 1));
        (void)step();
        check(whose(708).is_null(), "and still not known");
        fight(9007, 30, {stranger});
        hp(9007, 0);
        check(fall(709, 30).is_null(), "not ours to judge");
        game.receive(vanish(9007, 1));
        (void)step();
        check(!whose(709).as_bool(true), "somebody else's, once it is dead");
        // the hit is told after the HP
        game.receive(unit(5, 9008, 0, 1002, 90, 70, "Poring"));
        (void)step();
        hp(9008, 0);
        check(fall(710, 90).is_null(), "nobody has been seen to hit it");
        game.receive(hit(game.online.self(), 9008, 60));
        (void)step();
        check(whose(710).as_bool(), "the hit came after the HP");
    }
    { // a ground skill hits under the ID of its unit: the monster is its caster's
        const auto struck_by = [&](std::uint32_t mob, std::uint32_t caster) {
            game.receive(unit(5, mob, 0, 1002, 50, 60, "Poring"));
            (void)step();
            game.receive(ground_unit(mob + 100, caster, 50, 60));
            game.receive(ground_hit(mob + 100, mob, 5486, 5));
            (void)step();
            const auto units = reader.section("units");
            for (const auto& [key, record] : units->records) {
                if (key.starts_with(std::to_string(mob) + ":")) return record["engagedByOthers"];
            }
            return Json("not in sight");
        };
        const auto mine = struck_by(9101, game.online.self()), theirs = struck_by(9102, stranger);
        check(!mine.is_null() && !mine.as_bool(), "our own storm is no stranger");
        check(theirs.as_bool(), "a stranger's storm is a stranger");
        game.receive(vanish(9101, 1));
        (void)step();
        auto drop = packet(protocol::zc_item_fall_entry, 24);
        put(drop, 2, 720, 4), put(drop, 6, 909, 4), put(drop, 13, 50, 2), put(drop, 15, 60, 2), put(drop, 19, 1, 2);
        game.receive(drop);
        (void)step();
        check(reader.section("ground_items")->records.at(*reader.floor_items().key_of(720))["ours"].as_bool(), "its loot is ours");
    }
    { // a Soul Reaper's souls are its spheres
        auto souls = packet(0x0b73, 8); // ZC_SOULENERGY
        put(souls, 2, stranger, 4), put(souls, 6, 3, 2);
        game.receive(souls);
        (void)step();
        check(reader.section("self")->value["spirits"].as_number() == 0, "somebody else's");
        put(souls, 2, self, 4), put(souls, 6, 20, 2);
        game.receive(souls);
        (void)step();
        check(reader.section("self")->value["spirits"].as_number() == 20, "ours");
    }
    { // and so are the charms of a Kagerou
        auto charms = packet(0x08cf, 10); // ZC_SPIRITS_ATTRIBUTE: whose, fire, how many
        put(charms, 2, self, 4), put(charms, 6, 3, 2), put(charms, 8, 10, 2);
        game.receive(charms);
        (void)step();
        check(reader.section("self")->value["spirits"].as_number() == 10, "ten charms");
        put(charms, 8, 0, 2);
        game.receive(charms);
        (void)step();
        check(reader.section("self")->value["spirits"].as_number() == 20, "all spent");
    }
    { // the chat room of an NPC, which is hidden: only the sign comes; then the character inside it
        const auto sign = [&](std::uint32_t owner, std::uint32_t id) {
            auto out = packet(protocol::zc_room_newentry, 17 + 4);
            put(out, 2, 21, 2), put(out, 4, owner, 4), put(out, 8, id, 4), put(out, 12, 10, 2), put(out, 14, 1, 2), put(out, 16, 1, 1);
            std::memcpy(out.data() + 17, "Wait", 4);
            game.receive(out);
        };
        sign(110000990, 77);
        sign(2000005, 78); // a player's
        (void)step();
        auto now = reader.section("session")->value;
        const auto& rooms = now["rooms"].as_array();
        check(rooms.size() == 1 && rooms[0]["id"].as_number() == 77 && rooms[0]["title"].as_string() == "Wait" && rooms[0]["npc"].is_null() &&
                  !rooms[0]["locked"].as_bool(true),
              "the sign");
        check(now["room"].is_null(), "outside");
        auto inside = packet(protocol::zc_enter_room, 8 + 28);
        put(inside, 2, 36, 2), put(inside, 4, 77, 4), text(inside, 12, "Tester");
        game.receive(inside);
        (void)step();
        check(reader.section("session")->value["room"]["title"].as_string() == "Wait", "inside");
        std::uint64_t cursor = 0;
        (void)reader.feed().read(cursor);
        game.receive(packet(protocol::zc_refuse_enter_room, 3));
        check(find(reader.feed().read(cursor), "_room_refused"), "a refusal is told");
        game.online.leave_room();
    }
    { // dialog and shop
        protocol::NpcDialog say;
        say.kind = protocol::NpcDialog::Kind::say, say.npc = 5, say.message = "Hello";
        dialog.apply(say);
        say.kind = protocol::NpcDialog::Kind::menu, say.options = {"Yes", "", "No"};
        dialog.apply(say);
        const ServerPage sent{5, "Hello there", {"Yes.", "", "No."}};
        context.server_page = &sent;
        reader.set_context(context);
        auto events = step();
        check(find(events, "DialogOpened"), "a dialog");
        auto section = *reader.section("dialog");
        check(section.value["kind"].as_string() == "menu" && section.value["options"].as_array().size() == 3, "its menu, gaps kept");
        check(section.value["serverText"].as_string() == "Hello there" && section.value["serverOptions"].as_array()[2].as_string() == "No.",
              "the words of the server beside the shown ones");
        check(section.value["step"].as_number() == double(reader.dialog_step()), "its step");
        check(reader.section("session")->value["blockingWindow"].as_string() == "npc_dialog", "it is in the way");
        dialog.reset();
        dialog.place.visible = false;
        context.server_page = nullptr;
        reader.set_context(context);
        events = step();
        check(find(events, "DialogClosed") && !reader.section("dialog")->value["open"].as_bool(true), "closed");
        shop.choose(5);
        shop.show(ShopWindow::Mode::buy, {{501, 0, "Red Potion", nullptr, 45, 30000, 0}});
        shop.place.visible = true;
        (void)step();
        section = *reader.section("shop");
        check(section.value["open"].as_bool() && section.value["rows"].as_array().size() == 1 &&
                  section.value["rows"].as_array()[0]["stock"].is_null(), "a shop, its stock unknown");
        std::string error;
        Json params, item;
        item.set("itemId", 501).set("amount", 2);
        params.set("shopKey", reader.shop_key()).set("revision", (unsigned long long)reader.shop_revision());
        params.set("items", Json(Json::Array{item}));
        check(reader.query("query.shop_quote", params, error)["zeny"].as_number() == 90 && error.empty(), "a quote");
        context.npc_shop = false;
        reader.set_context(context);
        check(reader.shop_key().empty() && !reader.section("shop")->value["open"].as_bool(true), "a player's shop is not one");
        shop.close();
        context.npc_shop = true;
        // A market (marketshop) has its own window, but is a shop like any other here.
        const auto market = [&] {
            auto open = packet(shops_inv::zc_npc_market_open, 4 + 2 * 19);
            put(open, 2, 4 + 2 * 19, 2);
            put(open, 4, 1750, 4), put(open, 9, 2, 4), put(open, 13, 0xffffffffu, 4), put(open, 17, 1, 2);
            put(open, 23, 1752, 4), put(open, 28, 3, 4), put(open, 32, 40, 4), put(open, 36, 2, 2);
            check(game.online.shops_inv.handle(open), "a market opens");
        };
        market();
        step();
        section = *reader.section("shop");
        check(section.value["open"].as_bool() && section.value["mode"].as_string() == "buy" &&
                  section.value["rows"].as_array().size() == 2 && section.value["rows"].as_array()[0]["stock"].is_null() &&
                  section.value["rows"].as_array()[1]["stock"].as_number() == 40 &&
                  section.value["rows"].as_array()[0]["price"].as_number() == 2, "a market is a shop, its stock known");
        check(reader.section("session")->value["blockingWindow"].as_string() == "shop", "and is in the way of a walk");
        game.online.shops_inv.close_store();
        step();
        check(reader.shop_key().empty(), "a market that closed");
        (void)game.online.shops_inv.take_outbox();
        const auto barter = [](client::Online& online) { // row 2: 5 of 756 for one 984
            auto open = packet(shops_inv::zc_npc_barter_market_iteminfo, 4 + 31);
            put(open, 2, 4 + 31, 2), put(open, 4, 984, 4), put(open, 9, 0xffffffffu, 4), put(open, 13, 756, 4);
            put(open, 17, 5, 4), put(open, 21, 200, 4), put(open, 25, 2, 4);
            check(online.shops_inv.handle(open), "a barter shop opens");
        };
        barter(game.online);
        step();
        section = *reader.section("shop");
        const auto row = section.value["rows"].as_array().empty() ? Json() : section.value["rows"].as_array()[0];
        check(section.value["mode"].as_string() == "barter" && row["row"].as_number() == 2 && row["itemId"].as_number() == 984 &&
                  row["stock"].is_null() && row["price"].as_number() == 0 && row["cost"].as_array().size() == 1 &&
                  row["cost"].as_array()[0]["itemId"].as_number() == 756 && row["cost"].as_array()[0]["amount"].as_number() == 5,
              "a barter shop, and what it takes");
        check(reader.section("session")->value["blockingWindow"].as_string() == "shop", "in the way as any shop");
        auto paid = packet(0x00ca, 3); // ZC_PC_PURCHASE_RESULT
        paid[2] = 14;
        game.receive(paid);
        std::uint64_t cursor = 0;
        const auto all = reader.feed().read(cursor);
        const auto* told = find(all, "_buy_result");
        check(told && told->data["code"].as_number() == 14, "the plugin's ticket hears of it too");
        step();
        check(reader.shop_key().empty(), "the answer closed it");
        (void)game.online.shops_inv.take_outbox();
        {
            Game other(server);
            const auto opened = [&] {
                other.enter(50, 50);
                auto open = packet(shops_inv::zc_npc_market_open, 4 + 19);
                put(open, 2, 4 + 19, 2), put(open, 4, 1750, 4), put(open, 9, 2, 4), put(open, 13, 40, 4);
                check(other.online.shops_inv.handle(open) && other.online.shops_inv.market(), "open again");
            };
            opened();
            other.enter(60, 60);
            check(!other.online.shops_inv.market() && other.online.shops_inv.take_outbox().empty(), "a map move ends the market, nothing is sent");
            opened();
            other.receive(vanish(self, 1));
            const auto sent = other.online.shops_inv.take_outbox();
            check(other.online.dead() && !other.online.shops_inv.market() && sent.size() == 1 && sent[0] == Bytes{0xd8, 0x09},
                  "so does the character's death, and the server is told");
        }
        reader.set_context(context);
    }
    { // a smith's window
        auto& online = game.online;
        check(!reader.section("refine")->value["open"].as_bool(true), "no smith");
        const auto open = packet(mail_refine::zc_open_refining_ui, 2);
        check(online.mail_refine.handle(open), "it opens");
        (void)step();
        check(reader.section("session")->value["blockingWindow"].as_string() == "refine", "in the way of a walk");
        auto value = reader.section("refine")->value;
        check(value["open"].as_bool() && value["index"].is_null() && value["materials"].as_array().empty(), "nothing in it");
        const auto gear = online.inventory().begin();
        check(gear != online.inventory().end(), "something in the bag");
        auto list = packet(mail_refine::zc_refining_material_list, 7 + 9);
        put(list, 2, 7 + 9, 2), put(list, 4, gear->first, 2), list[6] = 2;
        put(list, 7, 984, 4), list[11] = 60, put(list, 12, 2000, 4);
        check(online.mail_refine.handle(list), "its materials");
        const auto before = value["revision"].as_number();
        value = reader.section("refine")->value;
        const auto material = value["materials"].as_array().empty() ? Json() : value["materials"].as_array()[0];
        check(value["index"].as_number() == gear->first && value["itemId"].as_number() == gear->second.item_id && value["blessing"].as_number() == 2 &&
                  !value["cannotRefine"].as_bool(true) && value["revision"].as_number() == before + 1 && material["itemId"].as_number() == 984 &&
                  material["chance"].as_number() == 60 && material["zeny"].as_number() == 2000,
              "what the smith asks for");
        auto none = packet(mail_refine::zc_refining_material_list, 7);
        put(none, 2, 7, 2), put(none, 4, gear->first, 2);
        check(online.mail_refine.handle(none), "an empty list");
        value = reader.section("refine")->value;
        check(value["cannotRefine"].as_bool() && value["index"].is_null(), "it cannot be refined any further");
        check(online.mail_refine.handle(list), "again");
        put(list, 4, 4000, 2);
        check(online.mail_refine.handle(list) && reader.section("refine")->value["index"].is_null(), "a thing that broke is not in it any more");
        online.mail_refine.refine_drop();
        (void)online.mail_refine.take_outbox();
        (void)step();
        check(reader.section("session")->value["blockingWindow"].is_null(), "gone");
        {
            Game other(server);
            other.enter(50, 50);
            check(other.online.mail_refine.handle(open) && other.online.mail_refine.refine_state.open, "open there");
            other.enter(60, 60);
            check(!other.online.mail_refine.refine_state.open && other.online.mail_refine.take_outbox().empty(), "a map move ends it, nothing is sent");
            check(other.online.mail_refine.handle(open), "open again");
            other.receive(vanish(self, 1));
            check(!other.online.mail_refine.refine_state.open && other.online.mail_refine.take_outbox().size() == 1, "death too, and the server is told");
        }
        reader.set_context(context);
    }
    { // the list of a magnifier
        check(reader.section("session")->value["itemPick"].is_null(), "no list");
        const Bytes list{0x77, 0x01, 6, 0, 9, 0};
        check(game.online.window_data.handle(list), "a list of one thing");
        (void)step();
        const auto session = reader.section("session")->value;
        check(session["blockingWindow"].as_string() == "item_pick", "in the way of every other skill");
        check(session["itemPick"]["kind"].as_string() == "identify" && session["itemPick"]["indexes"].as_array().size() == 1 &&
                  session["itemPick"]["indexes"].as_array()[0].as_number() == 9, "what it offers");
        game.online.window_data.drop_pick();
        (void)step();
        check(reader.section("session")->value["blockingWindow"].is_null(), "gone");
    }
    { // the list of Arrow Crafting
        check(reader.section("session")->value["makeList"].is_null(), "no list");
        const Bytes list{0xad, 0x01, 12, 0, 0xde, 0x03, 0, 0, 0xe0, 0x03, 0, 0};
        check(game.online.equip_misc.handle(list, 0), "a list of two");
        (void)step();
        auto session = reader.section("session")->value;
        check(session["blockingWindow"].as_string() == "make_list", "in the way of every other skill");
        check(session["makeList"]["kind"].as_string() == "arrow" && session["makeList"]["items"].as_array().size() == 2 &&
                  session["makeList"]["items"].as_array()[1].as_number() == 992, "what arrows can be made of");
        game.online.equip_misc.answer_make(992);
        const auto sent = game.online.equip_misc.take_outbox();
        check(sent.size() == 1 && sent[0] == Bytes{0xae, 0x01, 0xe0, 0x03, 0, 0}, "the answer");
        (void)step();
        session = reader.section("session")->value;
        check(session["blockingWindow"].is_null() && session["makeList"].is_null(), "gone");
        check(game.online.equip_misc.handle(list, 0), "again");
        game.enter(50, 50);
        check(game.online.equip_misc.make.items.empty() && game.online.equip_misc.take_outbox().empty(),
              "a map move ends it on both sides");
    }
    { // queries
        std::string error;
        auto params = *Json::parse(R"({"from":[50,50],"to":[60,50],"range":9})");
        const auto path = reader.query("query.path", params, error);
        check(error.empty() && path["reachable"].as_bool() && path["cells"].as_array().size() == 11, "a path");
        const auto los = reader.query("query.los", params, error);
        check(error.empty() && los["clear"].as_bool() && los["inRange"].as_bool(), "a clear shot"); // 10 cells straight count as 9
        (void)reader.query("query.path", *Json::parse(R"({"from":[1],"to":[2,2]})"), error);
        check(error.starts_with("InvalidParams"), "a bad cell");
        (void)reader.query("query.path", *Json::parse(R"({"from":[1,1],"to":[90,90],"maxNodes":3})"), error);
        check(error.starts_with("BudgetExceeded"), "too far for the limit");
        (void)reader.query("query.gold", params, error);
        check(error.starts_with("Unsupported"), "no such query");
        (void)reader.query("query.catalog", *Json::parse(R"({"domain":"item","ids":[501]})"), error);
        check(error.starts_with("Unsupported"), "no catalog installed");
        (void)reader.query("query.route", *Json::parse(R"({"map":"izlude"})"), error);
        check(error.starts_with("Unsupported"), "no map links installed");
    }
    { // every section by name
        for (const auto& name : SnapshotReader::sections()) {
            const auto section = reader.section(name);
            const bool absent = name == "login" || name == "storage";
            check(section.has_value() != absent, "section " + name);
        }
        check(!reader.section("gold"), "no such section");
    }
    { // a shop tells what a thing weighs: the bag cannot before the first one is bought
        const auto offer = [&] {
            shop.choose(5);
            shop.show(ShopWindow::Mode::buy, {{501, 0, "Red Potion", nullptr, 45, 30000, 0}});
            shop.place.visible = true;
            (void)step();
            return reader.section("shop")->value["rows"].as_array()[0]["unitWeight"];
        };
        check(offer().is_null(), "no catalog: unknown, not 0");
        const auto table = std::filesystem::temp_directory_path() / "ro_snapshot_reader_test_catalog.tsv";
        std::ofstream(table) << "version\ttest\nitem\t501\tRed_Potion\tRed Potion\thealing\t70\t0\t10\n";
        check(reader.load_catalog(table) == 1, "a catalog of one row");
        std::filesystem::remove(table);
        check(offer().as_number() == 70, "the weight of a thing that is not in the bag");
        shop.close();
        (void)step();
    }
    { // a full bag in time, together with the largest scene
        auto begin = packet(protocol::zc_inventory_start, 6), end = packet(protocol::zc_inventory_end, 4);
        game.receive(begin);
        for (int i = 0; i < 1000; ++i) game.receive(bag_item(std::uint16_t(i + 2), 501U + std::uint32_t(i), 1));
        game.receive(end);
        (void)step();
        const auto time = [&](const char* name) {
            const auto start = std::chrono::steady_clock::now();
            const auto section = reader.section(name);
            const auto ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count();
            std::cout << name << ": " << section->records.size() << " records, " << ms << " ms\n";
            return ms;
        };
        (void)time("bag");
        check(time("bag") < 20, "1000 items");
        for (std::uint32_t i = 0; i < 200; ++i) game.receive(unit(5, 110001000 + i, 0, 1002, 20 + i % 50, 40, "Poring"));
        (void)step();
        check(time("units") < 20, "200 units");
    }
    { // up again at the save point: the HP comes before the map change (rathena pc_respawn)
        const auto hp = [&](std::uint32_t value) {
            auto out = packet(protocol::zc_par_change, 8);
            put(out, 2, protocol::sp_hp, 2), put(out, 4, value, 4);
            game.receive(out);
        };
        hp(1);
        game.receive(vanish(self, 1));
        (void)step();
        check(!reader.section("self")->value["alive"].as_bool(true), "we died");
        hp(2);
        game.enter(50, 50);
        (void)step();
        const auto me = reader.section("self");
        check(me->value["alive"].as_bool() && me->value["hp"].as_number() == 2, "the HP the server gave, not all of it");
    }
    { // the targets of a quest: only a real one is a monster to a plugin
        constexpr std::uint32_t quest = 3447;
        const std::vector<std::string> names{"Poring", "pay_d03_i", "Demihuman, Medium", ""};
        const std::size_t size = 8 + 15 + 44 * names.size();
        auto list = packet(0x09f8, size); // ZC_ALL_QUEST_LIST3 (rathena clif_quest_send_list)
        put(list, 2, std::uint32_t(size), 2), put(list, 4, 1, 4), put(list, 8, quest, 4), list[12] = 1;
        put(list, 21, std::uint32_t(names.size()), 2);
        for (std::size_t i = 0; i < names.size(); ++i) {
            const auto at = 23 + 44 * i;
            put(list, at, quest * 1000 + std::uint32_t(i), 4), put(list, at + 8, 1002, 4), put(list, at + 18, 100, 2);
            text(list, at + 20, names[i]);
        }
        check(game.online.window_data.handle(list), "ZC_ALL_QUEST_LIST3");
        TwroText table;
        table.add_row("mob\t1002\t波利");
        game.online.world_info.map_title = [](const std::string& map) { return map == "pay_d03_i" ? std::string("月夜貓的惡夢") : std::string("未知的地區"); };
        game.online.twro_text = &table;
        for (const char* when : {"at first", "again, as after every packet of the windows"}) {
            client::localize_server_words(game.online);
            (void)step();
            const auto quests = reader.section("quests");
            const auto& goals = quests->records.at(std::to_string(quest))["objectives"].as_array();
            check(goals.size() == 4 && goals[0]["name"].as_string() == "波利" && goals[0]["monsterId"].as_number() == 1002, std::string("the Poring ") + when);
            check(goals[1]["name"].as_string() == "月夜貓的惡夢" && goals[1]["monsterId"].is_null(), std::string("anything on a map ") + when);
            check(goals[2]["name"].as_string() == "人類系、中型" && goals[2]["monsterId"].is_null(), std::string("a race and a size ") + when);
            check(goals[3]["name"].is_null() && goals[3]["monsterId"].is_null(), std::string("nothing said ") + when);
        }
        game.online.twro_text = nullptr, game.online.world_info.map_title = nullptr;
    }
    { // the link drops, another session begins
        game.online.drop_link("test");
        auto events = step();
        check(find(events, "Disconnected"), "link lost");
        Game next(server);
        reader.detach();
        check(!game.online.feed, "detached");
        context.online = &next.online, context.world = &next.world, context.hero = &next.hero;
        reader.set_context(context);
        next.receive(unit(5, poring, 0, 1002, 52, 50, "Poring")); // before the reader looked
        reader.update(now);
        next.enter(10, 10);
        (void)step();
        check(reader.section("units")->records.empty() && next.online.feed == &reader.feed(), "a clean start");
        { // a warp with the storage open: the server closes it without a word, and drops what is asked of it then
            const Bytes opens{0x08, 0x0b, 6, 0, 2, 0}; // ZC_INVENTORY_START, the storage
            next.receive(opens);
            (void)step();
            check(next.online.storage_open() && reader.section("session")->value["blockingWindow"].as_string() == "storage", "the storage is open");
            const auto version = next.online.storage_version();
            std::vector<std::uint16_t> sent;
            next.online.sent_ids = &sent;
            std::uint64_t cursor = 0;
            (void)reader.feed().read(cursor);
            next.enter(20, 20);
            next.online.sent_ids = nullptr;
            const auto heard = reader.feed().read(cursor); // evidence for the client's own tickets
            (void)step();
            const auto loaded = std::ranges::find(sent, protocol::cz_notify_actorinit), closes = std::ranges::find(sent, protocol::cz_close_store);
            check(closes != sent.end() && loaded < closes, "a server that kept it open is told, after the map is there");
            check(!next.online.storage_open() && next.online.storage_version() != version, "closed with the map");
            check(find(heard, "_storage_closed"), "a ticket that waits for it hears of it");
            check(reader.section("session")->value["blockingWindow"].is_null() &&
                      !reader.section("session")->value["storage"]["open"].as_bool(true),
                  "and the plugins see it");
        }
        reader.detach();
        check(!next.online.feed, "the tap is out before the session ends");
    }
    if (!failures) std::cout << "snapshot_reader_test: ok\n";
    return failures ? 1 : 0;
}
