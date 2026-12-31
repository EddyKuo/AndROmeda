// game_api: what the action runner may see and do (261 §5, 263 §4.1). The client implements it over Online
// and its windows (app/client_hands.cpp); the tests use a fake, so every refusal and every outcome of
// 266 §15 is checked without GL or a socket. Main thread only.
//
// The reading side answers from what the client knows now. The doing side sends at most the packets a
// click would send and never waits; the runner has checked everything before it calls one.
#pragma once

#include "game_api/game_port.hpp"
#include "game_api/item_rules.hpp"

#include "ro/gat.hpp"
#include "ro/protocol.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <utility>
#include <vector>

namespace client::game_api {

using Items = std::map<std::uint16_t, Item>;

struct HeroNow {
    bool ready = false; // on a map and the server takes requests
    bool dead = false, sitting = false, casting = false, walking = false;
    bool manual = false; // the player is steering right now (holding the walk button, typing a line)
    int x = 0, y = 0;
    std::uint32_t self = 0;
    std::uint32_t char_id = 0; // on the things that the character has made
    std::uint32_t target = 0; // the standing attack's target, 0: none
    int attack_range = 1;
    int attack_motion_ms = 0; // the server's amotion (SP_ASPD); 0: not known
    double skill_from_ms = 0; // after a combo step (ZC_COMBODELAY): no skill before this, on the clock of now_ms()
    std::int64_t sp = 0, zeny = 0, weight = 0, max_weight = 0;
    int skill_points = 0;
    std::uint32_t room = 0; // the chat room the character sits in, 0: none; the server lets it do nothing else there
    std::string map;
    // Goes up with every ZC_NPCACK_MAPMOVE: a map change, a respawn or a teleport on the same map.
    std::uint64_t moves = 0;
};

struct UnitNow {
    enum class Kind { monster, player, npc, warp, companion, other } kind = Kind::other;
    std::uint32_t id = 0;
    int x = 0, y = 0;
    bool alive = true;
    bool attackable = false; // a click would attack it (monsters; players where the map allows it)
};

// A chat room that an NPC keeps; the NPC itself may be hidden.
struct RoomNow {
    std::uint32_t id = 0;
    bool locked = false; // a password is asked for
};

struct PartyNow {
    std::string name;    // empty: in none
    bool leader = false; // we lead it
    int exp = -1;        // ZC_REQ_GROUPINFO_CHANGE_V2: 0 each their own, 1 shared evenly; -1: not told yet
    std::vector<std::string> members;
    std::optional<std::string> invitation; // the party that asks us to join; the server does not say who asked
    int items = -1; // like exp, for what is picked up: 1 anybody picks up and it goes to one of us
};

struct FloorNow {
    std::uint32_t id = 0, item_id = 0;
    int x = 0, y = 0, amount = 1;
    bool refused = false; // the server refused it before
    bool asked = false;   // a request for it is with the server
};

struct SkillNow {
    std::uint16_t level = 0;
    std::uint32_t target = 0; // ro::protocol::SkillTarget bits
    int sp = 0, range = 0;    // at the learned level
    double ready_in_ms = 0;
    bool upgradable = false;
};

struct DialogNow {
    enum class Kind { waiting, next, close, menu, number, text } kind = Kind::waiting;
    bool open = false;
    std::uint32_t npc = 0;
    std::uint64_t step = 0;             // the dialog section's step
    std::vector<std::string> options;   // as the dialog section shows them, in the server's order
    std::vector<std::string> server_options; // as the server sent them
    std::string server_text;            // the page's lines as the server sent them, '\n' between
};

struct ShopNow {
    struct Buy {
        std::uint32_t item_id = 0;
        std::int64_t price = 0; // what is charged (after Discount)
    };
    // A barter shop's row; row is the server's number for it. unlimited stock: -1.
    struct Barter {
        struct Cost {
            std::uint32_t item_id = 0;
            std::int64_t amount = 0; // for one
            int refine = 0;          // 0: the server named none
        };
        std::uint32_t row = 0, item_id = 0;
        std::int64_t price = 0, stock = -1; // price: the Zeny on top
        std::vector<Cost> cost;
    };
    bool open = false;
    std::string key, mode; // mode: choose, buy, sell, barter
    std::uint64_t revision = 0;
    std::vector<Buy> buy;
    std::map<std::uint16_t, std::int64_t> sell; // bag index -> what the shop pays for one
    std::vector<Barter> barter;
};

// The refining window that a smith opens (rathena refineui). Until it is closed the server lets the character do
// nothing else (pc_cant_act2).
struct RefineNow {
    struct Material {
        std::uint32_t item_id = 0;
        std::int64_t fee = 0;
    };
    bool open = false;
    bool cannot_refine = false;         // the last list was empty
    std::optional<std::uint16_t> index; // the bag slot in it
    std::vector<Material> materials;
    int blessing = 0;   // how many Blacksmith Blessings make one try safe; 0: none may be used
    unsigned lists = 0; // goes up with every list of materials
};

struct StorageNow {
    bool open = false, personal = false; // personal: not a guild's, and not one the client cannot name
    int used = 0, max = 0;
};

struct CartNow {
    bool there = false;
    int used = 0, max = 0;
    std::int64_t weight = 0, max_weight = 0;
};

struct BankNow {
    bool known = false; // the balance has been told since the login
    std::int64_t zeny = 0;
    unsigned answers = 0; // goes up with every answer to a deposit or a withdrawal
    int reason = 0;       // of the last one; 0: done (rathena e_BANKING_DEPOSIT_ACK, e_BANKING_WITHDRAW_ACK)
    unsigned looks = 0;   // goes up with every answer to a look: it says nothing of a deposit that is still open
};

struct CompanionNow {
    bool known = false, alive = false, resting = false;
    std::uint32_t unit = 0;
    int hp_percent = 0;
};

// What Online is still doing by itself for the last request (its approach, 263 §7.1).
struct OrderNow {
    std::uint64_t serial = 0;    // goes up with every order to walk, attack, cast or pick up, whoever gave it
    std::uint64_t sent = 0;      // goes up when a skill, pick-up or attack request itself is sent
    std::uint64_t casts = 0;     // goes up with every order to cast, whoever gave it
    std::uint32_t pickup = 0;    // walking to this floor item
    bool ground_skill = false;   // walking until a ground skill is in range
    bool chase_given_up = false; // an attack the server keeps calling out of reach
};

// The client asks for the server's time every ten seconds. How often so far, and how often it was told.
struct TimeNow {
    std::uint64_t asked = 0, answered = 0;
};

struct NavNow {
    enum class End { none, arrived, no_route, budget, stuck, service, dialog, dead, stopped } end = End::none;
    bool active = false;
    std::string message;
};

// The Teleport skill's list of places waiting for an answer.
struct WarpMenuNow {
    std::vector<std::string> maps; // "Random", then the save point's map
};

// The server's list of things of which one is to be picked (rathena menuskill_id): until it is answered or
// cancelled the server drops every other skill.
struct ItemPickNow {
    std::string kind;                   // identify, egg, card, refine, repair
    std::vector<std::uint16_t> indexes; // bag indexes, as the server sent them
};

// The server's list for making arrows, or something by forging, brewing or cooking. The same lock: every other skill
// is dropped until it is answered or cancelled.
struct MakeNow {
    std::string kind;                 // arrow, produce, cooking
    std::vector<std::uint32_t> items; // arrow: what they can be made of; else: what can be made
};

class Hands {
public:
    virtual ~Hands() = default;

