// game_api: carries out the actions of 266 §15 and settles them (261 §5, 263 §4.1).
//
// Everything a click would silently fail on is checked before anything is sent, and a refusal has one of the
// codes of 266 §15. A ticket is settled by the server's answer (evidence from the packet handlers) or by the
// state it was meant to change, never because a function returned. When neither came, the runner keeps
// waiting: whether that becomes TimedOut and Unknown is the host's to say. Main thread only, no GL, no socket.
//
// Further codes this client uses: NotReady, Sitting, Casting, Busy, ManualInput, Stuck, MapChanged,
// SessionLost, InvalidTarget, NotEnoughZeny, NotEnoughPoints, BagFull, Damaged, Interrupted, MissingItem,
// InParty, NotInParty, NotPartyLeader, NameTaken, PartyFull, Declined, Offline, LevelsTooFar.
//
// action_plans.cpp has what happens before sending, action_runner.cpp what happens after.
#pragma once

#include "game_api/action_hands.hpp"
#include "game_api/game_port.hpp"

#include <cstdint>
#include <list>
#include <string>
#include <vector>

namespace client::game_api {

class ActionRunner {
public:
    // The game to act on; null: the session ended, and what was open can only be told by its effects now.
    void attach(Hands* hands);
    // Once a frame after the packets and before the host: settles tickets and goes on with what takes
    // several steps (long walks, the Teleport menu, a repairer's dialog).
    void tick();

    [[nodiscard]] Started check(const Action& action) { return plan(action, false); }
    [[nodiscard]] Started start(const Action& action) { return plan(action, true); }
    [[nodiscard]] Polled poll(const Action& action) const;
    // True: nothing more happens and poll() says cancelled. False: the request is with the server already
    // (poll() goes on waiting), or it ends at its next step.
    bool cancel(const Action& action);
    // Ends every approach, repeat attack, walk and navigation begun here. What the player ordered since is
    // left alone, so a takeover never undoes the player's own click.
    // close_windows: nobody is at the keys. What the server holds open because of something done here (a list to pick
    // from, the refining window, a barter shop) is closed too, also when it comes a little later; but first an open
    // payment gets its answer. Otherwise all of it is the player's now.
    void stop_automation(bool close_windows);
    // Something may still have to be closed after that: tick() has to go on, and the player's input to be told.
    [[nodiscard]] bool leaving() const { return leaving_until_ >= 0; }
    [[nodiscard]] Price price_of(const Action& action) const;

    // A map change now would be one of ours (MapChanged.expected).
    [[nodiscard]] bool expects_map_change() const;
    // A navigation started here is under way: the player's GPS button did not start it.
    [[nodiscard]] bool navigating() const;

private:
    struct Track {
        std::string ticket, kind;
        Json args;
        Progress state = Progress::waiting;
        std::string reason;
        Json result;
        bool sent = true;      // the request that counts, not a walk or a talk towards it
        bool stopping = false; // cancel() came too late to end it at once: ends at the next step
        int phase = 0;
        double sent_at = 0; // of the last request
        std::uint64_t moves = 0, order = 0, requests = 0; // HeroNow::moves, OrderNow::serial and ::sent then
        unsigned bank = 0;                                // its answers then
        std::int64_t zeny = 0, sp = 0;                    // then
        std::uint32_t unit = 0, item = 0, companion = 0;
        int index = 0, amount = 0, skill = 0, stat = 0;
        std::int64_t before = 0, before_there = 0; // amounts, or a stat's value at the start and now
        // Walking.
        ro::GridPoint goal{}, seen{}, asked_from{}, piece_end{};
        double moved_at = 0;
        int shorter = 0;
        bool aligned = false; // asked the server to walk to where we think we are
        // Casting.
        bool out_of_reach = false;
        bool held = false;    // nothing went to the server yet: it would drop the request (free_at_)
        bool dropped = false; // a blow of ours after the request says that the server dropped it
        bool at_living = false;
        bool listed = false; // a making list was open before
        int asked_again = 0;
        double cast_ends = 0;
        // Picking up.
        double lay_there_at = 0;
        // Dialogs.
        std::uint64_t step = 0;
        std::string pages; // repair: what the NPC said since the last menu
        // Refining.
        unsigned lists = 0; // RefineNow::lists then
        int outcome = -1;   // of ZC_ACK_ITEMREFINING; -1: not told yet
        // Trades and cards: the request for the time whose answer ends the waiting (TimeNow::asked); 0: not yet.
        std::uint64_t time_asked = 0;
    };

    // Before sending; go: also send.
    Started plan(const Action& action, bool go);
    Started plan_move(const Action& action, bool go);
    Started plan_sitting(const Action& action, bool go);
    Started plan_attack(const Action& action, bool go);
    Started plan_stop_attack(bool go);
    Started plan_cast(const Action& action, bool go);
    Started plan_teleport(const Action& action, bool go);
    Started plan_pick_up(const Action& action, bool go);
    Started plan_item(const Action& action, bool go);
    Started plan_pick(const Action& action, bool go);
    Started plan_make(const Action& action, bool go);
    Started plan_navigate(const Action& action, bool go);
    Started plan_dialog(const Action& action, bool go);
    Started plan_room(const Action& action, bool go);
    Started plan_party(const Action& action, bool go);
    Started plan_shop(const Action& action, bool go);
    Started plan_buy(const Action& action, const ShopNow& shop, bool go);
    Started plan_sell(const Action& action, const ShopNow& shop, bool go);
    Started plan_barter(const Action& action, const ShopNow& shop, bool go);
    Started plan_repair(const Action& action, bool go);
    Started plan_refine(const Action& action, bool go);
    Started plan_refine_try(const Action& action, const RefineNow& now, const Item& item, bool go);
    Started plan_card(const Action& action, bool go);
    Started plan_storage(const Action& action, bool go);
    Started plan_bank(const Action& action, bool go);
    Started plan_points(const Action& action, bool go);
    Started plan_companion(const Action& action, bool go);

