// game_api: what the packet handlers saw, for the plugin host (266 §14) and for settling tickets (261 §5).
// Online::feed points here while a plugin host runs and is null otherwise, so a client without plugins
// records nothing. Types that start with '_' are evidence for the action adapter only and never leave
// the client. Main thread only.
//
// Pushed by the handlers (feed_writer.hpp). Unit fields of the public types are unit keys, "self" or null;
// those of the evidence are raw unit IDs. Everything 266 §14 lists besides these comes from comparing two
// frames (change_tracker.hpp) or from the host.
//
//   MapChanged       {map}, every ZC_NPCACK_MAPMOVE, also on the same map; the reader adds expected
//   UnitSeen         {}, key; UnitLost {reason}, key
//   Death            {}, key or "self"; the reader adds by. UnitLost follows at once, but for a player only when
//                    the body leaves: until then it keeps its key and can be resurrected
//   DamageObserved   {source, target, amount, miss, critical, skillId, area}; area: a splash hit
//   CastStarted      {source, skillId, castMs, target | x, y}
//   CastEnded        {source, skillId, ok}; skillId null: not known; only casts with a cast time
//   SkillUsed        {source, skillId, target | x, y}; SkillFailed {.., reason}
//   StatusChanged    {id, on}; ItemUsed {itemId, ok, left}
//
//   _reposition      {map, x, y}: ZC_NPCACK_MAPMOVE
//   _move_ack        {fromX, fromY, x, y}: the server let us walk; _stopped {x, y}: it put us on a cell
//   _resurrected     {id}
//   _hit             {source, target, amount, miss, skillId}
//   _cast_started    {source, skillId, target, x, y, castMs}; _cast_stopped {source, skillId}
//   _skill_used      {source, skillId, target, ok, x?, y?}: also for each hit of a damaging skill
//   _skill_failed    {skillId, cause, btype, itemId}: ZC_ACK_TOUSESKILL, only ever about us
//   _teleport_barred {}: ZC_NOTIFY_MAPINFO type 0, the map lets nobody teleport
//   _skill_up        {skillId, level}; _stat_ack {id, ok, value}
//   _no_ammunition   {}: ZC_ACTION_FAILURE 0, for a skill it comes when the cast is over
//   _pickup_ack      {result, index, itemId, amount, unit}: also anything else that comes into the bag;
//                    unit is the floor item asked for last, 0 when none was
//   _item_use_ack    {index, itemId, ok, left}
//   _wear_ack        {index, ok, result}; _unwear_ack {index, ok}; _ammo_ack {index}
//   _identify_ack    {index, ok}
//   _make_ack        {itemId, ok}: ZC_ACK_REQMAKINGITEM; nothing comes for arrows
//   _refine_ack      {index, result, refine}: ZC_ACK_ITEMREFINING, 0 success, 1 broken, 2 downgraded, 3 nothing lost
//   _card_ack        {index, cardIndex, ok}: ZC_ACK_ITEMCOMPOSITION
//   _list_begin      {type}, _list_end {type}: 0 bag, 1 cart, 2 storage, 3 guild storage
//   _storage_open    {type}; _storage_closed {}
//   _bag, _cart, _storage {index, itemId, delta}: one slot changed (_bag: taken away)
//   _cart_refused    {result}: 0 too heavy, 1 too many kinds
//   _buy_result, _sell_result {code}: 0 done; buying 1 zeny, 2 weight, 3 too many kinds, 4 out of stock; also for a
//                    barter (11 failed, 13 out of stock, 14 goods missing) and for a refine that cannot be paid (1)
//   _pet_fed, _homun_fed {ok, itemId}
//   _room_refused    {result}: ZC_REFUSE_ENTER_ROOM, about the chat room asked for last
//   _party_made      {result}: ZC_ACK_MAKE_GROUP, 0 made, 1 the name is taken, 2 in a party already, 3 not here
//   _party_answer    {name, result}: ZC_PARTY_JOIN_REQ_ACK, 2 joined; no name when nobody of that name is online
//   _party_options   {exp}: ZC_REQ_GROUPINFO_CHANGE_V2, 0 each, 1 even, 2 cannot be shared evenly
#pragma once

#include "game_api/game_port.hpp"

#include <deque>
#include <utility>

namespace client::game_api {

class EventFeed {
public:
    void push(std::string type, std::string key, Json data, double at_ms) {
        if (events_.size() >= max_events) {
            events_.pop_front();
            ++first_;
        }
        events_.push_back({std::move(type), std::move(key), std::move(data), at_ms});
    }
    // Everything after cursor, moving the cursor on. missed: some were dropped before being read.
    [[nodiscard]] std::vector<GameEvent> read(std::uint64_t& cursor, bool* missed = nullptr) const {
        if (missed) *missed = cursor < first_;
        if (cursor < first_) cursor = first_;
        std::vector<GameEvent> out(events_.begin() + std::ptrdiff_t(cursor - first_), events_.end());
        cursor = first_ + events_.size();
        return out;
    }
    static constexpr std::size_t max_events = 4096;

private:
    std::deque<GameEvent> events_;
    std::uint64_t first_ = 0; // number of the oldest one kept
};

} // namespace client::game_api
