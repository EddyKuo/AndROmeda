// game_api: how the packet handlers write into the feed (event_feed.hpp lists the types). A handler does
// `if (feed) tap().died(id);` and nothing else, so a client without a plugin host only tests a pointer.
// Unit and item keys are given out and taken back here, in the handler, not once a frame: a unit that
// leaves and comes back between two frames must get a new key. Pure logic, no GL or SDL.
#pragma once

#include "game_api/event_feed.hpp"
#include "game_api/unit_keys.hpp"

#include <cstdint>
#include <optional>
#include <string>

namespace client::game_api {

struct FeedCell {
    int x = 0, y = 0;
};

class FeedWriter {
public:
    FeedWriter(EventFeed& feed, UnitKeys& units, UnitKeys& floor, std::uint32_t self, double now_ms)
        : feed_(feed), units_(units), floor_(floor), self_(self), now_(now_ms) {}

    // --- session
    void map_changed(const std::string& map, FeedCell at); // also a warp on the same map
    void moved(FeedCell from, FeedCell to);                // the server let the character walk
    void stopped(FeedCell at);                             // the server put the character on a cell
    // --- units
    void unit_seen(std::uint32_t id);
    // vanish_type: ZC_NOTIFY_VANISH (rathena clr_type: 0 out of sight, 1 died, 2 left the game, 3 teleported).
    // body_stays: a player's body lies where it fell and can be resurrected, so it keeps its key until it leaves.
    void unit_vanished(std::uint32_t id, int vanish_type, bool body_stays = false);
    void resurrected(std::uint32_t id);
    // caster: who put down the ground unit that hit, when source is one (the server names the unit, rathena
    // skill_attack dsrc). The plugin and the evidence of whose monster it is get the caster.
    void hit(std::uint32_t source, std::uint32_t target, std::int64_t amount, bool miss, bool critical, std::uint32_t skill,
             bool area, std::uint32_t caster = 0);
    void status(std::uint32_t id, std::uint32_t efst, bool on);
    // --- skills
    void cast_started(std::uint32_t source, std::uint32_t skill, std::uint32_t target, FeedCell cell, std::int64_t cast_ms);
    void cast_ended(std::uint32_t source, std::uint32_t skill, bool ok); // skill 0: not known
    void skill_used(std::uint32_t source, std::uint32_t skill, std::uint32_t target, std::optional<FeedCell> cell, bool ok);
    void skill_refused(std::uint32_t skill, int cause, int btype, std::uint32_t item);
    void skill_level(std::uint32_t skill, int level);
    void teleport_barred();
    void no_ammunition();
    void stat_answer(std::uint32_t stat, bool ok, int value);
    // --- items
    void item_seen(std::uint32_t id) { floor_.seen(id); }
    void item_gone(std::uint32_t id) { floor_.lost(id); }
    // index: bag slot. unit: the floor item asked for last; it is only a guess for a refusal.
    void pickup_answer(int result, int index, std::uint32_t item, int amount, std::uint32_t unit);
    void item_used(int index, std::uint32_t item, bool ok, int left);
    void wear_answer(int index, int result);
    void unwear_answer(int index, bool ok);
    void ammo_answer(int index);
    void identify_answer(int index, bool ok);
    void make_answer(std::uint32_t item, bool ok);
    void refine_answer(int index, int result, int refine);
    void card_answer(int index, int card_index, bool ok);
    void list_begins(int type); // 0 bag, 1 cart, 2 storage, 3 guild storage
    void list_ends(int type);
    // --- cart and storage: what = "_cart", "_storage"
    void container_changed(const char* what, int index, std::uint32_t item, int delta);
    void cart_refused(int result);
    void storage_closed();
    // --- shop, companions
    void buy_answer(int code);
    void sell_answer(int code);
    void pet_fed(bool ok, std::uint32_t food);
    void homunculus_fed(bool ok, std::uint32_t food);
    // --- chat rooms
    void room_refused(int result);
    // --- party
    void party_made(int result);
    void party_answer(const std::string& name, int result);
    void party_options(std::uint32_t exp);

    // "self", a unit's key, or null for a unit that is not in sight.
    [[nodiscard]] Json key(std::uint32_t id) const;

private:
    void push(const char* type, Json data, std::string key = {}) {
        feed_.push(type, std::move(key), std::move(data), now_);
    }
    EventFeed& feed_;
    UnitKeys& units_;
    UnitKeys& floor_;
    std::uint32_t self_;
    double now_;
};

// ZC_ACK_TOUSESKILL -> SkillFailed.reason (266 §15 codes, with ": cause N").
[[nodiscard]] std::string skill_failure_reason(std::uint32_t skill, int cause, int btype);

} // namespace client::game_api