    // Empty: allowed.
    [[nodiscard]] std::string busy_refusal() const;
    [[nodiscard]] std::string held_refusal() const; // a window in which the server lets the body do nothing
    [[nodiscard]] std::string body_refusal(bool into_a_cast = false) const; // walk, hit, cast, pick up, talk
    [[nodiscard]] std::string item_refusal(const Items& where, const Json& args, const Item** found) const;
    [[nodiscard]] std::string npc_refusal(const std::string& key, std::optional<UnitNow>& npc) const;
    [[nodiscard]] bool window_open() const; // one that keeps the character from walking and talking
    [[nodiscard]] std::string cost_refusal(const ShopNow::Barter::Cost& cost, std::int64_t amount) const;

    Track& open(const Action& action);
    void finish(Track& track, Progress state, std::string reason = {}, Json result = {});
    // The new order takes the character: what walked, attacked or approached before is Superseded.
    void supersede(const Track& by);
    void took_order(Track& track);
    bool drop(Track& track);

    void on_event(Track& track, const GameEvent& event);
    void on_skill_event(Track& track, const GameEvent& event);
    void step(Track& track);
    [[nodiscard]] bool answer_is_past(Track& track);
    void step_move(Track& track);
    void step_attack(Track& track);
    void step_cast(Track& track);
    void step_teleport(Track& track);
    [[nodiscard]] bool menu_may_come(const Track& t) const; // asking for the teleport again is worth it
    void step_pick_up(Track& track);
    void step_navigate(Track& track);
    void step_dialog(Track& track);
    void step_room(Track& track);
    void on_party_event(Track& track, const GameEvent& event);
    void step_party(Track& track);
    void step_repair(Track& track);
    void step_refine(Track& track);
    void step_storage(Track& track);
    void step_points(Track& track);
    void send_piece(Track& track);
    void send_cast(Track& track);
    void close_left_menu();
    void leave_windows();
    void stop_leaving();
    [[nodiscard]] Json spent(const Track& track) const;
    [[nodiscard]] ro::GridPoint here() const;

    Hands* hands_ = nullptr;
    HeroNow hero_; // this frame's
    std::list<Track> tracks_;
    std::uint64_t own_order_ = 0, own_casts_ = 0;
    std::uint32_t own_target_ = 0; // the standing attack begun here
    double swung_ms_ = -1e9;       // our last blow, or the last order to strike
    double free_at_ = 0;           // until then the server drops a skill without a word (attack or cast motion)
    double menu_until_ = -1;       // a Teleport menu coming before this is ours to close
    // Windows that the server holds open. ours: opened because of something done here.
    struct Window {
        bool open = false, ours = false;
    };
    Window picking_, making_, refining_, bartering_;
    bool asked_ = false;        // the last to do something that can open one was us, not the player
    double leaving_until_ = -1; // stopped: ours are closed, also those that come before this
};

namespace actions { // shared by action_plans.cpp and action_runner.cpp

inline constexpr double menu_ms = 5000; // inference: this client's own patience with the Teleport menu
// A cast asked for while walking waits for the next cell (rathena unit.cpp unit_skilluse_id2, stepaction). A blow that
// ends the walk before that takes the cast with it, and nobody says so. While the menu is open the server drops another
// cast, so asking again costs nothing. inference: this often.
inline constexpr double menu_again_ms = 600;

[[nodiscard]] ro::GridPoint cell(int x, int y);
[[nodiscard]] std::int64_t amount_of(const Items& items, std::uint32_t item_id);
[[nodiscard]] int damaged_in(const Items& bag);
// The fee for this material; nothing: not one of those in the window.
[[nodiscard]] std::optional<std::int64_t> refine_fee(const RefineNow& now, std::uint32_t material);
[[nodiscard]] const ShopNow::Barter* barter_row(const ShopNow& shop, const Json& line);
inline constexpr std::uint32_t blacksmith_blessing = 6635; // rathena ITEMID_BLACKSMITH_BLESSING
// The character's body does one of these at a time.
[[nodiscard]] bool uses_body(const std::string& kind);
// Paid for, or paid out, with an answer that does not say what for.
[[nodiscard]] bool is_trade(const std::string& kind);
// A Fly Wing, Butterfly Wing or their beginners' kind.
[[nodiscard]] bool is_wing(std::uint32_t item_id);

struct Route { // of storage_* and cart_* items
    Hands::Move way;
    bool from_bag, from_storage, to_bag, to_storage;
    [[nodiscard]] bool uses_storage() const { return from_storage || to_storage; }
    [[nodiscard]] bool uses_cart() const { return !uses_storage() || (!from_bag && !to_bag); }
    [[nodiscard]] const Items& source(const Hands& hands) const;
    [[nodiscard]] const Items& destination(const Hands& hands) const;
};
[[nodiscard]] Route route_of(const std::string& kind);

} // namespace actions

} // namespace client::game_api
