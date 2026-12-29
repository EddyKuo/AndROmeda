#include "game_api/feed_writer.hpp"

#include <utility>

namespace client::game_api {

namespace {
Json object(Json::Object members) { return Json(std::move(members)); }
} // namespace

Json FeedWriter::key(std::uint32_t id) const {
    if (id && id == self_) return "self";
    const auto* known = units_.key_of(id);
    return known ? Json(*known) : Json();
}

void FeedWriter::map_changed(const std::string& map, FeedCell at) {
    // ZC_NPCACK_MAPMOVE: whatever was in sight is gone, also when the map is the same one.
    units_.clear();
    floor_.clear();
    push("_reposition", object({{"map", map}, {"x", at.x}, {"y", at.y}}));
    push("MapChanged", object({{"map", map}}));
}
void FeedWriter::moved(FeedCell from, FeedCell to) {
    push("_move_ack", object({{"fromX", from.x}, {"fromY", from.y}, {"x", to.x}, {"y", to.y}}));
}
void FeedWriter::stopped(FeedCell at) { push("_stopped", object({{"x", at.x}, {"y", at.y}})); }

void FeedWriter::unit_seen(std::uint32_t id) {
    const bool fresh = !units_.key_of(id);
    const auto& key = units_.seen(id);
    if (fresh) push("UnitSeen", object({}), key);
}

void FeedWriter::unit_vanished(std::uint32_t id, int vanish_type, bool body_stays) {
    constexpr int died = 1, left = 2, teleported = 3;
    if (id == self_) {
        if (vanish_type == died) push("Death", object({}), "self");
        return;
    }
    const auto* known = units_.key_of(id);
    if (!known) return; // a body already reported, or never seen
    const auto key = *known;
    if (vanish_type == died) push("Death", object({}), key);
    if (vanish_type == died && body_stays) return;
    push("UnitLost",
         object({{"reason", vanish_type == died         ? "died"
                            : vanish_type == left       ? "left"
                            : vanish_type == teleported ? "teleported"
                                                        : "outOfSight"}}),
         key);
    units_.lost(id);
}

void FeedWriter::resurrected(std::uint32_t id) { push("_resurrected", object({{"id", id}})); }

void FeedWriter::hit(std::uint32_t source, std::uint32_t target, std::int64_t amount, bool miss, bool critical,
                     std::uint32_t skill, bool area, std::uint32_t caster) {
    push("_hit", object({{"source", source}, {"target", target}, {"amount", amount}, {"miss", miss}, {"skillId", skill}}));
    push("DamageObserved", object({{"source", key(caster ? caster : source)}, {"target", key(target)}, {"amount", amount}, {"miss", miss},
                                   {"critical", critical}, {"skillId", skill ? Json(skill) : Json()}, {"area", area}}));
}

void FeedWriter::status(std::uint32_t id, std::uint32_t efst, bool on) {
    if (id == self_) push("StatusChanged", object({{"id", efst}, {"on", on}}));
}

void FeedWriter::cast_started(std::uint32_t source, std::uint32_t skill, std::uint32_t target, FeedCell cell,
                              std::int64_t cast_ms) {
    push("_cast_started", object({{"source", source}, {"skillId", skill}, {"target", target}, {"x", cell.x}, {"y", cell.y},
                                  {"castMs", cast_ms}}));
    auto data = object({{"source", key(source)}, {"skillId", skill}, {"castMs", cast_ms}});
    if (target) data.set("target", key(target));
    else data.set("x", cell.x).set("y", cell.y);
    push("CastStarted", std::move(data));
}
void FeedWriter::cast_ended(std::uint32_t source, std::uint32_t skill, bool ok) {
    if (!ok) push("_cast_stopped", object({{"source", source}, {"skillId", skill}}));
    push("CastEnded", object({{"source", key(source)}, {"skillId", skill ? Json(skill) : Json()}, {"ok", ok}}));
}

void FeedWriter::skill_used(std::uint32_t source, std::uint32_t skill, std::uint32_t target, std::optional<FeedCell> cell,
                            bool ok) {
    auto raw = object({{"source", source}, {"skillId", skill}, {"target", target}, {"ok", ok}});
    auto data = object({{"source", key(source)}, {"skillId", skill}});
    if (cell) {
        raw.set("x", cell->x).set("y", cell->y);
        data.set("x", cell->x).set("y", cell->y);
    } else {
        data.set("target", key(target));
    }
    push("_skill_used", std::move(raw));
    if (ok) {
        push("SkillUsed", std::move(data));
    } else if (source == self_) {
        data.set("reason", "ServerRefused");
        push("SkillFailed", std::move(data));
    }
}

void FeedWriter::skill_refused(std::uint32_t skill, int cause, int btype, std::uint32_t item) {
    push("_skill_failed", object({{"skillId", skill}, {"cause", cause}, {"btype", btype}, {"itemId", item}}));
    push("SkillFailed", object({{"source", "self"}, {"skillId", skill}, {"target", Json()},
                                {"reason", skill_failure_reason(skill, cause, btype)}}));
}
void FeedWriter::skill_level(std::uint32_t skill, int level) {
    push("_skill_up", object({{"skillId", skill}, {"level", level}}));
}
void FeedWriter::teleport_barred() {
    push("_teleport_barred", object({}));
}
void FeedWriter::no_ammunition() {
    push("_no_ammunition", object({}));
}
void FeedWriter::stat_answer(std::uint32_t stat, bool ok, int value) {
    push("_stat_ack", object({{"id", stat}, {"ok", ok}, {"value", value}}));
}

void FeedWriter::pickup_answer(int result, int index, std::uint32_t item, int amount, std::uint32_t unit) {
    push("_pickup_ack",
         object({{"result", result}, {"index", index}, {"itemId", item}, {"amount", amount}, {"unit", unit}}));
}
void FeedWriter::item_used(int index, std::uint32_t item, bool ok, int left) {
    push("_item_use_ack", object({{"index", index}, {"itemId", item}, {"ok", ok}, {"left", left}}));
    // A refusal says nothing about the amount left (rathena clif_useitemack sends 0).
    push("ItemUsed", object({{"itemId", item}, {"ok", ok}, {"left", ok ? Json(left) : Json()}}));
}
void FeedWriter::wear_answer(int index, int result) {
    push("_wear_ack", object({{"index", index}, {"ok", result == 0}, {"result", result}}));
}
void FeedWriter::unwear_answer(int index, bool ok) { push("_unwear_ack", object({{"index", index}, {"ok", ok}})); }
void FeedWriter::ammo_answer(int index) { push("_ammo_ack", object({{"index", index}})); }
void FeedWriter::identify_answer(int index, bool ok) { push("_identify_ack", object({{"index", index}, {"ok", ok}})); }
void FeedWriter::make_answer(std::uint32_t item, bool ok) { push("_make_ack", object({{"itemId", item}, {"ok", ok}})); }
void FeedWriter::refine_answer(int index, int result, int refine) {
    push("_refine_ack", object({{"index", index}, {"result", result}, {"refine", refine}}));
}
void FeedWriter::card_answer(int index, int card_index, bool ok) {
    push("_card_ack", object({{"index", index}, {"cardIndex", card_index}, {"ok", ok}}));
}

void FeedWriter::list_begins(int type) {
    push("_list_begin", object({{"type", type}}));
    if (type == 2 || type == 3) push("_storage_open", object({{"type", type}}));
}
void FeedWriter::list_ends(int type) { push("_list_end", object({{"type", type}})); }

void FeedWriter::container_changed(const char* what, int index, std::uint32_t item, int delta) {
    push(what, object({{"index", index}, {"itemId", item}, {"delta", delta}}));
}
void FeedWriter::cart_refused(int result) { push("_cart_refused", object({{"result", result}})); }
void FeedWriter::storage_closed() { push("_storage_closed", object({})); }

void FeedWriter::buy_answer(int code) { push("_buy_result", object({{"code", code}})); }
void FeedWriter::sell_answer(int code) { push("_sell_result", object({{"code", code}})); }
void FeedWriter::pet_fed(bool ok, std::uint32_t food) { push("_pet_fed", object({{"ok", ok}, {"itemId", food}})); }
void FeedWriter::homunculus_fed(bool ok, std::uint32_t food) {
    push("_homun_fed", object({{"ok", ok}, {"itemId", food}}));
}

void FeedWriter::room_refused(int result) { push("_room_refused", object({{"result", result}})); }

void FeedWriter::party_made(int result) { push("_party_made", object({{"result", result}})); }
void FeedWriter::party_answer(const std::string& name, int result) {
    push("_party_answer", object({{"name", name}, {"result", result}}));
}
void FeedWriter::party_options(std::uint32_t exp) { push("_party_options", object({{"exp", exp}})); }

// The causes are rathena src/map/clif.hpp useskill_fail_cause.
std::string skill_failure_reason(std::uint32_t skill, int cause, int btype) {
    const char* code = "ServerRefused";
    switch (cause) {
    case 0: code = skill == 1 ? "NotLearned" : "ServerRefused"; break; // NV_BASIC: its level is too low
    case 1:
    case 27:
    case 30:
    case 88:
    case 94: code = "NotEnoughSp"; break;
    case 2: code = "NotEnoughHp"; break;
    case 100: code = "NotEnoughAp"; break;
    case 4: code = "Cooldown"; break;
    case 9: code = "Overweight"; break;
    case 5: code = "NotEnoughZeny"; break;
    case 3:
    case 7:
    case 8:
    case 12:
    case 13:
    case 14:
    case 71:
    case 84:
    case 90:
    case 91: code = "MissingItem"; break;
    case 6:
    case 72:
    case 78:
    case 95: code = "WrongWeapon"; break;
    case 11:
    case 35:
    case 36: code = "InvalidTarget"; break;
    default: break;
    }
    auto out = std::string(code) + ": cause " + std::to_string(cause);
    if (btype) out += " type " + std::to_string(btype);
    return out;
}

} // namespace client::game_api
