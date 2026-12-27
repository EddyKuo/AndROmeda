#include "game_api/item_records.hpp"

#include "game_api/game_facts.hpp"
#include "game_api/item_fingerprint.hpp"

#include <utility>

namespace client::game_api {

namespace {
Json build(const ro::protocol::InventoryItem& item, const std::string& name, const ItemFacts* facts, Json ready_at,
           const std::string& fingerprint) {
    Json cards{Json::Array{}};
    for (const auto card : item.cards) {
        if (card) cards.push(card);
    }
    Json::Object out;
    // In the order of the keys, each put at the end: a full storage has a thousand of these.
    const auto put = [&out](const char* key, Json value) { out.emplace_hint(out.end(), key, std::move(value)); };
    put("amount", item.amount);
    // rathena sends 2 for a bound item, 1 for one that will bind when worn; and nothing about things that stack.
    put("bound", item.equipment ? Json(item.bind_on_equip == 2) : Json());
    put("cards", std::move(cards));
    put("category", item_category(int(item.type)));
    put("damaged", item.damaged);
    put("equipSlots", item.location);
    put("equipped", item.wear_state != 0);
    put("expiresAt", item.expire_time > 0 ? Json(item.expire_time) : Json()); // Unix seconds, as the server sends them
    put("favorite", item.favorite);
    put("fingerprint", fingerprint);
    put("grade", item.grade);
    put("identified", item.identified);
    put("index", item.index);
    put("itemId", item.item_id);
    put("name", !name.empty() ? Json(name) : facts && !facts->name.empty() ? Json(facts->name) : Json());
    put("options", item.option_count);
    put("readyAtMs", std::move(ready_at));
    put("refine", item.refine);
    put("slots", facts ? Json(facts->slots) : Json());
    put("unitWeight", facts ? Json(facts->weight) : Json());
    put("wearSlots", item.wear_state);
    return Json(std::move(out));
}
} // namespace

Json item_record(const ro::protocol::InventoryItem& item, const std::string& name, const ItemFacts* facts, Json ready_at) {
    return build(item, name, facts, std::move(ready_at), item_fingerprint(item));
}

Json ItemRecordCache::record(const ro::protocol::InventoryItem& item, const std::string& name, const ItemFacts* facts) {
    auto fingerprint = item_fingerprint(item);
    const auto old = records_.find(item.index);
    const bool same = old != records_.end() && old->second.fingerprint == fingerprint && old->second.amount == item.amount &&
                      old->second.wear_state == item.wear_state && old->second.location == item.location &&
                      old->second.favorite == item.favorite;
    auto record = same ? old->second.record : build(item, name, facts, 0, fingerprint);
    next_.insert_or_assign(next_.end(), item.index,
                           Entry{std::move(fingerprint), item.wear_state, item.location, item.amount, item.favorite, record});
    return record;
}

} // namespace client::game_api
