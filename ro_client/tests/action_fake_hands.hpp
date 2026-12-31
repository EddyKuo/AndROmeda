// A game made of plain values for the action runner's tests: it notes what was sent and answers nothing by itself.
#pragma once

#include "game_api/action_hands.hpp"
#include "game_api/item_fingerprint.hpp"
#include "skills/skill_reach.hpp"

#include <cstdlib>
#include <iostream>
#include <set>
#include <string>
#include <vector>

namespace client::game_api {

struct FakeHands final : Hands {
    double now = 1000;
    HeroNow me;
    std::map<std::string, UnitNow> units;
    std::map<std::string, FloorNow> floor;
    std::set<std::pair<int, int>> walls;
    std::map<std::uint32_t, SkillNow> skills;
    std::map<std::uint32_t, double> cooldowns;
    Items bag_, cart_items_, storage_items_;
    StorageNow storage_;
    CartNow cart_;
    BankNow bank_;
    DialogNow dialog_;
    std::map<std::uint32_t, RoomNow> rooms;
    PartyNow party_;
    ShopNow shop_;
    RefineNow refine_;
    std::map<std::uint32_t, int> slots;
    OrderNow order_;
    TimeNow time_;
    NavNow nav;
    bool route = true;
    std::optional<WarpMenuNow> warp;
    std::optional<ItemPickNow> pick;
    std::optional<MakeNow> making;
    std::map<std::string, CompanionNow> companions;
    std::map<std::uint32_t, int> weights;
    std::map<std::uint32_t, std::string> names;
    std::set<std::uint32_t> quest;
    std::map<std::uint16_t, StatNow> stats;
    bool mount = false, halter = false, bird = false;
    bool approach = false; // the next pick-up or ground skill walks up first
    std::vector<GameEvent> events;
    std::vector<std::string> sent;

    FakeHands() {
        me.ready = true;
        me.x = me.y = 50;
        me.self = 1;
        me.sp = 100, me.zeny = 10000, me.max_weight = 20000;
        me.map = "prontera";
    }

    void push(const char* type, control::Json::Object data) {
        GameEvent e;
        e.type = type;
        e.data = control::Json(std::move(data));
        events.push_back(std::move(e));
    }
    [[nodiscard]] std::string last() const { return sent.empty() ? std::string{} : sent.back(); }
    void note(std::string what) { sent.push_back(std::move(what)); }
    // As Online: every order replaces the approach before it.
    void ordered() {
        ++order_.serial;
        order_.pickup = 0;
        order_.ground_skill = order_.chase_given_up = false;
    }

