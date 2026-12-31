#include "game_api/action_args.hpp"
#include "game_api/action_runner.hpp"
#include "game_api/item_fingerprint.hpp"
#include "game_api/item_rules.hpp"
#include "skills/skill_reach.hpp"

#include <algorithm>
#include <map>

namespace client::game_api {

using namespace actions;

namespace {

constexpr std::uint16_t nv_basic = 1, al_teleport = 26, all_resurrection = 54, am_rest = 244; // rathena skill_db
// The two skills the server takes while another one is being cast (rathena clif_parse_skill_toid, unit_skilluse_id2).
constexpr std::uint16_t sa_castcancel = 275, so_spellfist = 2445;
constexpr int talk_cells = 15; // rathena npc_checknear: AREA_SIZE (14) + 1
constexpr std::uint16_t su_basic = 5018; // rathena skill_db
constexpr int party_basic = 7;           // rathena clif_parse_CreateParty2; a Summoner needs level 1 of its own skill

Started refuse(std::string reason) { return {Verdict::refused, std::move(reason)}; }
Started no_op() { return {Verdict::no_op, {}}; }
Started dispatched() { return {Verdict::dispatched, {}}; }
Started done() { return {Verdict::done, {}}; }

std::uint16_t stat_id(const std::string& name) { // rathena map.hpp enum _sp
    static const std::map<std::string, std::uint16_t> ids{{"str", 13},  {"agi", 14},  {"vit", 15},  {"int", 16},
                                                          {"dex", 17},  {"luk", 18},  {"pow", 219}, {"sta", 220},
                                                          {"wis", 221}, {"spl", 222}, {"con", 223}, {"crt", 224}};
    const auto found = ids.find(name);
    return found == ids.end() ? std::uint16_t(0) : found->second;
}

} // namespace

std::string ActionRunner::busy_refusal() const {
    if (navigating() || hands_->navigation().active) return "Busy: navigating";
    for (const auto& t : tracks_) {
        if (t.state == Progress::waiting && (t.kind == "repair" || t.kind == "teleport")) return "Busy: " + t.kind;
    }
    return {};
}

// rathena pc_cant_act2: state.refineui_open, state.barter_open. The server drops whatever is asked for meanwhile.
std::string ActionRunner::held_refusal() const {
    if (hands_->refine().open) return "Busy: the refining window is open";
    return hands_->shop().mode == "barter" ? "Busy: a barter shop is open" : std::string{};
}

std::string ActionRunner::body_refusal(bool into_a_cast) const {
    if (hero_.dead) return "Dead";
    if (hero_.sitting) return "Sitting";
    if (hero_.casting && !into_a_cast) return "Casting";
    if (hero_.room) return "Busy: in a chat room"; // rathena pc_cant_act
    if (auto held = held_refusal(); !held.empty()) return held;
    if (auto busy = busy_refusal(); !busy.empty()) return busy;
    // An approach is Online's until it is done (263 §7.1): a second order would silently replace it.
    for (const auto& t : tracks_) {
        if (t.state != Progress::waiting) continue;
        const bool server_walks = t.kind == "cast_unit" && t.phase == 0 && t.out_of_reach && hero_.walking;
        if (!t.sent || server_walks) return "Busy: approaching";
    }
    return {};
}

std::string ActionRunner::item_refusal(const Items& where, const Json& args, const Item** found) const {
    const auto it = where.find(std::uint16_t(integer(args, "index")));
    if (it == where.end() || it->second.item_id != std::uint32_t(integer(args, "itemId")) ||
        item_fingerprint(it->second) != text(args, "fingerprint")) {
        return "StaleFingerprint";
    }
    if (integer(args, "amount", 1) > it->second.amount) {
        return "StaleFingerprint: only " + std::to_string(it->second.amount) + " left";
    }
    *found = &it->second;
    return {};
}

std::string ActionRunner::npc_refusal(const std::string& key, std::optional<UnitNow>& npc) const {
    if (auto why = body_refusal(); !why.empty()) return why;
    npc = hands_->unit(key);
    if (!npc) return "TargetLost";
    if (npc->kind != UnitNow::Kind::npc) return "InvalidTarget: not an NPC";
    if (window_open()) return "Busy: a dialog is open";
    if (skill_reach::distance(here(), cell(npc->x, npc->y)) > talk_cells) return "OutOfRange";
    return {};
}

bool ActionRunner::window_open() const {
    return hands_->dialog().open || hands_->shop().open || hands_->storage().open || hands_->refine().open;
}

Started ActionRunner::plan(const Action& action, bool go) {
    if (auto error = args_error(action.kind, action.args); !error.empty()) return refuse(std::move(error));
    if (!hands_) return refuse("NotReady: not in the game");
    hero_ = hands_->hero();
    if (!hero_.ready) return refuse("NotReady");
    const auto& kind = action.kind;
    const bool only_ends = kind == "stop_attack" || kind == "cancel_navigation" || kind == "shop_close" ||
                           kind == "storage_close" || kind == "pick_cancel" || kind == "make_cancel" ||
                           kind == "refine_close";
    if (hero_.manual && !only_ends) return refuse("ManualInput");
    if (kind == "move_to") return plan_move(action, go);
    if (kind == "set_sitting") return plan_sitting(action, go);
    if (kind == "attack") return plan_attack(action, go);
    if (kind == "stop_attack") return plan_stop_attack(go);
    if (kind == "cast_unit" || kind == "cast_ground") return plan_cast(action, go);
    if (kind == "teleport") return plan_teleport(action, go);
    if (kind == "pick_up") return plan_pick_up(action, go);
    if (kind == "use_item" || kind == "equip" || kind == "equip_ammo" || kind == "unequip" || kind == "dismount") {
        return plan_item(action, go);
    }
    if (kind == "identify" || kind == "pick_cancel") return plan_pick(action, go);
    if (kind == "make" || kind == "make_cancel") return plan_make(action, go);
    if (kind == "respawn") {
        if (!hero_.dead) return refuse("NotReady: not dead");
        if (!go) return dispatched();
        (void)open(action);
        hands_->respawn();
        return dispatched();
    }
    if (kind == "navigate") return plan_navigate(action, go);
    if (kind == "cancel_navigation") {
        if (!hands_->navigation().active) return no_op();
        if (!go) return done();
        hands_->stop_navigation();
        for (auto& t : tracks_) {
            if (t.kind == "navigate") finish(t, Progress::cancelled, "Superseded", spent(t));
        }
        return done();
    }
    if (kind.starts_with("dialog_")) return plan_dialog(action, go);
    if (kind.starts_with("room_")) return plan_room(action, go);
    if (kind.starts_with("party_")) return plan_party(action, go);
    if (kind.starts_with("shop_") || kind == "barter_buy") return plan_shop(action, go);
    if (kind.starts_with("refine_")) return plan_refine(action, go);
    if (kind == "card_insert") return plan_card(action, go);
    if (kind == "repair") return plan_repair(action, go);
    if (kind.starts_with("storage_") || kind.starts_with("cart_")) return plan_storage(action, go);
    if (kind.starts_with("bank_")) return plan_bank(action, go);
    if (kind.starts_with("allocate_")) return plan_points(action, go);
    return plan_companion(action, go);
}

Started ActionRunner::plan_move(const Action& action, bool go) {
    if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
    const auto goal = cell(int(integer(action.args, "x")), int(integer(action.args, "y")));
    if (goal == here() && !hero_.walking) return no_op();
    if (!hands_->walkable(goal)) return refuse("NoPath");
    const auto way = hands_->path(here(), goal); // begins with our own cell
    if (way.empty()) return refuse("NoPath");
    const auto most = integer(action.args, "maxSteps", 0);
    if (most > 0 && std::int64_t(way.size()) - 1 > most) return refuse("NoPath: too far round");
    if (!go) return dispatched();
    auto& t = open(action);
    supersede(t);
    t.goal = goal;
    t.seen = t.piece_end = here();
    t.moved_at = t.sent_at;
    send_piece(t);
    return dispatched();
}

Started ActionRunner::plan_sitting(const Action& action, bool go) {
    const bool sit = action.args["sitting"].as_bool();
    if (hero_.dead) return refuse("Dead");
    if (hero_.sitting == sit) return no_op();
    if (sit) {
        if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
        // rathena clif_parse_ActionRequest_sub: Basic Skill 3, or the Doram's own.
        const auto basic = hands_->skill(nv_basic);
        if (basic && basic->level < 3) return refuse("NotLearned: basic skill 3");
    }
    if (!go) return dispatched();
    auto& t = open(action);
    if (sit) supersede(t);
    hands_->set_sitting(sit);
    took_order(t);
    return dispatched();
}

Started ActionRunner::plan_attack(const Action& action, bool go) {
    if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
    const auto unit = hands_->unit(text(action.args, "target"));
    if (!unit || !unit->alive) return refuse("TargetLost");
    if (!unit->attackable) return refuse("InvalidTarget");
    // The server ends a standing attack without a word (a stun, say): without a swing for this long, ask again.
    static constexpr double quiet_ms = 2500;
    if (hero_.target == unit->id && (hero_.walking || hands_->now_ms() - swung_ms_ < quiet_ms)) return no_op();
    const auto there = cell(unit->x, unit->y);
    if (!skill_reach::in_range(here(), there, hero_.attack_range) && hands_->path(here(), there).empty()) return refuse("NoPath");
    if (!go) return dispatched();
    auto& t = open(action);
    supersede(t);
    t.unit = unit->id;
    hands_->attack(unit->id);
    swung_ms_ = hands_->now_ms();
    took_order(t);
    own_target_ = unit->id;
    return dispatched();
}

Started ActionRunner::plan_stop_attack(bool go) {
    if (!hero_.target) return no_op();
    if (!go) return done();
    for (auto& t : tracks_) {
        if (t.kind == "attack") finish(t, Progress::cancelled, "Superseded");
    }
    hands_->stop_attack();
    own_target_ = 0;
    return done();
}

Started ActionRunner::plan_cast(const Action& action, bool go) {
    using namespace ro::protocol;
    const auto& a = action.args;
    const bool ground = action.kind == "cast_ground";
    const auto id = std::uint16_t(integer(a, "skillId"));
    const bool into_a_cast = hero_.casting && !ground && (id == sa_castcancel || id == so_spellfist);
    if (auto why = body_refusal(into_a_cast); !why.empty()) return refuse(std::move(why));
    const auto level = std::uint16_t(integer(a, "level"));
    const auto skill = hands_->skill(id);
    if (!skill || !skill->level || level > skill->level) return refuse("NotLearned");
    if (id == al_teleport) return refuse("InvalidParams: the teleport action also answers its menu");
    if (!skill->target) return refuse("InvalidParams: a passive skill");
    if (ground != ((skill->target & (inf_ground | inf_trap)) != 0)) {
        return refuse(ground ? "InvalidParams: not a ground skill" : "InvalidParams: a ground skill");
    }
    if (skill->ready_in_ms > 0) return refuse("Cooldown: " + std::to_string(int(skill->ready_in_ms)) + " ms");
    // The cost is known for the learned level only; a lower level may cost less, so the server decides there.
    if (level == skill->level && hero_.sp < skill->sp) return refuse("NotEnoughSp");
    std::uint32_t unit_id = 0;
    auto there = here();
    if (ground) {
        there = cell(int(integer(a, "x")), int(integer(a, "y")));
    } else {
        const auto unit = hands_->unit(text(a, "target"));
        if (!unit || (!unit->alive && id != all_resurrection)) return refuse("TargetLost");
        const bool others = (skill->target & (inf_attack | inf_support)) != 0;
        unit_id = others ? unit->id : hero_.self;
        if (unit_id != hero_.self) {
            if (!(skill->target & inf_support) && !unit->attackable) return refuse("InvalidTarget");
            there = cell(unit->x, unit->y);
        }
    }
    const bool near = unit_id == hero_.self || skill_reach::in_range(here(), there, skill->range);
    if (!near) {
        const auto way = hands_->path(here(), there);
        if (way.empty()) return refuse("NoPath");
        if (way.size() > skill_reach::max_steps + std::size_t(std::max(skill->range, 0))) return refuse("OutOfRange");
    }
    if (!go) return dispatched();
    auto& t = open(action);
    supersede(t);
    t.skill = id, t.unit = unit_id, t.out_of_reach = !near;
    t.at_living = !ground && unit_id != hero_.self && hands_->unit(text(a, "target"))->alive;
    if (hands_->now_ms() < free_at_ && !into_a_cast) { // the server does not look at the delay then
        t.held = true;
        t.sent = false;
        t.order = hands_->order().serial;
        return dispatched();
    }
    send_cast(t);
    return t.state == Progress::waiting ? dispatched() : refuse(t.reason);
}

Started ActionRunner::plan_teleport(const Action& action, bool go) {
    const auto& choice = text(action.args, "choice");
    if (choice != "random" && choice != "save") return refuse("InvalidParams: choice must be random or save");
    if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
    const auto skill = hands_->skill(al_teleport);
    const int level = choice == "save" ? 2 : 1;
    if (!skill || skill->level < level) return refuse("NotLearned");
    if (skill->ready_in_ms > 0) return refuse("Cooldown");
    if (skill->level == level && hero_.sp < skill->sp) return refuse("NotEnoughSp");
    if (!go) return dispatched();
    auto& t = open(action);
    supersede(t);
    t.skill = al_teleport;
    hands_->cast_unit(al_teleport, std::uint16_t(level), hero_.self);
    took_order(t);
    own_casts_ = hands_->order().casts;
    menu_until_ = hands_->now_ms() + 2 * menu_ms;
    return dispatched();
}

Started ActionRunner::plan_pick_up(const Action& action, bool go) {
    if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
    const auto item = hands_->floor_item(text(action.args, "key"));
    if (!item) return refuse("TargetLost");
    if (item->refused) return refuse("ServerRefused: before");
    if (item->asked) return refuse("Busy: asked for already");
    if (hero_.max_weight > 0) {
        const auto weight = std::int64_t(hands_->item_weight(item->item_id).value_or(0)) * item->amount;
        if (hero_.weight >= hero_.max_weight || hero_.weight + weight > hero_.max_weight) return refuse("Overweight");
    }
    const auto there = cell(item->x, item->y);
    if (skill_reach::distance(here(), there) > 2 && hands_->path(here(), there).empty()) return refuse("NoPath");
    if (!go) return dispatched();
    auto& t = open(action);
    supersede(t);
    t.unit = item->id, t.item = item->item_id, t.amount = item->amount;
    hands_->pick_up(item->id);
    took_order(t);
    const auto order = hands_->order();
    t.sent = order.sent != t.requests;
    if (!t.sent && order.pickup != item->id) {
        finish(t, Progress::rejected, "NoPath");
        return refuse("NoPath");
    }
    return dispatched();
}

Started ActionRunner::plan_item(const Action& action, bool go) {
    const auto& kind = action.kind;
    if (hero_.dead) return refuse("Dead");
    if (kind == "dismount") {
        const bool all = action.args["all"].as_bool(), cart = all && hands_->cart().there;
        const bool first = hands_->mounted() || (all && hands_->falcon()); // what one request takes off, before the cart
        if (!first && !cart) {
            return hands_->halter_mounted() ? refuse("Unsupported: only the mount's own item ends it") : no_op();
        }
        if (!go) return dispatched();
        open(action).phase = first ? 0 : 1;
        hands_->dismount();
        return dispatched();
    }
    const Item* item = nullptr;
    std::uint32_t aim_unit = 0;
    std::optional<ro::GridPoint> aim_cell;
    if (auto why = item_refusal(hands_->bag(), action.args, &item); !why.empty()) return refuse(std::move(why));
    if (kind == "use_item") {
        if (auto why = use_refusal(*item, hands_->item_name(item->item_id)); !why.empty()) return refuse(std::move(why));
        if (const double left = hands_->item_ready_in_ms(item->item_id); left > 0) {
            return refuse("Cooldown: " + std::to_string(int(left)) + " ms");
        }
        // The skill that the item casts: on a unit, or on a cell.
        const auto& a = action.args;
        if (a.has("x") != a.has("y") || (a.has("x") && a.has("target"))) return refuse("InvalidParams: a target, or x and y");
        if (a.has("target")) {
            const auto unit = hands_->unit(text(a, "target"));
            if (!unit || !unit->alive) return refuse("TargetLost");
            aim_unit = unit->id;
        } else if (a.has("x")) {
            aim_cell = cell(int(integer(a, "x")), int(integer(a, "y")));
        }
    } else if (auto held = held_refusal(); !held.empty()) {
        return refuse(std::move(held));
    } else if (kind == "unequip") {
        if (!item->wear_state) return no_op();
    } else {
        const bool ammo = item->type == ro::protocol::it_ammo;
        if (ammo != (kind == "equip_ammo")) return refuse(ammo ? "InvalidParams: ammunition" : "InvalidParams: not ammunition");
        if (item->wear_state) return no_op();
        if (!ammo && !item->location) return refuse("InvalidParams: not equipment");
        if (!item->identified) return refuse("ProtectedItem: not identified");
        if (item->damaged) return refuse("Damaged");
        if (item->bind_on_equip == 1) return refuse("ProtectedItem: wearing it would bind it");
    }
    if (!go) return dispatched();
    auto& t = open(action);
    t.index = item->index, t.item = item->item_id, t.before = item->amount;
    if (kind == "use_item") hands_->use_item(item->index, aim_unit, aim_cell);
    else if (kind == "unequip") hands_->unequip(item->index);
    else hands_->equip(item->index);
    return dispatched();
}

// Answers the list that a magnifier or Item Appraisal opened (rathena clif_parse_ItemIdentify).
Started ActionRunner::plan_pick(const Action& action, bool go) {
    const auto list = hands_->item_pick();
    if (action.kind == "pick_cancel") {
        if (!list) return no_op();
        if (go) hands_->answer_pick(std::nullopt);
        return done();
    }
    if (hero_.dead) return refuse("Dead");
    const Item* item = nullptr;
    if (auto why = item_refusal(hands_->bag(), action.args, &item); !why.empty()) return refuse(std::move(why));
    if (item->identified) return no_op();
    if (!list || list->kind != "identify") return refuse("NotReady: no list of unidentified things is open");
    if (std::ranges::find(list->indexes, item->index) == list->indexes.end()) return refuse("StaleStep: not in the list");
    if (!go) return dispatched();
    auto& t = open(action);
    t.index = item->index, t.item = item->item_id;
    hands_->answer_pick(item->index);
    return dispatched();
}

// Answers the list of Arrow Crafting, of forging and brewing, or of cooking (rathena clif_parse_SelectArrow,
// clif_parse_ProduceMix without stones, clif_parse_Cooking).
Started ActionRunner::plan_make(const Action& action, bool go) {
    const auto list = hands_->make_list();
    if (action.kind == "make_cancel") {
        if (!list) return no_op();
        if (go) hands_->answer_make(std::nullopt);
        return done();
    }
    if (hero_.dead) return refuse("Dead");
    if (!list) return refuse("NotReady: no list of things to make is open");
    const auto item = std::uint32_t(integer(action.args, "item"));
    if (std::ranges::find(list->items, item) == list->items.end()) return refuse("StaleStep: not in the list");
    if (!go) return dispatched();
    auto& t = open(action);
    t.item = item;
    t.phase = list->kind == "arrow" ? 1 : 0;
    t.before = amount_of(hands_->bag(), item);
    hands_->answer_make(item);
    return dispatched();
}

Started ActionRunner::plan_navigate(const Action& action, bool go) {
    const auto& a = action.args;
    if (hands_->navigation().active && !navigating()) return refuse("Busy: the player's GPS is running");
    if (hero_.dead) return refuse("Dead");
    if (hero_.sitting) return refuse("Sitting");
    if (hero_.casting) return refuse("Casting");
    if (window_open()) return refuse("Busy: a dialog is open");
    for (const auto& t : tracks_) {
        if (t.state != Progress::waiting) continue;
        if (!t.sent || t.kind == "teleport") return refuse("Busy: " + t.kind);
    }
    const auto& map = text(a, "map");
    const int x = int(integer(a, "x")), y = int(integer(a, "y"));
    const auto most = integer(a, "maxZeny");
    if (!hands_->route_exists(map, x, y, most)) return refuse(most ? "NoPath" : "NoPath: none that is free");
    if (!go) return dispatched();
    auto& t = open(action);
    supersede(t);
    if (hero_.target) hands_->stop_attack();
    if (!hands_->navigate(map, x, y, most)) {
        finish(t, Progress::rejected, "NoPath");
        return refuse("NoPath");
    }
    took_order(t);
    return dispatched();
}

Started ActionRunner::plan_dialog(const Action& action, bool go) {
    using Kind = DialogNow::Kind;
    const auto& a = action.args;
    const auto& kind = action.kind;
    const auto d = hands_->dialog();
    if (kind == "dialog_talk") {
        std::optional<UnitNow> npc;
        if (auto why = npc_refusal(text(a, "target"), npc); !why.empty()) return refuse(std::move(why));
        if (!go) return dispatched();
        auto& t = open(action);
        t.unit = npc->id;
        t.step = d.step;
        hands_->talk(npc->id);
        return dispatched();
    }
    if (auto busy = busy_refusal(); !busy.empty()) return refuse(std::move(busy));
    if (!d.open || d.step != std::uint64_t(integer(a, "step"))) return refuse("StaleStep");
    if (kind == "dialog_next" && d.kind != Kind::next) return refuse("StaleStep: no next button");
    if (kind == "dialog_close" && d.kind == Kind::waiting) return refuse("StaleStep: the NPC has not finished");
    if (kind == "dialog_number" && d.kind != Kind::number) return refuse("StaleStep: no number is asked for");
    if (kind == "dialog_text" && d.kind != Kind::text) return refuse("StaleStep: no text is asked for");
    const auto option = std::size_t(integer(a, "option"));
    if (kind == "dialog_choose") {
        if (d.kind != Kind::menu) return refuse("StaleStep: no menu");
        if (option >= d.options.size()) return refuse("InvalidParams: no such option");
        const auto& wanted = text(a, "text");
        const bool as_sent = option < d.server_options.size() && d.server_options[option] == wanted;
        if (d.options[option] != wanted && !as_sent) return refuse("StaleStep: the option reads differently");
    }
    if (!go) return dispatched();
    auto& t = open(action);
    t.step = d.step;
    t.unit = d.npc;
    if (kind == "dialog_next") hands_->dialog_next();
    else if (kind == "dialog_close") hands_->dialog_close();
    else if (kind == "dialog_choose") hands_->dialog_choose(option);
    else if (kind == "dialog_number") hands_->dialog_number(std::int32_t(integer(a, "value")));
    else hands_->dialog_text(text(a, "text"));
    return dispatched();
}

// Only rooms of NPCs: a player's room is a conversation, and nobody asked for one. rathena chat_joinchat has no
// distance check, so neither has this.
Started ActionRunner::plan_room(const Action& action, bool go) {
    if (action.kind == "room_leave") {
        if (!hero_.room) return no_op();
        if (!go) return dispatched();
        (void)open(action);
        hands_->room_leave();
        return dispatched();
    }
    const auto room = hands_->npc_room(std::uint32_t(integer(action.args, "room")));
    if (!room) return refuse("TargetLost: no NPC in sight keeps this room");
    if (hero_.room == room->id) return no_op();
    if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
    if (window_open()) return refuse("Busy: a dialog is open");
    if (room->locked) return refuse("ServerRefused: the room asks for a password");
    if (!go) return dispatched();
    auto& t = open(action);
    t.before = room->id;
    hands_->room_enter(room->id);
    return dispatched();
}

Started ActionRunner::plan_party(const Action& action, bool go) {
    const auto& kind = action.kind;
    const auto now = hands_->party();
    if (kind == "party_answer") {
        if (!now.invitation || *now.invitation != text(action.args, "party")) return refuse("StaleStep: no invitation to this party");
        const bool join = action.args["accept"].as_bool();
        if (join && !now.name.empty()) return refuse("InParty");
        if (!go) return join ? dispatched() : done();
        // Nobody tells us anything about an invitation we decline (rathena party_reply_invite).
        if (join) (void)open(action);
        hands_->party_answer(join);
        return join ? dispatched() : done();
    }
    if (kind == "party_create") {
        if (now.name == text(action.args, "name")) return no_op();
        if (!now.name.empty()) return refuse("InParty");
        const auto basic = hands_->skill(nv_basic), summoner = hands_->skill(su_basic);
        if ((!basic || basic->level < party_basic) && (!summoner || !summoner->level)) return refuse("NotLearned: basic skill 7");
        if (!go) return dispatched();
        (void)open(action);
        hands_->party_create(text(action.args, "name"));
        return dispatched();
    }
    if (kind == "party_leave") {
        // The name says which party was meant: not one that was joined since.
        if (now.name.empty()) return no_op();
        if (now.name != text(action.args, "party")) return refuse("StaleStep: in another party");
        if (!go) return dispatched();
        (void)open(action);
        hands_->party_leave();
        return dispatched();
    }
    if (now.name.empty()) return refuse("NotInParty");
    if (!now.leader) return refuse("NotPartyLeader");
    if (kind == "party_share") {
        const auto& exp = text(action.args, "exp");
        if (exp != "even" && exp != "each") return refuse("InvalidParams: exp must be even or each");
        const bool evenly = exp == "even";
        // Not named: they stay as they are. rathena party_share_loot: evenly = whoever picks up, it goes to one of us.
        std::optional<bool> items;
        if (action.args.has("items")) {
            const auto& how = text(action.args, "items");
            if (how != "even" && how != "each") return refuse("InvalidParams: items must be even or each");
            items = how == "even";
        }
        if (now.exp == int(evenly) && (!items || now.items == int(*items))) return no_op();
        if (!go) return dispatched();
        auto& t = open(action);
        t.before = evenly;
        hands_->party_share(evenly, items);
        return dispatched();
    }
    const auto& name = text(action.args, "name");
    if (std::ranges::find(now.members, name) != now.members.end()) return no_op();
    // "Not online" comes back without a name (rathena party_invite), so only one may be on its way.
    const bool asking = std::ranges::any_of(tracks_, [](const Track& t) { return t.state == Progress::waiting && t.kind == "party_invite"; });
    if (asking) return refuse("Busy: another invitation is not answered yet");
    if (!go) return dispatched();
    (void)open(action);
    hands_->party_invite(name);
    return dispatched();
}

Started ActionRunner::plan_shop(const Action& action, bool go) {
    const auto& a = action.args;
    const auto& kind = action.kind;
    const auto shop = hands_->shop();
    if (kind == "shop_close") {
        if (!shop.open) return no_op();
        if (go) hands_->shop_close();
        return done();
    }
    if (hero_.dead) return refuse("Dead");
    if (!shop.open || shop.key != text(a, "shopKey")) return refuse("StaleStep: another shop, or none");
    if (kind == "shop_open") {
        const auto& mode = text(a, "mode");
        if (mode != "buy" && mode != "sell") return refuse("InvalidParams: mode must be buy or sell");
        if (shop.mode == mode) return no_op();
        if (shop.mode == "barter") return refuse("StaleStep: the shop shows something else");
        if (!go) return dispatched();
        (void)open(action);
        hands_->shop_open(mode == "sell");
        return dispatched();
    }
    const bool buying = kind == "shop_buy", barter = kind == "barter_buy";
    if (shop.mode != (barter ? "barter" : buying ? "buy" : "sell")) return refuse("StaleStep: the shop shows something else");
    if (shop.revision != std::uint64_t(integer(a, "revision"))) return refuse("StaleStep: the list changed");
    for (const auto& t : tracks_) {
        // The answer names no order, so a second one could not be told from the first.
        if (t.state == Progress::waiting && is_trade(t.kind)) return refuse("Busy: trading");
    }
    if (barter) return plan_barter(action, shop, go);
    return buying ? plan_buy(action, shop, go) : plan_sell(action, shop, go);
}

Started ActionRunner::plan_buy(const Action& action, const ShopNow& shop, bool go) {
    std::vector<ro::protocol::BuyOrder> orders;
    std::int64_t total = 0, weight = 0;
    for (const auto& line : action.args["items"].as_array()) {
        const auto id = std::uint32_t(integer(line, "itemId"));
        const auto amount = integer(line, "amount");
        const auto row = std::ranges::find(shop.buy, id, &ShopNow::Buy::item_id);
        if (row == shop.buy.end()) return refuse("StaleStep: item " + std::to_string(id) + " is not sold here");
        if (row->price > integer(line, "unitPrice")) {
            return refuse("BudgetExceeded: item " + std::to_string(id) + " costs " + std::to_string(row->price));
        }
        total += row->price * amount;
        weight += hands_->item_weight(id).value_or(0) * amount;
        orders.push_back({std::uint16_t(amount), id});
    }
    if (total > integer(action.args, "maxTotal")) return refuse("BudgetExceeded: " + std::to_string(total));
    if (total > hero_.zeny) return refuse("NotEnoughZeny");
    if (hero_.max_weight > 0 && hero_.weight + weight > hero_.max_weight) return refuse("Overweight");
    if (!go) return dispatched();
    auto& t = open(action);
    t.item = orders.front().item_id;
    t.before = amount_of(hands_->bag(), t.item);
    hands_->shop_buy(orders);
    return dispatched();
}

Started ActionRunner::plan_sell(const Action& action, const ShopNow& shop, bool go) {
    std::vector<ro::protocol::SellOrder> orders;
    for (const auto& line : action.args["items"].as_array()) {
        const Item* item = nullptr;
        if (auto why = item_refusal(hands_->bag(), line, &item); !why.empty()) return refuse(std::move(why));
        const auto name = hands_->item_name(item->item_id);
        if (auto why = sell_refusal(*item, name, hands_->quest_item(item->item_id), hero_.char_id); !why.empty()) return refuse(std::move(why));
        if (!shop.sell.contains(item->index)) return refuse("ProtectedItem: the shop does not take it");
        if (std::ranges::any_of(orders, [&](const auto& o) { return o.index == item->index; })) {
            return refuse("InvalidParams: a slot is listed twice");
        }
        orders.push_back({item->index, std::uint16_t(integer(line, "amount"))});
    }
    if (!go) return dispatched();
    (void)open(action);
    hands_->shop_sell(orders);
    return dispatched();
}

// The server picks what it takes (rathena npc_barter_purchase): any of that kind that is not worn. So a thing with cards
// or a refine of its own must not lie beside what is meant, nor a favourite, which only a server with hide_fav_sell
// leaves alone. What a quest asks for is not given away either, as in sell_refusal.
std::string ActionRunner::cost_refusal(const ShopNow::Barter::Cost& cost, std::int64_t amount) const {
    std::int64_t have = 0;
    const auto risky = [](std::uint16_t index) { return "ProtectedItem: it might take slot " + std::to_string(index); };
    for (const auto& [index, item] : hands_->bag()) {
        if (item.item_id != cost.item_id || item.wear_state) continue;
        if (item.equipment) {
            if (cost.refine && item.refine != cost.refine) continue;
            const bool carded = std::ranges::any_of(item.cards, [](std::uint32_t card) { return card != 0; });
            if (carded || item.grade || item.option_count || (item.refine && !cost.refine)) return risky(index);
        }
        if (item.favorite) return risky(index);
        have += item.amount;
    }
    if (have && hands_->quest_item(cost.item_id)) return "ProtectedItem: a quest needs item " + std::to_string(cost.item_id);
    return have < amount ? "MissingItem: item " + std::to_string(cost.item_id) : std::string{};
}

Started ActionRunner::plan_barter(const Action& action, const ShopNow& shop, bool go) {
    std::vector<std::pair<std::uint32_t, std::uint32_t>> rows;
    std::int64_t total = 0, weight = 0;
    std::map<std::pair<std::uint32_t, int>, std::int64_t> costs;
    std::vector<std::uint32_t> bought;
    for (const auto& line : action.args["rows"].as_array()) {
        const auto number = std::uint32_t(integer(line, "row")), item = std::uint32_t(integer(line, "itemId"));
        const auto amount = integer(line, "amount");
        const auto* row = barter_row(shop, line);
        if (!row) return refuse("StaleStep: row " + std::to_string(number) + " is something else");
        // rathena clif_parse_barter_buy drops the whole list without a word then.
        const bool twice = std::ranges::find(bought, item) != bought.end() ||
                           std::ranges::any_of(rows, [&](const auto& r) { return r.first == number; });
        if (twice) return refuse("InvalidParams: a row or an item is listed twice");
        if (row->stock >= 0 && amount > row->stock) return refuse("MissingItem: only " + std::to_string(row->stock) + " in stock");
        total += row->price * amount;
        weight += hands_->item_weight(item).value_or(0) * amount;
        for (const auto& cost : row->cost) {
            costs[{cost.item_id, cost.refine}] += cost.amount * amount;
            weight -= hands_->item_weight(cost.item_id).value_or(0) * cost.amount * amount;
        }
        bought.push_back(item);
        rows.push_back({number, std::uint32_t(amount)});
    }
    for (const auto& [what, amount] : costs) {
        if (auto why = cost_refusal({what.first, 0, what.second}, amount); !why.empty()) return refuse(std::move(why));
    }
    if (total > integer(action.args, "maxTotal")) return refuse("BudgetExceeded: " + std::to_string(total));
    if (total > hero_.zeny) return refuse("NotEnoughZeny");
    if (hero_.max_weight > 0 && hero_.weight + weight > hero_.max_weight) return refuse("Overweight");
    if (!go) return dispatched();
    auto& t = open(action);
    t.item = bought.front();
    hands_->barter_buy(rows);
    return dispatched();
}

// The window of a smith (rathena clif_parse_refineui_*). The server says nothing at all to a request it does not take,
// so everything it looks at is looked at here first.
Started ActionRunner::plan_refine(const Action& action, bool go) {
    const auto now = hands_->refine();
    if (action.kind == "refine_close") {
        if (!now.open) return no_op();
        if (go) hands_->refine_close();
        return done();
    }
    if (hero_.dead) return refuse("Dead");
    if (!now.open) return refuse("NotReady: no refining window is open");
    const Item* item = nullptr;
    if (auto why = item_refusal(hands_->bag(), action.args, &item); !why.empty()) return refuse(std::move(why));
    if (item->favorite) return refuse("ProtectedItem: a favourite"); // a try may break it
    for (const auto& t : tracks_) {
        // An empty list names no thing, so the answer to a second one could not be told from the first.
        if (t.state == Progress::waiting && t.kind.starts_with("refine_")) return refuse("Busy: refining");
    }
    if (action.kind == "refine_do") return plan_refine_try(action, now, *item, go);
    if (item->wear_state) return refuse("NotReady: it is worn");
    if (!item->identified) return refuse("NotReady: it is not identified");
    if (!is_gear(*item)) return refuse("InvalidTarget: not a weapon or armour");
    if (item->damaged) return refuse("Damaged");
    if (now.index == item->index) return no_op();
    if (!go) return dispatched();
    auto& t = open(action);
    t.index = item->index, t.item = item->item_id, t.lists = now.lists;
    hands_->refine_put(item->index);
    return dispatched();
}

Started ActionRunner::plan_refine_try(const Action& action, const RefineNow& now, const Item& item, bool go) {
    if (now.index != item.index) return refuse("StaleStep: another thing lies in the window");
    const auto material = std::uint32_t(integer(action.args, "material"));
    const auto fee = refine_fee(now, material);
    if (!fee) return refuse("StaleStep: not one of the materials");
    const bool blessed = action.args["blessing"].as_bool();
    for (const auto& [index, one] : hands_->bag()) {
        // The server takes from any heap of the kind (rathena clif_parse_refineui_refine, pc_search_inventory).
        const bool used = one.item_id == material || (blessed && one.item_id == blacksmith_blessing);
        if (used && one.favorite) return refuse("ProtectedItem: it might take slot " + std::to_string(index));
    }
    if (amount_of(hands_->bag(), material) < 1) return refuse("MissingItem: item " + std::to_string(material));
    if (blessed && now.blessing <= 0) return refuse("InvalidTarget: no blessing helps at this level");
    if (blessed && amount_of(hands_->bag(), blacksmith_blessing) < now.blessing) {
        return refuse("MissingItem: item " + std::to_string(blacksmith_blessing));
    }
    if (*fee > integer(action.args, "maxTotal")) return refuse("BudgetExceeded: " + std::to_string(*fee));
    if (*fee > hero_.zeny) return refuse("NotEnoughZeny");
    if (!go) return dispatched();
    auto& t = open(action);
    t.index = item.index, t.item = item.item_id, t.lists = now.lists;
    hands_->refine_do(item.index, material, blessed ? now.blessing : 0);
    return dispatched();
}

// A card goes into a thing at once: the server asks for no list first (rathena clif_parse_InsertCard) and says nothing
// when it does not take the two. It never comes out again, so what the player has marked as a favourite stays as it is.
Started ActionRunner::plan_card(const Action& action, bool go) {
    if (hero_.dead) return refuse("Dead");
    const Item* gear = nullptr;
    if (auto why = item_refusal(hands_->bag(), action.args, &gear); !why.empty()) return refuse(std::move(why));
    if (gear->wear_state) return refuse("NotReady: it is worn");
    if (!gear->identified) return refuse("NotReady: it is not identified");
    if (!is_gear(*gear)) return refuse("InvalidTarget: not a weapon or armour");
    const auto card = hands_->bag().find(std::uint16_t(integer(action.args, "cardIndex")));
    if (card == hands_->bag().end() || card->second.type != ro::protocol::it_card ||
        card->second.item_id != std::uint32_t(integer(action.args, "cardItemId"))) {
        return refuse("StaleFingerprint: the card");
    }
    if (gear->favorite || card->second.favorite) return refuse("ProtectedItem: a favourite");
    if (const auto slots = hands_->item_slots(gear->item_id); slots && !free_slots(*gear, *slots)) {
        return refuse("InvalidTarget: no free slot");
    }
    if (!card_fits(*gear, card->second)) return refuse("InvalidTarget: the card does not go there");
    if (!go) return dispatched();
    auto& t = open(action);
    t.index = gear->index, t.item = card->second.item_id;
    hands_->insert_card(card->first, gear->index);
    return dispatched();
}

Started ActionRunner::plan_repair(const Action& action, bool go) {
    std::optional<UnitNow> npc;
    if (auto why = npc_refusal(text(action.args, "target"), npc); !why.empty()) return refuse(std::move(why));
    const int broken = damaged_in(hands_->bag());
    if (!broken) return no_op();
    if (!go) return dispatched();
    auto& t = open(action);
    t.unit = npc->id;
    t.before = broken;
    t.step = hands_->dialog().step;
    t.sent = false; // until the price is accepted
    hands_->talk(npc->id);
    return dispatched();
}

Started ActionRunner::plan_storage(const Action& action, bool go) {
    const auto& a = action.args;
    const auto storage = hands_->storage();
    const auto cart = hands_->cart();
    if (action.kind == "storage_close") {
        if (!storage.open) return no_op();
        if (!go) return dispatched();
        (void)open(action);
        hands_->storage_close();
        return dispatched();
    }
    if (hero_.dead) return refuse("Dead");
    const auto route = route_of(action.kind);
    if (route.uses_storage() && !storage.open) return refuse("NotReady: the storage is closed");
    if (route.uses_storage() && !storage.personal) return refuse("ProtectedItem: not the character's own storage");
    if (route.uses_cart() && !cart.there) return refuse("NotReady: no cart");
    const Item* item = nullptr;
    if (auto why = item_refusal(route.source(*hands_), a, &item); !why.empty()) return refuse(std::move(why));
    if (item->wear_state) return refuse("ProtectedItem: worn");
    const auto amount = integer(a, "amount");
    const auto weight = hands_->item_weight(item->item_id).value_or(0) * amount;
    const auto there = amount_of(route.destination(*hands_), item->item_id);
    const bool stacks = !item->equipment && there > 0;
    if (route.to_bag) {
        if (hero_.max_weight > 0 && hero_.weight + weight > hero_.max_weight) return refuse("Overweight");
    } else if (route.to_storage) {
        if (storage.max > 0 && storage.used >= storage.max && !stacks) return refuse("BagFull: the storage");
    } else {
        if (cart.max_weight > 0 && cart.weight + weight > cart.max_weight) return refuse("Overweight: the cart");
        if (cart.max > 0 && cart.used >= cart.max && !stacks) return refuse("BagFull: the cart");
    }
    if (!go) return dispatched();
    auto& t = open(action);
    t.item = item->item_id, t.index = item->index, t.amount = int(amount);
    t.before = amount_of(route.source(*hands_), t.item);
    t.before_there = there;
    hands_->move_item(route.way, item->index, std::uint32_t(amount));
    return dispatched();
}

// The bank answers from everywhere (rathena clif_parse_BankCheck, _BankDeposit, _BankWithdraw).
Started ActionRunner::plan_bank(const Action& action, bool go) {
    const auto zeny = std::int32_t(integer(action.args, "zeny", 0));
    const auto bank = hands_->bank();
    if (action.kind == "bank_deposit" && zeny > hero_.zeny) return refuse("NotEnoughZeny");
    if (action.kind == "bank_withdraw") {
        if (!bank.known) return refuse("NotReady: the balance is not known, look first");
        if (zeny > bank.zeny) return refuse("NotEnoughZeny: the bank has " + std::to_string(bank.zeny));
    }
    if (!go) return dispatched();
    (void)open(action);
    if (action.kind == "bank_look") hands_->bank_look();
    else if (action.kind == "bank_deposit") hands_->bank_deposit(zeny);
    else hands_->bank_withdraw(zeny);
    return dispatched();
}

Started ActionRunner::plan_points(const Action& action, bool go) {
    if (action.kind == "allocate_skill") {
        const auto id = std::uint16_t(integer(action.args, "skillId"));
        const auto skill = hands_->skill(id);
        if (!skill || !skill->upgradable) return refuse("NotLearned: it cannot be raised");
        if (hero_.skill_points <= 0) return refuse("NotEnoughPoints");
        if (!go) return dispatched();
        auto& t = open(action);
        t.skill = id, t.before = skill->level;
        hands_->raise_skill(id);
        return dispatched();
    }
    const auto id = stat_id(text(action.args, "stat"));
    const auto stat = id ? hands_->stat(id) : std::nullopt;
    if (!stat) return refuse("InvalidParams: no such stat");
    if (stat->points < std::max(stat->cost, 1)) return refuse("NotEnoughPoints");
    if (!go) return dispatched();
    auto& t = open(action);
    t.stat = id, t.amount = int(integer(action.args, "amount")), t.before = t.before_there = stat->value;
    hands_->raise_stat(id);
    return dispatched();
}

Started ActionRunner::plan_companion(const Action& action, bool go) {
    const auto& kind = action.kind;
    if (hero_.dead) return refuse("Dead");
    if (kind == "companion_attack") {
        const auto& which = text(action.args, "which");
        if (which != "homunculus" && which != "mercenary") return refuse("InvalidParams: which must be homunculus or mercenary");
        const auto companion = hands_->companion(which);
        if (!companion.known || !companion.alive || companion.resting) return refuse("NotReady: no " + which);
        const auto unit = hands_->unit(text(action.args, "target"));
        if (!unit || !unit->alive) return refuse("TargetLost");
        if (!unit->attackable) return refuse("InvalidTarget");
        if (!go) return dispatched();
        auto& t = open(action);
        t.unit = unit->id, t.companion = companion.unit;
        hands_->companion_attack(which, unit->id);
        return dispatched();
    }
    if (kind == "mercenary_dismiss") {
        // For good, so the contract is over also for one that has fallen.
        if (!hands_->companion("mercenary").known) return no_op();
        if (!go) return dispatched();
        (void)open(action);
        hands_->dismiss_mercenary();
        return dispatched();
    }
    const std::string which = kind == "pet_feed" ? "pet" : "homunculus";
    const auto companion = hands_->companion(which);
    if (!companion.known) return refuse("NotReady: no " + which);
    if (kind == "homunculus_rest") {
        if (companion.resting) return no_op();
        if (!companion.alive) return refuse("NotReady: it is dead");
        const auto skill = hands_->skill(am_rest);
        if (!skill || !skill->level) return refuse("NotLearned");
        if (auto why = body_refusal(); !why.empty()) return refuse(std::move(why));
        if (hero_.sp < skill->sp) return refuse("NotEnoughSp");
        // rathena hom_vaporize: not below 80% HP.
        if (companion.hp_percent < 80) return refuse("NotReady: its HP is below 80%");
        if (!go) return dispatched();
        auto& t = open(action);
        supersede(t);
        t.skill = am_rest;
        hands_->cast_unit(am_rest, skill->level, hero_.self);
        took_order(t);
        own_casts_ = hands_->order().casts;
        return dispatched();
    }
    if (kind == "homunculus_feed" && (!companion.alive || companion.resting)) return refuse("NotReady: it is not out");
    if (!go) return dispatched();
    (void)open(action);
    hands_->feed(which);
    return dispatched();
}

} // namespace client::game_api
