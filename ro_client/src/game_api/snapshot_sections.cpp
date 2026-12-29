#include "game_api/snapshot_internal.hpp"

#include "game_api/game_facts.hpp"
#include "game_api/item_records.hpp"
#include "ro/appearance.hpp"
#include "skills/status_icons.hpp"
#include "windows/quest_window.hpp"
#include "windows/status_window.hpp"
#include "windows/trait_panel.hpp"
#include "world/mob_elements.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <set>
#include <utility>

namespace client::game_api {

namespace {

using ro::protocol::InventoryItem;

Json text_or_null(const std::string& text) { return text.empty() ? Json() : Json(text); }
Json value_or_null(const std::optional<int>& value) { return value ? Json(*value) : Json(); }

Section keyed() {
    Section out;
    out.keyed = true;
    return out;
}

const InventoryItem* worn(const std::map<std::uint16_t, InventoryItem>& bag, std::uint32_t slot) {
    const auto it = std::ranges::find_if(bag, [&](const auto& entry) { return (entry.second.wear_state & slot) != 0; });
    return it == bag.end() ? nullptr : &it->second;
}

} // namespace

Section SnapshotReader::Impl::session() const {
    Section out;
    const auto* o = r.ctx_.online;
    const bool in_game = in_map();
    out.value.set("scene", o ? "map" : "login");
    out.value.set("connected", o && o->connected());
    out.value.set("ready", o && o->ready());
    out.value.set("map", in_game ? Json(map_name()) : Json());
    const char* window = nullptr;
    if (in_game) {
        if (r.ctx_.dialog && r.ctx_.dialog->place.visible) window = "npc_dialog";
        else if ((r.ctx_.shop && r.ctx_.shop->place.visible) || o->shops_inv.market() || o->shops_inv.barter()) window = "shop";
        else if (o->mail_refine.refine_state.open) window = "refine";
        else if (o->storage_open()) window = "storage";
        else if (o->trade.open) window = "trade";
        else if (o->window_data.pick_list.kind != ItemPick::Kind::none) window = "item_pick";
        else if (o->equip_misc.make.kind != MakeList::Kind::none) window = "make_list";
        else if (r.ctx_.other_window) window = "other";
    }
    out.value.set("blockingWindow", window ? Json(window) : Json());
    Json pick;
    if (const auto* list = in_game ? &o->window_data.pick_list : nullptr; list && list->kind != ItemPick::Kind::none) {
        Json::Array indexes;
        for (const auto& row : list->rows) indexes.emplace_back(int(row.index));
        pick.set("kind", pick_kind(list->kind)).set("indexes", Json(std::move(indexes)));
    }
    out.value.set("itemPick", pick);
    Json making;
    if (const auto* list = in_game ? &o->equip_misc.make : nullptr; list && list->kind != MakeList::Kind::none) {
        Json::Array items;
        for (const auto item : list->items) items.emplace_back(static_cast<long long>(item));
        making.set("kind", make_kind(list->kind)).set("items", Json(std::move(items)));
    }
    out.value.set("makeList", making); // with read.bag only (plugin_host_requests.cpp)
    out.value.set("hasCart", in_game ? Json(o->has_cart()) : Json());
    Json storage;
    if (in_game) {
        storage.set("open", o->storage_open());
        if (o->storage_open()) {
            const auto& name = o->storage_name();
            const auto count = o->storage_count();
            storage.set("kind", storage_kind(name)).set("name", text_or_null(name));
            storage.set("used", count.amount).set("max", count.max ? Json(count.max) : Json());
        }
    }
    out.value.set("storage", storage);
    Json room, rooms{Json::Array{}};
    if (in_game && o->room.id) {
        room.set("title", o->room.title).set("limit", o->room.limit).set("users", int(o->room.members.size()));
    }
    // Not with the units: the NPC that keeps a room may be hidden, and then only its sign comes.
    if (in_game) {
        for (const auto& [owner, sign] : o->room_signs) {
            if (!is_npc_id(owner)) continue;
            rooms.push(Json(Json::Object{{"id", sign.id},
                                         {"title", sign.title},
                                         {"users", sign.users},
                                         {"limit", sign.limit},
                                         {"locked", sign.type == 0},
                                         {"npc", key(owner)}}));
        }
    }
    out.value.set("room", room).set("rooms", rooms);
    return out;
}

Section SnapshotReader::Impl::self() const {
    using namespace ro::protocol;
    auto& o = online();
    const auto& sheet = o.sheet();
    const auto id = o.self();
    const auto value = [&](std::uint16_t param) {
        const auto it = sheet.params.find(param);
        return it == sheet.params.end() ? Json() : Json((long long)it->second);
    };
    Section out;
    auto& v = out.value;
    v.set("key", "self").set("name", sheet.name).set("sex", o.ticket().character.sex ? "male" : "female");
    v.set("jobId", sheet.job).set("jobName", job_name(sheet.job));
    v.set("baseLevel", value(sp_base_level)).set("jobLevel", value(sp_job_level));
    v.set("baseExp", value(sp_base_exp)).set("baseExpNext", value(sp_next_base_exp));
    v.set("jobExp", value(sp_job_exp)).set("jobExpNext", value(sp_next_job_exp));
    v.set("hp", (long long)o.hp()).set("maxHp", (long long)o.max_hp()).set("sp", value(sp_sp)).set("maxSp", value(sp_max_sp));
    v.set("ap", value(trait_panel::sp_ap)).set("maxAp", value(trait_panel::sp_max_ap));
    v.set("weight", value(sp_weight)).set("maxWeight", value(sp_max_weight)).set("zeny", value(sp_zeny));
    v.set("bank", o.world_info.bank_known ? Json((long long)o.world_info.bank_money) : Json()); // null: not told yet
    v.set("map", map_name());
    const auto* hero = r.ctx_.hero;
    v.set("x", hero ? Json(hero->cell.x) : Json()).set("y", hero ? Json(hero->cell.y) : Json());
    v.set("moving", hero ? Json(hero->walking()) : Json()).set("sitting", hero ? Json(hero->sitting) : Json());
    v.set("alive", !o.dead());
    const auto cast = o.casts.find(id);
    const bool casting = cast != o.casts.end();
    v.set("casting", casting).set("castSkill", casting ? Json(cast->second.skill) : Json());
    v.set("castEndsAtMs", casting ? Json(r.now_ms_ + cast->second.total_ms - cast->second.elapsed_ms) : Json());
    v.set("attackTarget", key(o.target()));
    const auto spirits = o.spirits.find(id);
    // Spheres, coins, charms or souls: a job only ever has one kind.
    const auto charms = o.charms.find(id);
    const int others = charms == o.charms.end() ? o.soul_energy : int(charms->second.count);
    v.set("spirits", spirits == o.spirits.end() ? others : int(spirits->second.count));
    v.set("mounts", mounts(o.self_state.option, o.all_riding(id)));
    constexpr std::uint32_t falcon = 0x10; // OPTION_FALCON; no mount: it keeps nobody from anything
    constexpr std::uint32_t warg = 0x100000; // OPTION_WUG: it runs beside us. Calling it again sends it away.
    v.set("falcon", (o.self_state.option & falcon) != 0).set("warg", (o.self_state.option & warg) != 0);
    // rathena takes a broken weapon off at once (skill_break_equip), so it is an empty hand and a broken one in the bag.
    if (o.bag_loading()) {
        v.set("weaponBroken", Json()).set("ammoItemId", Json());
    } else {
        const auto* weapon = worn(o.inventory(), equip::hand_r);
        const bool broken = weapon ? weapon->damaged : std::ranges::any_of(o.inventory(), [](const auto& entry) {
            return entry.second.damaged && entry.second.type == it_weapon;
        });
        const auto* ammunition = worn(o.inventory(), equip::ammo);
        v.set("weaponBroken", broken).set("ammoItemId", ammunition ? ammunition->item_id : 0U);
    }
    v.set("attackRange", o.attack_range());
    v.set("statusPoints", value(sp_status_point)).set("skillPoints", value(sp_skill_point));
    static constexpr std::array<const char*, 6> names{"str", "agi", "vit", "int", "dex", "luk"};
    Json stats;
    for (std::uint16_t i = 0; i < names.size(); ++i) {
        const auto bonus = sheet.bonus.find(std::uint16_t(sp_str + i));
        stats.set(names[i], Json(Json::Object{{"base", value(std::uint16_t(sp_str + i))},
                                              {"bonus", bonus == sheet.bonus.end() ? Json() : Json(bonus->second)},
                                              {"cost", value(std::uint16_t(sp_ustr + i))}}));
    }
    // The traits of a fourth job, once the server has told of them. They have points of their own.
    const bool traits = trait_panel::known(sheet);
    if (traits) {
        static constexpr std::array<const char*, 6> trait_names{"pow", "sta", "wis", "spl", "con", "crt"};
        for (std::uint16_t i = 0; i < trait_names.size(); ++i) {
            const auto id = std::uint16_t(trait_panel::sp_pow + i);
            const auto bonus = sheet.bonus.find(id);
            stats.set(trait_names[i], Json(Json::Object{{"base", value(id)},
                                                        {"bonus", bonus == sheet.bonus.end() ? Json() : Json(bonus->second)},
                                                        {"cost", value(std::uint16_t(trait_panel::sp_upow + i))}}));
        }
    }
    v.set("traitPoints", traits ? value(trait_panel::sp_trait_point) : Json());
    v.set("stats", stats);
    double ready = 0;
    for (const auto& active : o.cooldowns.active(r.now_ms_)) {
        if (active.kind == "global") ready = r.now_ms_ + active.left_ms;
    }
    v.set("globalReadyAtMs", ready);
    return out;
}

Section SnapshotReader::Impl::status() const {
    auto out = keyed();
    for (const auto& [id, active] : online().statuses) {
        const auto* icon = r.ctx_.db ? r.ctx_.db->status(id) : nullptr;
        const bool ends = active.ends_ms != status_icons::no_end;
        out.records[std::to_string(id)] = Json(Json::Object{
            {"id", id},
            {"name", text_or_null(icon && !icon->name.empty() ? icon->name : r.facts_.status_name(id))},
            {"endsAtMs", ends ? Json(active.ends_ms) : Json()},
            {"totalMs", ends ? Json(active.ends_ms - active.start_ms) : Json()}});
    }
    const auto& state = online().self_state;
    for (const auto id : state_statuses(state.body_state, state.health_state)) {
        out.records.try_emplace(std::to_string(id), Json(Json::Object{{"id", id},
                                                                      {"name", text_or_null(r.facts_.status_name(id))},
                                                                      {"endsAtMs", Json()},
                                                                      {"totalMs", Json()}}));
    }
    return out;
}

Section SnapshotReader::Impl::units() const {
    auto out = keyed();
    auto& o = online();
    // Also one that hides: it can still be after the monster.
    const bool others_here = std::ranges::any_of(o.actors(), [&](const auto& a) { return side(a.first) == AttackEvidence::Side::other; });
    for (const auto& [id, actor] : o.actors()) {
        const auto* key = r.units_.key_of(id);
        if (!key) continue; // a dead monster still falling: already lost
        const auto& info = actor.info;
        const std::string_view kind = unit_kind(info.kind, info.char_id, info.look.job);
        Json::Object v;
        v["kind"] = kind;
        const bool own = own_companion(id), member = party_member(id);
        // What the player does not see (hide, cloak, invisible, chase walk) is not told either: the server also
        // drops a skill at it without an answer.
        constexpr std::uint32_t out_of_view = 0x2 | 0x4 | 0x40 | 0x4000;
        if (!own && !member && (info.option & out_of_view)) continue;
        v["own"] = own;
        v["partyMember"] = member;
        v["classId"] = info.look.job;
        v["name"] = text_or_null(info.name);
        v["x"] = actor.motion.cell.x, v["y"] = actor.motion.cell.y;
        const bool walking = actor.motion.walking();
        v["toX"] = walking ? Json(actor.motion.path.back().x) : Json();
        v["toY"] = walking ? Json(actor.motion.path.back().y) : Json();
        if (kind == "player") v["sitting"] = actor.motion.sitting;
        // The server tells a monster's HP once it is hurt, a party member's always, nobody else's ever.
        std::int64_t hp = info.hp, max_hp = info.max_hp;
        if (member) {
            const auto& mate = o.party.members.at(id);
            hp = mate.hp, max_hp = mate.max_hp;
        }
        const bool hp_known = max_hp > 0 && hp >= 0;
        v["hp"] = hp_known ? Json((long long)hp) : Json();
        v["maxHp"] = hp_known ? Json((long long)max_hp) : Json();
        // Anything but a player loses its key as it dies; a monster's last HP comes a moment before that.
        v["alive"] = !r.dead_.contains(id) && !(kind == "monster" && hp_known && hp == 0);
        const auto cast = o.casts.find(id);
        const bool casting = cast != o.casts.end();
        v["casting"] = casting;
        if (casting) {
            v["castSkill"] = cast->second.skill;
            v["castEndsAtMs"] = r.now_ms_ + cast->second.total_ms - cast->second.elapsed_ms;
            if (const auto aim = r.aims_.find(id); aim != r.aims_.end()) {
                if (aim->second.target) v["castTarget"] = this->key(aim->second.target);
                else v["castX"] = aim->second.x, v["castY"] = aim->second.y;
            }
        }
        if (kind == "monster") {
            const auto* facts = r.facts_.monster(info.look.job);
            const auto known = r.ctx_.mob_elements ? r.ctx_.mob_elements->find(info.look.job) : std::nullopt;
            const int element = known ? known->element : facts ? facts->element : -1;
            v["element"] = element_name(element_now(element, info.body_state));
            v["race"] = facts ? race_name(facts->race) : Json();
            v["size"] = facts ? size_name(facts->size) : Json();
            v["level"] = info.level ? Json(info.level) : facts ? Json(facts->level) : Json();
            v["boss"] = info.is_boss != 0;
            const auto flag = [](const std::optional<bool>& known_flag) { return known_flag ? Json(*known_flag) : Json(); };
            v["attackingUs"] = flag(r.evidence_.attacking_us(*key, r.now_ms_));
            v["engagedByOthers"] = flag(r.evidence_.engaged_by_others(*key, hp_known && hp < max_hp, others_here, r.now_ms_));
        } else {
            v["level"] = info.level ? Json(info.level) : Json();
        }
        std::set<std::uint32_t> on;
        if (const auto held = o.unit_statuses.find(id); held != o.unit_statuses.end()) on = held->second;
        for (const auto status : state_statuses(info.body_state, info.health_state)) on.insert(status);
        Json statuses{Json::Array{}};
        for (const auto status : on) statuses.push(status);
        v["statuses"] = statuses;
        out.records.emplace(*key, Json(std::move(v)));
    }
    return out;
}

Section SnapshotReader::Impl::ground_items() const {
    auto out = keyed();
    for (const auto& [id, item] : online().items()) {
        const auto* key = r.floor_.key_of(id);
        if (!key) continue;
        const auto* facts = r.facts_.item(item.info.item_id);
        const auto whose = r.drops_.ours(id);
        out.records.emplace(*key, Json(Json::Object{
            {"itemId", item.info.item_id},
            {"name", text_or_null(item_name(item.info.item_id))},
            {"x", item.info.at.x},
            {"y", item.info.at.y},
            {"amount", item.info.amount},
            {"category", item_category(facts)},
            {"unitWeight", facts ? Json(facts->weight) : Json()},
            // The packet names no owner: a refusal tells, or who fought the monster that died there.
            {"ours", online().refused.contains(id) ? Json(false) : whose ? Json(*whose) : Json()}}));
    }
    return out;
}

Section SnapshotReader::Impl::hazards() const {
    auto out = keyed();
    auto& o = online();
    for (const auto& [id, unit] : o.skill_units) {
        const auto skill = r.facts_.unit_skill(unit.type);
        Json hostile;
        switch (side(unit.creator)) {
        case AttackEvidence::Side::us: hostile = Json(false); break;
        case AttackEvidence::Side::other: hostile = Json(o.click_attacks_player(unit.creator, false)); break;
        case AttackEvidence::Side::unknown:
            if (monster(unit.creator)) hostile = Json(true);
            break;
        }
        out.records.emplace(std::to_string(id), Json(Json::Object{{"skillId", skill ? Json(*skill) : Json()},
                                                                  {"unitType", unit.type},
                                                                  {"x", unit.at.x},
                                                                  {"y", unit.at.y},
                                                                  {"owner", key(unit.creator)},
                                                                  {"hostile", hostile}}));
    }
    return out;
}

Section SnapshotReader::Impl::items(const std::map<std::uint16_t, InventoryItem>& list, ItemRecordCache& cache) const {
    auto out = keyed();
    const auto& cooldowns = online().cooldowns;
    std::map<std::uint32_t, double> by_item;
    std::map<std::string, double> by_status;
    for (const auto& active : cooldowns.active(r.now_ms_)) {
        if (active.kind == "item") by_item[active.id] = r.now_ms_ + active.left_ms;
        else if (active.kind == "status") by_status[active.status] = r.now_ms_ + active.left_ms;
    }
    const auto ready_at = [&](std::uint32_t item) {
        if (const auto it = by_item.find(item); it != by_item.end()) return it->second;
        if (const auto* delay = by_status.empty() ? nullptr : cooldowns.item_delay(item); delay && !delay->status.empty()) {
            if (const auto it = by_status.find(delay->status); it != by_status.end()) return it->second;
        }
        return 0.0;
    };
    cache.begin();
    for (const auto& [index, item] : list) {
        auto record = cache.record(item, item_name(item.item_id), r.facts_.item(item.item_id));
        if (const double at = ready_at(item.item_id); at > 0) record.set("readyAtMs", at); // copies: the cache keeps 0
        out.records.emplace(std::to_string(index), std::move(record));
    }
    cache.end();
    return out;
}

Section SnapshotReader::Impl::skills() const {
    auto out = keyed();
    std::map<std::uint32_t, double> cooling;
    for (const auto& active : online().cooldowns.active(r.now_ms_)) {
        if (active.kind == "skill") cooling[active.id] = r.now_ms_ + active.left_ms;
    }
    for (const auto& [id, skill] : online().skills()) {
        const auto* shown = r.ctx_.db ? r.ctx_.db->skill(id) : nullptr;
        const auto* facts = r.facts_.skill(id);
        const auto cast = r.cast_ms_.find(id);
        const auto wait = cooling.find(id);
        const std::string name = shown && !shown->name.empty() ? shown->name : facts ? facts->name : std::string{};
        const std::string aegis = !skill.name.empty() ? skill.name : shown ? shown->aegis : facts ? facts->aegis : std::string{};
        const int max_level = shown && shown->max_level ? int(shown->max_level) : facts ? facts->max_level : 0;
        out.records.emplace(std::to_string(id), Json(Json::Object{
            {"skillId", id},
            {"aegis", text_or_null(aegis)},
            {"name", text_or_null(name)},
            {"level", skill.level},
            {"maxLevel", max_level ? Json(max_level) : Json()},
            {"target", skill_target(skill.target, facts)},
            {"spCost", skill.sp},
            {"hpCost", facts ? value_or_null(SkillFacts::at(facts->hp_cost, skill.level)) : Json()},
            {"apCost", facts ? value_or_null(SkillFacts::at(facts->ap_cost, skill.level)) : Json()},
            {"rangeCells", skill.range},
            {"splashCells", facts ? value_or_null(SkillFacts::at(facts->splash, skill.level)) : Json()},
            {"castMs", cast == r.cast_ms_.end() ? Json() : Json((long long)cast->second)},
            {"readyAtMs", wait == cooling.end() ? 0.0 : wait->second},
            {"upgradable", skill.upgradable}}));
    }
    return out;
}

Section SnapshotReader::Impl::party() const {
    auto out = keyed();
    auto& o = online();
    if (!o.party.joined()) return out;
    const auto here = map_name();
    for (const auto& [account, member] : o.party.members) {
        const bool self = account == o.self();
        const auto map = self ? here : plain_map(member.info.map);
        Json x, y;
        const auto actor = o.actors().find(account);
        if (self) {
            if (r.ctx_.hero) x = r.ctx_.hero->cell.x, y = r.ctx_.hero->cell.y;
        } else if (actor != o.actors().end()) {
            x = actor->second.motion.cell.x, y = actor->second.motion.cell.y;
        } else if (const auto spot = o.party_spots.find(account); spot != o.party_spots.end() && map == here && member.info.online) {
            x = spot->second.first, y = spot->second.second;
        }
        const std::int64_t hp = self ? o.hp() : member.hp, max_hp = self ? o.max_hp() : member.max_hp;
        const auto character = member.info.char_id ? member.info.char_id : self ? o.ticket().character.char_id : 0;
        if (!character) continue;
        out.records.emplace(std::to_string(character), Json(Json::Object{
            {"name", member.info.name},
            {"jobId", member.info.job},
            {"level", member.info.level ? Json(member.info.level) : Json()},
            {"map", text_or_null(map)},
            {"x", x},
            {"y", y},
            {"hp", max_hp > 0 ? Json((long long)hp) : Json()},
            {"maxHp", max_hp > 0 ? Json((long long)max_hp) : Json()},
            {"online", member.info.online},
            {"leader", member.info.leader},
            {"alive", self ? !o.dead() : !member.dead && !r.dead_.contains(account)},
            {"unitKey", key(account)},
            {"self", self}}));
    }
    return out;
}

// What is not about one member, and whether somebody asks us to join. ZC_PARTY_JOIN_REQ names only the party.
Section SnapshotReader::Impl::party_info() const {
    Section out;
    auto& o = online();
    const auto& options = o.social.party_options;
    Json exp, items, invitation;
    if (o.party.joined() && options.known) {
        exp = options.exp == 1 ? "even" : "each";
        items = options.pickup && options.division ? "even" : "each";
    }
    if (o.party_invite) invitation = Json(Json::Object{{"party", o.party_invite->party_name}, {"from", Json()}});
    out.value.set("name", text_or_null(o.party.name)).set("exp", exp).set("items", items).set("invitation", invitation);
    return out;
}

Section SnapshotReader::Impl::companions() const {
    Section out;
    auto& o = online();
    const auto food = [](const std::optional<std::uint32_t>& item) { return item ? Json(*item) : Json(); };
    const auto mode = [&](CompanionData::Who who) {
        return o.companions.mode[who] == CompanionData::Mode::follow ? "follow" : "standby";
    };
    Json pet, homunculus, mercenary;
    if (const auto& p = o.window_data.pet; p.known) {
        pet = Json(Json::Object{{"name", p.name}, {"hunger", p.hunger}, {"intimacy", p.intimacy},
                                {"foodItemId", food(r.facts_.pet_food(p.job))}});
    }
    if (const auto& h = o.window_data.homun; h.known) {
        constexpr std::uint8_t resting = 0x2, alive = 0x4;
        const auto body = o.actors().find(h.gid);
        homunculus = Json(Json::Object{
            {"key", key(h.gid)}, {"name", h.name}, {"hunger", h.hunger}, {"hp", h.hp}, {"maxHp", h.max_hp},
            {"sp", h.sp}, {"maxSp", h.max_sp}, {"alive", (h.flags & alive) != 0}, {"vaporized", (h.flags & resting) != 0},
            {"mode", mode(CompanionData::homun)},
            // Its class is only told by its body.
            {"foodItemId", body == o.actors().end() ? Json() : food(r.facts_.homunculus_food(body->second.info.look.job))}});
    }
    if (const auto& m = o.window_data.merc; m.known) {
        mercenary = Json(Json::Object{{"key", key(m.gid)}, {"name", m.name}, {"hp", m.hp}, {"maxHp", m.max_hp},
                                      {"mode", mode(CompanionData::merc)}});
    }
    out.value.set("pet", pet).set("homunculus", homunculus).set("mercenary", mercenary);
    return out;
}

Section SnapshotReader::Impl::quests() const {
    auto out = keyed();
    for (const auto& [id, quest] : online().window_data.quests) {
        const auto* info = r.ctx_.quests ? r.ctx_.quests->find(id) : nullptr;
        Json objectives{Json::Array{}};
        bool done = true;
        for (const auto& goal : quest.objectives) {
            done = done && goal.count >= goal.total;
            // The server only counts kills. Items to bring are in the quest's text and known to its NPC alone.
            objectives.push(Json(Json::Object{{"monsterId", goal.mob_id ? Json(goal.mob_id) : Json()},
                                              {"itemId", Json()},
                                              {"name", text_or_null(goal.mob_name)},
                                              {"count", goal.count},
                                              {"need", goal.total}}));
        }
        out.records.emplace(std::to_string(id), Json(Json::Object{{"title", info ? text_or_null(info->title) : Json()},
                                                                  {"complete", quest.objectives.empty() ? Json() : Json(done)},
                                                                  {"endsAt", quest.end ? Json(quest.end) : Json()},
                                                                  {"objectives", objectives}}));
    }
    return out;
}

// The way over the other maps is measured once for each leg, for it reads their .gat; the one on this map again after a
// piece of it, and at once when a wing has taken the hero elsewhere on it.
std::optional<Navigator::Walk> SnapshotReader::Impl::cells_on_foot(const Navigator& navi) const {
    constexpr std::uint32_t piece = 14;
    if (!r.ctx_.world_info || !in_map() || !r.ctx_.hero) return std::nullopt;
    auto& known = r.nav_cells_;
    const auto hero = r.ctx_.hero->cell;
    const auto off = [](std::uint32_t a, std::uint32_t b) { return a > b ? a - b : b - a; };
    const bool same =
        known.known && known.version == navi.version && known.leg == navi.current() && known.map == map_name();
    if (!same || off(hero.x, known.at.x) > piece || off(hero.y, known.at.y) > piece) {
        const auto walk = navi.cells_left(*r.ctx_.world_info, hero, same);
        if (!walk) return std::nullopt;
        const int beyond = same ? known.all_cells - known.leg_cells : walk->all - walk->leg;
        known = {true, walk->leg, walk->leg + beyond, navi.version, navi.current(), map_name(), hero};
    }
    return Navigator::Walk{known.leg_cells, known.all_cells};
}

Section SnapshotReader::Impl::nav() const {
    Section out;
    const auto* gps = r.ctx_.gps;
    const auto* navi = r.ctx_.navigator;
    const bool route = navi && navi->active();
    out.value.set("active", gps ? Json(gps->active()) : Json());
    out.value.set("phase", gps ? Json(Gps::phase_name(gps->phase())) : Json());
    out.value.set("status", gps ? text_or_null(gps->status()) : Json());
    out.value.set("map", route ? Json(plain_map(navi->target_map())) : Json());
    out.value.set("x", route && navi->target_x() > 0 ? Json(navi->target_x()) : Json());
    out.value.set("y", route && navi->target_y() > 0 ? Json(navi->target_y()) : Json());
    out.value.set("legs", route ? int(navi->steps().size()) : 0);
    out.value.set("leg", route && navi->current() >= 0 ? Json(navi->current()) : Json());
    const auto cells = route && gps && gps->active() ? cells_on_foot(*navi) : std::nullopt;
    out.value.set("cells", cells ? Json(cells->all) : Json());
    out.value.set("legCells", cells ? Json(cells->leg) : Json());
    out.value.set("message", gps ? text_or_null(gps->last_message()) : Json());
    return out;
}

Section SnapshotReader::Impl::dialog() const {
    Section out;
    const auto& view = r.dialog_.view();
    out.value.set("open", view.open).set("npc", key(view.npc)).set("step", (unsigned long long)r.dialog_.step());
    const auto actor = online().actors().find(view.npc);
    out.value.set("npcName", view.open && actor != online().actors().end() ? text_or_null(actor->second.info.name) : Json());
    out.value.set("kind", text_or_null(view.kind)).set("text", view.text);
    Json options{Json::Array{}};
    for (const auto& option : view.options) options.push(option);
    out.value.set("options", options);
    // What the script says does not change with twRO's wording, so a script knows a page by it.
    const auto* sent = r.ctx_.server_page;
    const bool same = view.open && sent && sent->npc == view.npc;
    Json server_options{Json::Array{}};
    if (same && view.kind == "menu") {
        for (const auto& option : sent->options) server_options.push(option);
    }
    out.value.set("serverText", same ? sent->text : std::string{}).set("serverOptions", server_options);
    return out;
}

Section SnapshotReader::Impl::shop() const {
    Section out;
    const auto& view = r.shop_.view();
    Json rows{Json::Array{}}, sell_rows{Json::Array{}};
    for (const auto& row : view.rows) {
        if (view.mode == "sell") {
            sell_rows.push(Json(Json::Object{{"index", row.index}, {"itemId", row.item_id}, {"price", (long long)row.price}}));
        } else {
            const auto* facts = r.facts_.item(row.item_id);
            Json out_row(Json::Object{{"itemId", row.item_id}, {"name", text_or_null(item_name(row.item_id))},
                                      {"price", (long long)row.price}, {"stock", row.stocked ? Json(row.amount) : Json()},
                                      {"unitWeight", facts ? Json(facts->weight) : row.weight ? Json(row.weight) : Json()}});
            if (view.mode == "barter") {
                Json cost{Json::Array{}};
                for (const auto& one : row.cost) {
                    cost.push(Json(Json::Object{{"itemId", one.item_id}, {"name", text_or_null(item_name(one.item_id))},
                                                {"amount", (long long)one.amount}, {"refine", one.refine}}));
                }
                out_row.set("row", row.number).set("refine", row.refine).set("cost", std::move(cost));
            }
            rows.push(std::move(out_row));
        }
    }
    out.value.set("open", view.open).set("shopKey", text_or_null(r.shop_.key()));
    out.value.set("revision", (unsigned long long)r.shop_.revision()).set("mode", text_or_null(view.mode));
    out.value.set("rows", rows).set("sellRows", sell_rows);
    return out;
}

// The window of a smith. What a failure does to the thing is nowhere in what the server sends.
Section SnapshotReader::Impl::refine() const {
    Section out;
    const auto& data = online().mail_refine;
    const auto& state = data.refine_state;
    // A thing that broke has left the bag, and no list comes for it.
    const auto item = state.index ? online().inventory().find(*state.index) : online().inventory().end();
    const bool there = state.open && item != online().inventory().end();
    Json materials{Json::Array{}};
    for (const auto& one : there ? state.materials : std::vector<RefineMaterial>{}) {
        materials.push(Json(Json::Object{{"itemId", one.item_id}, {"name", text_or_null(item_name(one.item_id))},
                                         {"chance", int(one.chance)}, {"zeny", one.zeny}}));
    }
    out.value.set("open", state.open).set("revision", data.refine_lists);
    out.value.set("index", there ? Json(int(*state.index)) : Json()).set("itemId", there ? Json(item->second.item_id) : Json());
    out.value.set("cannotRefine", state.cannot_refine).set("materials", std::move(materials));
    out.value.set("blessing", there ? int(state.blessing) : 0);
    return out;
}

} // namespace client::game_api