    double now_ms() const override { return now; }
    HeroNow hero() const override { return me; }
    std::optional<UnitNow> unit(const std::string& key) const override {
        if (key == "self") return UnitNow{UnitNow::Kind::player, me.self, me.x, me.y, !me.dead, false};
        const auto it = units.find(key);
        return it == units.end() ? std::nullopt : std::optional(it->second);
    }
    std::optional<UnitNow> unit_by_id(std::uint32_t id) const override {
        for (const auto& [key, u] : units) {
            if (u.id == id) return u;
        }
        return std::nullopt;
    }
    std::optional<FloorNow> floor_item(const std::string& key) const override {
        const auto it = floor.find(key);
        return it == floor.end() ? std::nullopt : std::optional(it->second);
    }
    bool walkable(ro::GridPoint c) const override { return c.x < 400 && c.y < 400 && !walls.contains({int(c.x), int(c.y)}); }
    std::vector<ro::GridPoint> path(ro::GridPoint from, ro::GridPoint to) const override {
        if (!walkable(to)) return {};
        std::vector<ro::GridPoint> out{from};
        while (from != to) {
            from.x += to.x > from.x ? 1u : to.x < from.x ? ~0u : 0u;
            from.y += to.y > from.y ? 1u : to.y < from.y ? ~0u : 0u;
            out.push_back(from);
        }
        return out;
    }
    std::optional<SkillNow> skill(std::uint32_t id) const override {
        const auto it = skills.find(id);
        return it == skills.end() ? std::nullopt : std::optional(it->second);
    }
    double item_ready_in_ms(std::uint32_t id) const override { return cooldowns.contains(id) ? cooldowns.at(id) : 0; }
    const Items& bag() const override { return bag_; }
    const Items& cart_items() const override { return cart_items_; }
    const Items& storage_items() const override { return storage_items_; }
    StorageNow storage() const override { return storage_; }
    CartNow cart() const override { return cart_; }
    DialogNow dialog() const override { return dialog_; }
    std::optional<RoomNow> npc_room(std::uint32_t id) const override {
        const auto it = rooms.find(id);
        return it == rooms.end() ? std::nullopt : std::optional(it->second);
    }
    PartyNow party() const override { return party_; }
    ShopNow shop() const override { return shop_; }
    RefineNow refine() const override { return refine_; }
    std::optional<int> item_slots(std::uint32_t id) const override {
        return slots.contains(id) ? std::optional(slots.at(id)) : std::nullopt;
    }
    OrderNow order() const override { return order_; }
    TimeNow server_time() const override { return time_; }
    NavNow navigation() const override { return nav; }
    bool route_exists(const std::string&, int, int, std::int64_t) const override { return route; }
    std::optional<WarpMenuNow> warp_menu() const override { return warp; }
    std::optional<ItemPickNow> item_pick() const override { return pick; }
    std::optional<MakeNow> make_list() const override { return making; }
    CompanionNow companion(const std::string& which) const override {
        return companions.contains(which) ? companions.at(which) : CompanionNow{};
    }
    std::optional<int> item_weight(std::uint32_t id) const override {
        return weights.contains(id) ? std::optional(weights.at(id)) : std::nullopt;
    }
    std::string item_name(std::uint32_t id) const override { return names.contains(id) ? names.at(id) : std::string{}; }
    bool quest_item(std::uint32_t id) const override { return quest.contains(id); }
    std::optional<StatNow> stat(std::uint16_t id) const override {
        return stats.contains(id) ? std::optional(stats.at(id)) : std::nullopt;
    }
    bool mounted() const override { return mount; }
    bool falcon() const override { return bird; }
    BankNow bank() const override { return bank_; }
    bool halter_mounted() const override { return halter; }
    std::vector<GameEvent> evidence() override { return std::exchange(events, {}); }