    [[nodiscard]] virtual double now_ms() const = 0;
    [[nodiscard]] virtual HeroNow hero() const = 0;
    [[nodiscard]] virtual std::optional<UnitNow> unit(const std::string& key) const = 0;
    [[nodiscard]] virtual std::optional<UnitNow> unit_by_id(std::uint32_t id) const = 0;
    [[nodiscard]] virtual std::optional<FloorNow> floor_item(const std::string& key) const = 0;
    // Cells from one to the other, both included; empty: no way, or a cell outside the map.
    [[nodiscard]] virtual std::vector<ro::GridPoint> path(ro::GridPoint from, ro::GridPoint to) const = 0;
    [[nodiscard]] virtual bool walkable(ro::GridPoint cell) const = 0;
    [[nodiscard]] virtual std::optional<SkillNow> skill(std::uint32_t id) const = 0;
    [[nodiscard]] virtual double item_ready_in_ms(std::uint32_t item_id) const = 0;
    [[nodiscard]] virtual const Items& bag() const = 0;
    [[nodiscard]] virtual const Items& cart_items() const = 0;
    [[nodiscard]] virtual const Items& storage_items() const = 0;
    [[nodiscard]] virtual StorageNow storage() const = 0;
    [[nodiscard]] virtual CartNow cart() const = 0;
    [[nodiscard]] virtual BankNow bank() const = 0;
    [[nodiscard]] virtual DialogNow dialog() const = 0;
    // Of an NPC; nothing: there is none with this id, or a player keeps it.
    [[nodiscard]] virtual std::optional<RoomNow> npc_room(std::uint32_t id) const = 0;
    [[nodiscard]] virtual PartyNow party() const = 0;
    [[nodiscard]] virtual ShopNow shop() const = 0;
    [[nodiscard]] virtual RefineNow refine() const = 0;
    [[nodiscard]] virtual OrderNow order() const = 0;
    [[nodiscard]] virtual TimeNow server_time() const = 0;
    [[nodiscard]] virtual NavNow navigation() const = 0;
    // Whether navigate() would find a route now.
    [[nodiscard]] virtual bool route_exists(const std::string& map, int x, int y, std::int64_t max_zeny) const = 0;
    [[nodiscard]] virtual std::optional<WarpMenuNow> warp_menu() const = 0;
    [[nodiscard]] virtual std::optional<ItemPickNow> item_pick() const = 0;
    [[nodiscard]] virtual std::optional<MakeNow> make_list() const = 0;
    [[nodiscard]] virtual CompanionNow companion(const std::string& which) const = 0; // pet, homunculus, mercenary
    // In tenths, as HeroNow::weight; nothing: not known.
    [[nodiscard]] virtual std::optional<int> item_weight(std::uint32_t item_id) const = 0;
    // How many cards it can hold; nothing: not known.
    [[nodiscard]] virtual std::optional<int> item_slots(std::uint32_t item_id) const = 0;
    // The item's name when the client's tables have it; empty: nothing is known about it.
    [[nodiscard]] virtual std::string item_name(std::uint32_t item_id) const = 0;
    [[nodiscard]] virtual bool quest_item(std::uint32_t item_id) const = 0;
    // A base stat or trait by rathena SP number; nothing: the character has none.
    struct StatNow {
        int value = 0, cost = 0, points = 0; // cost of the next point, points that can pay for it
    };
    [[nodiscard]] virtual std::optional<StatNow> stat(std::uint16_t id) const = 0;
    // The mount states CZ_REQ_CARTOFF takes off first (rathena clif_parse_RemoveOption); with none on, the
    // same packet would drop the cart.
    [[nodiscard]] virtual bool mounted() const = 0;
    [[nodiscard]] virtual bool falcon() const = 0; // goes with the mount, before the cart
    [[nodiscard]] virtual bool halter_mounted() const = 0; // the all-jobs mount: only its item ends it
    // Everything the packet handlers noted since the last call, '_' evidence included.
    [[nodiscard]] virtual std::vector<GameEvent> evidence() = 0;

