// What a plugin reads about items, and the words the sections use (ro_client/src/game_api: item_fingerprint,
// item_records, game_facts, login_view).
#include "game_api/game_facts.hpp"
#include "game_api/item_fingerprint.hpp"
#include "game_api/item_records.hpp"
#include "game_api/login_view.hpp"

#include <chrono>
#include <iostream>
#include <map>
#include <set>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}
} // namespace

int main() {
    using namespace client::game_api;
    using ro::protocol::InventoryItem;
    InventoryItem sword;
    sword.index = 7, sword.item_id = 1201, sword.type = ro::protocol::it_weapon, sword.amount = 1;
    sword.equipment = true, sword.location = 2;

    { // fingerprint: changes with the item, not with how many or where it is
        const auto base = item_fingerprint(sword);
        check(base.size() == 16 && base == item_fingerprint(sword), "fingerprint is stable");
        const auto changed = [&](auto edit) {
            auto other = sword;
            edit(other);
            return item_fingerprint(other) != base;
        };
        check(changed([](auto& i) { i.item_id = 1202; }), "another item");
        check(changed([](auto& i) { i.refine = 1; }), "refine");
        check(changed([](auto& i) { i.grade = 1; }), "grade");
        check(changed([](auto& i) { i.cards[2] = 4001; }), "card");
        check(changed([](auto& i) { i.bind_on_equip = 2; }), "binding");
        check(changed([](auto& i) { i.damaged = true; }), "damage");
        check(changed([](auto& i) { i.identified = false; }), "identification");
        check(changed([](auto& i) { i.expire_time = 5; }), "expiry");
        check(changed([](auto& i) { i.option_count = 1, i.options[0].index = 3; }), "option");
        check(!changed([](auto& i) { i.amount = 9; }), "the amount does not count");
        check(!changed([](auto& i) { i.favorite = true; }), "the favourite tab does not count");
        check(!changed([](auto& i) { i.wear_state = 2; }), "being worn does not count");
        auto first = sword, second = sword;
        first.cards[0] = 4001, second.cards[1] = 4001;
        check(item_fingerprint(first) != item_fingerprint(second), "the slot of a card counts");
    }
    { // records
        ItemFacts facts;
        facts.name = "短劍", facts.category = "equipment", facts.weight = 400, facts.slots = 3;
        auto item = sword;
        item.cards = {4001, 0, 0, 0}, item.bind_on_equip = 2, item.wear_state = 2;
        const auto full = item_record(item, "", &facts, 0);
        check(full["index"].as_number() == 7 && full["itemId"].as_number() == 1201, "index and item");
        check(full["name"].as_string() == "短劍", "the catalog's name when the client has none");
        check(full["category"].as_string() == "equipment" && full["unitWeight"].as_number() == 400, "kind and weight");
        check(full["bound"].as_bool() && full["equipped"].as_bool() && full["wearSlots"].as_number() == 2, "bound and worn");
        check(full["cards"].as_array().size() == 1 && full["slots"].as_number() == 3, "cards without the empty slots");
        check(full["readyAtMs"].is_number() && full["expiresAt"].is_null(), "ready now, never expires");
        InventoryItem potion;
        potion.item_id = 501, potion.amount = 20;
        const auto bare = item_record(potion, "", nullptr, {});
        check(bare["name"].is_null() && bare["unitWeight"].is_null() && bare["slots"].is_null(), "no table: unknown, not 0");
        check(bare["bound"].is_null(), "nothing tells whether something that stacks is bound");
        check(bare["category"].as_string() == "healing" && bare["readyAtMs"].is_null(), "the packet's type is enough");
        sword.bind_on_equip = 1;
        check(!item_record(sword, "", nullptr, {})["bound"].as_bool(true), "will bind when worn is not bound yet");
    }
    { // words
        check(item_category(12) == std::string("equipment") && item_category(7) == std::string("other"), "shadow gear, egg");
        check(item_category(nullptr).is_null(), "a floor item without a table has no kind");
        check(storage_kind("Storage") == std::string("personal") && storage_kind("Guild Storage") == std::string("guild"), "whose storage it is");
        check(storage_kind("") == std::string("other") && storage_kind("Premium") == std::string("other"), "a storage nobody knows is not taken for the character's own");
        check(unit_kind(0, 150001, 7) == std::string("player"), "player");
        check(unit_kind(0, 0, 7) == std::string("other"), "a player's body without a character is no player");
        check(unit_kind(5, 0, 1002) == std::string("monster") && unit_kind(6, 0, 45) == std::string("warp"), "monster, warp");
        check(unit_kind(0xc, 0, 1002) == std::string("npc"), "an NPC that looks like a monster is an NPC");
        check(unit_kind(8, 0, 6001) == std::string("companion") && unit_kind(99, 0, 0) == std::string("other"), "companion");
        check(mounts(0, false).as_array().empty(), "on foot");
        const auto both = mounts(0x200000 | 0x20, true).as_array();
        check(both.size() == 3 && both[1].as_string() == "warg" && both[2].as_string() == "cash", "mounts");
        check(skill_target(1, nullptr).as_string() == "enemy" && skill_target(0x20, nullptr).as_string() == "ground", "targets");
        check(skill_target(0, nullptr).as_string() == "passive", "passive");
        using Ids = std::vector<std::uint32_t>;
        check(state_statuses(0, 0).empty() && state_statuses(1, 0) == Ids{875} && state_statuses(4, 0) == Ids{878}, "petrified, asleep");
        check(state_statuses(0, 0x1) == Ids{883} && state_statuses(0, 0x14) == Ids{885, 887}, "poisoned; silenced and blind");
        check(state_statuses(3, 0x40) == Ids{877, 889} && state_statuses(99, 0).empty(), "stunned and bleeding; not a state");
        SkillFacts heal;
        heal.target = "friend";
        check(skill_target(0, &heal).as_string() == "friend", "a packet without the bits: the table's word");
        check(element_now(3, 0) == 3 && element_now(3, 2) == 1 && element_now(3, 1) == 2, "frozen is water, petrified earth");
        check(SkillFacts::at({1, 2, 3}, 2) == 2 && SkillFacts::at({4}, 9) == 4 && !SkillFacts::at({}, 1), "by level");
        check(!SkillFacts::at({1}, 0), "not learned: no cost");
    }
    { // login
        LoginView view;
        view.stage = LoginView::Stage::pin_pad;
        view.pin_action = pin_action(1);
        view.slots.push_back({2, "Tester", 7, 99, 50, "prontera"});
        const auto section = login_section(view);
        check(!section.keyed && section.value["stage"].as_string() == "pin_pad", "stage");
        check(section.value["pinAction"].as_string() == "enter" && section.value["error"].is_null(), "PIN asked for");
        check(section.value["maxSlots"].is_null() && section.value["servers"].is_array(), "unknown slots are null");
        check(section.value["slots"].as_array()[0]["slot"].as_number() == 2, "a taken slot keeps its number");
        check(pin_action(4) == LoginView::PinAction::create && pin_action(0) == LoginView::PinAction::none, "PIN states");
        check(login_error(LoginError::pin_rejected) == "PinRejected", "error code");
        check(login_error(LoginError::server_refused, "8") == "ServerRefused: 8", "error with a detail");
        check(create_refused(0) == LoginError::name_taken && create_refused(2) == LoginError::create_denied, "creation refused");
    }
    { // a full storage in time
        std::map<std::string, Json> records;
        ItemFacts facts;
        facts.name = "短劍", facts.category = "equipment";
        double best = 1e9;
        for (int round = 0; round < 10; ++round) {
            records.clear();
            const auto start = std::chrono::steady_clock::now();
            for (int i = 0; i < 1000; ++i) {
                sword.index = std::uint16_t(i);
                records.emplace(std::to_string(i), item_record(sword, "短劍", &facts, 0));
            }
            best = std::min(best, std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count());
        }
        std::cout << "1000 records: " << best << " ms\n";
        check(records.size() == 1000 && best < 20, "1000 records"); // the goal is 1-2 ms; a busy machine gets room
        ItemRecordCache cache;
        std::vector<InventoryItem> list(1000, sword);
        for (std::size_t i = 0; i < list.size(); ++i) list[i].index = std::uint16_t(i);
        const auto all = [&] {
            cache.begin();
            for (const auto& item : list) records[std::to_string(item.index)] = cache.record(item, "短劍", &facts);
            cache.end();
        };
        all();
        best = 1e9;
        for (int round = 0; round < 10; ++round) {
            const auto start = std::chrono::steady_clock::now();
            all();
            best = std::min(best, std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count());
        }
        std::cout << "again, from the cache: " << best << " ms\n";
        list[5].amount = 3, list[6].refine = 7, list[7].wear_state = 2, list[8].favorite = true;
        all();
        check(records["5"]["amount"].as_number() == 3 && records["6"]["refine"].as_number() == 7, "a changed item is built anew");
        check(records["7"]["equipped"].as_bool() && records["8"]["favorite"].as_bool(), "also when only worn or moved");
        auto copy = records["9"];
        copy.set("readyAtMs", 5);
        all();
        check(records["9"]["readyAtMs"].as_number() == 0, "changing a record leaves the cache alone");
    }
    if (!failures) std::cout << "game_api_items_test: ok\n";
    return failures ? 1 : 0;
}