    void walk(ro::GridPoint c) override {
        ordered();
        me.target = 0;
        me.walking = true;
        note("walk " + std::to_string(c.x) + "," + std::to_string(c.y));
    }
    void set_sitting(bool sit) override {
        ordered();
        note(sit ? "sit" : "stand");
    }
    void attack(std::uint32_t id) override {
        ordered();
        ++order_.sent;
        me.target = id;
        note("attack " + std::to_string(id));
    }
    void stop_attack() override {
        me.target = 0;
        note("stop_attack");
    }
    void cast_unit(std::uint16_t s, std::uint16_t l, std::uint32_t id) override {
        ordered();
        ++order_.sent, ++order_.casts;
        note("cast " + std::to_string(s) + ":" + std::to_string(l) + " on " + std::to_string(id));
    }
    void cast_ground(std::uint16_t s, std::uint16_t l, ro::GridPoint c) override {
        ordered();
        ++order_.casts;
        if (approach) order_.ground_skill = true;
        else ++order_.sent;
        note("ground " + std::to_string(s) + ":" + std::to_string(l) + " at " + std::to_string(c.x) + "," + std::to_string(c.y));
    }
    void drop_approach() override {
        order_.pickup = 0;
        order_.ground_skill = false;
        note("drop_approach");
    }
    void use_item(std::uint16_t i, std::uint32_t unit, std::optional<ro::GridPoint> cell) override {
        note("use " + std::to_string(i) + (unit ? " on " + std::to_string(unit) : "") +
             (cell ? " at " + std::to_string(int(cell->x)) + "," + std::to_string(int(cell->y)) : ""));
    }
    void pick_up(std::uint32_t id) override {
        ordered();
        if (approach) order_.pickup = id;
        else ++order_.sent;
        note("pick_up " + std::to_string(id));
    }
    void equip(std::uint16_t i) override { note("equip " + std::to_string(i)); }
    void unequip(std::uint16_t i) override { note("unequip " + std::to_string(i)); }
    void dismount() override { note("dismount"); }
    void answer_warp(std::optional<std::size_t> choice) override {
        warp.reset();
        note(choice ? "warp " + std::to_string(*choice) : "warp cancel");
    }
    void answer_pick(std::optional<std::uint16_t> index) override {
        pick.reset();
        note(index ? "pick " + std::to_string(*index) : "pick cancel");
    }
    void answer_make(std::optional<std::uint32_t> item) override {
        making.reset();
        note(item ? "make " + std::to_string(*item) : "make cancel");
    }
    void respawn() override { note("respawn"); }
    bool navigate(const std::string& map, int, int, std::int64_t most) override {
        ordered();
        nav = {NavNow::End::none, true, {}};
        note("navigate " + map + " " + std::to_string(most));
        return true;
    }
    void stop_navigation() override {
        if (nav.active) nav = {NavNow::End::stopped, false, {}};
        note("stop_navigation");
    }
    void talk(std::uint32_t npc) override { note("talk " + std::to_string(npc)); }
    void dialog_next() override { note("next"); }
    void dialog_close() override {
        dialog_.open = false;
        note("close");
    }
    void dialog_choose(std::size_t o) override { note("choose " + std::to_string(o)); }
    void dialog_number(std::int32_t v) override { note("number " + std::to_string(v)); }
    void dialog_text(const std::string&) override { note("text"); }
    void room_enter(std::uint32_t id) override { note("room " + std::to_string(id)); }
    void room_leave() override { note("leave room"); }
    void party_create(const std::string& name) override { note("party " + name); }
    void party_share(bool evenly, std::optional<bool> items) override {
        note(std::string(evenly ? "share evenly" : "share not") + (items ? *items ? ", items too" : ", items not" : ""));
    }
    void party_invite(const std::string& name) override { note("invite " + name); }
    void party_leave() override { note("leave party"); }
    void party_answer(bool join) override {
        party_.invitation.reset();
        note(join ? "join" : "decline");
    }
    void shop_open(bool sell) override { note(sell ? "shop sell" : "shop buy"); }
    void shop_buy(const std::vector<ro::protocol::BuyOrder>& orders) override {
        for (const auto& o : orders) note("buy " + std::to_string(o.item_id) + "x" + std::to_string(o.amount));
    }
    void shop_sell(const std::vector<ro::protocol::SellOrder>& orders) override {
        for (const auto& o : orders) note("sell " + std::to_string(o.index) + "x" + std::to_string(o.amount));
    }
    void shop_close() override { note("shop close"); }
    void barter_buy(const std::vector<std::pair<std::uint32_t, std::uint32_t>>& rows) override {
        for (const auto& [row, amount] : rows) note("barter row " + std::to_string(row) + "x" + std::to_string(amount));
    }
    void refine_put(std::uint16_t i) override { note("refine put " + std::to_string(i)); }
    void refine_do(std::uint16_t i, std::uint32_t material, int blessings) override {
        note("refine " + std::to_string(i) + " with " + std::to_string(material) + (blessings ? " and blessings " + std::to_string(blessings) : ""));
    }
    void refine_close() override {
        refine_ = {};
        note("refine close");
    }
    void insert_card(std::uint16_t card, std::uint16_t gear) override {
        note("card " + std::to_string(card) + " into " + std::to_string(gear));
    }
    void move_item(Move way, std::uint16_t i, std::uint32_t n) override {
        note("move " + std::to_string(int(way)) + " " + std::to_string(i) + "x" + std::to_string(n));
    }
    void storage_close() override { note("storage close"); }
    void bank_look() override { note("bank look"); }
    void bank_deposit(std::int32_t zeny) override { note("bank deposit " + std::to_string(zeny)); }
    void bank_withdraw(std::int32_t zeny) override { note("bank withdraw " + std::to_string(zeny)); }
    void raise_stat(std::uint16_t id) override { note("stat " + std::to_string(id)); }
    void raise_skill(std::uint16_t id) override { note("skill " + std::to_string(id)); }
    void feed(const std::string& which) override { note("feed " + which); }
    void dismiss_mercenary() override { note("dismiss mercenary"), companions.erase("mercenary"); }
    void companion_attack(const std::string& which, std::uint32_t id) override {
        note(which + " attack " + std::to_string(id));
    }
};

} // namespace client::game_api