    virtual void walk(ro::GridPoint cell) = 0;
    virtual void set_sitting(bool sit) = 0;
    virtual void attack(std::uint32_t unit) = 0;
    virtual void stop_attack() = 0;
    virtual void cast_unit(std::uint16_t skill, std::uint16_t level, std::uint32_t unit) = 0;
    virtual void cast_ground(std::uint16_t skill, std::uint16_t level, ro::GridPoint cell) = 0;
    // Drops an approach (pick-up, ground skill, chase, a walk piece) that has not become a request yet.
    virtual void drop_approach() = 0;
    // unit or cell: what the skill that the item casts is for (rathena itemskill). Neither: the player aims it.
    virtual void use_item(std::uint16_t index, std::uint32_t unit, std::optional<ro::GridPoint> cell) = 0;
    virtual void pick_up(std::uint32_t item) = 0;
    virtual void equip(std::uint16_t index) = 0;
    virtual void unequip(std::uint16_t index) = 0;
    virtual void dismount() = 0;
    virtual void answer_warp(std::optional<std::size_t> choice) = 0; // nothing: cancel
    virtual void answer_pick(std::optional<std::uint16_t> index) = 0; // nothing: cancel
    virtual void answer_make(std::optional<std::uint32_t> item) = 0;  // nothing: cancel
    virtual void respawn() = 0;
    // False when no route fits (nothing was started).
    virtual bool navigate(const std::string& map, int x, int y, std::int64_t max_zeny) = 0;
    virtual void stop_navigation() = 0; // also closes the dialog it opened
    virtual void talk(std::uint32_t npc) = 0;
    virtual void dialog_next() = 0;
    virtual void dialog_close() = 0;
    virtual void dialog_choose(std::size_t option) = 0;
    virtual void dialog_number(std::int32_t value) = 0;
    virtual void dialog_text(const std::string& text) = 0;
    virtual void room_enter(std::uint32_t room) = 0;
    virtual void room_leave() = 0;
    virtual void party_create(const std::string& name) = 0;
    virtual void party_share(bool evenly, std::optional<bool> items) = 0; // items: nullopt leaves both options on them
    virtual void party_invite(const std::string& name) = 0;
    virtual void party_answer(bool join) = 0;
    virtual void party_leave() = 0; // a leader who leaves ends the party (ro_server PartyService, rathena party_leave)
    virtual void shop_open(bool sell) = 0;
    virtual void shop_buy(const std::vector<ro::protocol::BuyOrder>& orders) = 0;
    virtual void shop_sell(const std::vector<ro::protocol::SellOrder>& orders) = 0;
    virtual void shop_close() = 0;
    virtual void barter_buy(const std::vector<std::pair<std::uint32_t, std::uint32_t>>& rows) = 0; // row, amount
    virtual void refine_put(std::uint16_t index) = 0;
    virtual void refine_do(std::uint16_t index, std::uint32_t material, int blessings) = 0;
    virtual void refine_close() = 0;
    virtual void insert_card(std::uint16_t card, std::uint16_t gear) = 0;
    enum class Move { bag_to_storage, storage_to_bag, cart_to_storage, storage_to_cart, bag_to_cart, cart_to_bag };
    virtual void move_item(Move way, std::uint16_t index, std::uint32_t amount) = 0;
    virtual void storage_close() = 0;
    virtual void bank_look() = 0;
    virtual void bank_deposit(std::int32_t zeny) = 0;
    virtual void bank_withdraw(std::int32_t zeny) = 0;
    virtual void raise_stat(std::uint16_t id) = 0;
    virtual void raise_skill(std::uint16_t id) = 0;
    virtual void feed(const std::string& which) = 0; // pet, homunculus
    virtual void companion_attack(const std::string& which, std::uint32_t unit) = 0;
    virtual void dismiss_mercenary() = 0;
};

} // namespace client::game_api
