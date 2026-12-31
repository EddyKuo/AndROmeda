#include "game_api/action_runner.hpp"

#include "game_api/action_args.hpp"
#include "skills/skill_reach.hpp"
#include "windows/price_text.hpp"

#include <algorithm>

namespace client::game_api {

using namespace actions;
using skill_reach::distance;

namespace actions {

ro::GridPoint cell(int x, int y) { return {std::uint32_t(std::max(x, 0)), std::uint32_t(std::max(y, 0))}; }

std::int64_t amount_of(const Items& items, std::uint32_t item_id) {
    std::int64_t sum = 0;
    for (const auto& [index, item] : items) sum += item.item_id == item_id ? item.amount : 0;
    return sum;
}

int damaged_in(const Items& bag) {
    return int(std::ranges::count_if(bag, [](const auto& entry) { return entry.second.damaged; }));
}

std::optional<std::int64_t> refine_fee(const RefineNow& now, std::uint32_t material) {
    const auto found = std::ranges::find(now.materials, material, &RefineNow::Material::item_id);
    return found == now.materials.end() ? std::nullopt : std::optional(found->fee);
}

const ShopNow::Barter* barter_row(const ShopNow& shop, const Json& line) {
    const auto row = std::ranges::find(shop.barter, std::uint32_t(integer(line, "row")), &ShopNow::Barter::row);
    return row != shop.barter.end() && row->item_id == std::uint32_t(integer(line, "itemId")) ? &*row : nullptr;
}

bool uses_body(const std::string& kind) {
    static const std::vector<std::string> kinds{"move_to", "attack",   "cast_unit",       "cast_ground", "pick_up",
                                                "navigate", "teleport", "homunculus_rest", "set_sitting"};
    return std::ranges::find(kinds, kind) != kinds.end();
}

bool is_trade(const std::string& kind) {
    return kind == "shop_buy" || kind == "shop_sell" || kind == "barter_buy" || kind == "refine_do";
}

bool is_wing(std::uint32_t item_id) { return item_id == 601 || item_id == 602 || item_id == 12323 || item_id == 12324; }

const Items& Route::source(const Hands& hands) const {
    return from_bag ? hands.bag() : from_storage ? hands.storage_items() : hands.cart_items();
}
const Items& Route::destination(const Hands& hands) const {
    return to_bag ? hands.bag() : to_storage ? hands.storage_items() : hands.cart_items();
}

Route route_of(const std::string& kind) {
    using Move = Hands::Move;
    if (kind == "storage_put") return {Move::bag_to_storage, true, false, false, true};
    if (kind == "storage_take") return {Move::storage_to_bag, false, true, true, false};
    if (kind == "cart_to_storage") return {Move::cart_to_storage, false, false, false, true};
    if (kind == "storage_to_cart") return {Move::storage_to_cart, false, true, false, false};
    if (kind == "cart_put") return {Move::bag_to_cart, true, false, false, false};
    return {Move::cart_to_bag, false, false, true, false};
}

} // namespace actions

namespace {

// rathena unit_walktoxy: at most 17 cells a request (conf max_walk_path), and over 14 only in a straight
// line (OFFICIAL_WALKPATH); Gps asks for pieces of 14 too.
constexpr std::size_t piece_cells = 14;
constexpr int max_shorter = 3; // 14, 7, 3, 1 cells
constexpr std::size_t kept_tracks = 128;
constexpr int mc_identify = 40; // rathena skill_db

// inference: this client's own timings.
constexpr double piece_gap_ms = 300, refused_ms = 900, stuck_ms = 12000;
constexpr double cast_answer_ms = 2000, cast_settle_ms = 700, wing_ms = 1500, gone_ms = 500;
// rathena unit_set_attackdelay: canact_tick is amotion + pc_maxaspd / AMOTION_DIVIDER_PC, 100 ms for a limit of ASPD
// 190 and 70 for 193; the rest is for the way there. Asking again more often than this helps nobody.
constexpr double motion_margin_ms = 140;
constexpr double combo_margin_ms = 30;
constexpr int max_asked_again = 4;
constexpr double answer_gap_ms = 300, page_ms = 6000, late_fee_ms = 500, list_ms = 1000;
constexpr double late_window_ms = 5000; // how long after a stop a window that we asked for may still come
constexpr double answer_ms = 10000; // as long as the host waits for a trade (plugin_actions.cpp, settle_ms)

int option_at(const std::vector<std::string>& options, const std::string& start) {
    const auto found = std::ranges::find_if(options, [&](const std::string& o) { return o.starts_with(start); });
    return found == options.end() ? -1 : int(found - options.begin());
}

std::string buy_failure(std::int64_t code) { // rathena e_purchase_result
    if (code == 1) return "NotEnoughZeny";
    if (code == 2) return "Overweight";
    if (code == 3) return "BagFull";
    if (code == 14) return "MissingItem";                 // PURCHASE_FAIL_GOODS
    if (code == 13) return "MissingItem: out of stock";   // PURCHASE_FAIL_STOCK_EMPTY
    return "ServerRefused: code " + std::to_string(code);
}
std::string bank_failure(const std::string& kind, int reason) { // rathena e_BANKING_DEPOSIT_ACK, e_BANKING_WITHDRAW_ACK
    if (reason == (kind == "bank_deposit" ? 2 : 1)) return "NotEnoughZeny";
    if (reason == 3) return "BagFull: the bank";
    return "ServerRefused: code " + std::to_string(reason);
}
std::string invite_failure(std::int64_t result) { // rathena e_party_invite_reply
    if (result == 0) return "InParty: in another party, or not answered another invitation yet";
    if (result == 1) return "Declined";
    if (result == 3) return "PartyFull";
    if (result == 4) return "ServerRefused: a character of the same account is in the party";
    if (result == 5) return "Declined: takes no invitations";
    if (result == 7) return "Offline";
    if (result == 8 || result == 9) return "ServerRefused: not on this map";
    return "ServerRefused: result " + std::to_string(result);
}
std::string pickup_failure(std::int64_t result) { // rathena e_additem_result
    if (result == 2) return "Overweight";
    if (result == 4) return "BagFull";
    if (result == 6) return "ServerRefused: it is somebody else's";
    return "ServerRefused: result " + std::to_string(result);
}

Json with(const char* key, std::int64_t value) {
    Json out;
    out.set(key, (long long)(value));
    return out;
}

} // namespace

// --- tickets

ro::GridPoint ActionRunner::here() const { return cell(hero_.x, hero_.y); }

ActionRunner::Track& ActionRunner::open(const Action& action) {
    while (tracks_.size() >= kept_tracks) {
        const auto old = std::ranges::find_if(tracks_, [](const Track& t) { return t.state != Progress::waiting; });
        if (old == tracks_.end()) break;
        tracks_.erase(old);
    }
    auto& t = tracks_.emplace_back();
    t.ticket = action.ticket_id;
    t.kind = action.kind;
    t.args = action.args;
    t.sent_at = hands_->now_ms();
    t.moves = hero_.moves;
    t.zeny = hero_.zeny;
    t.bank = action.kind == "bank_look" ? hands_->bank().looks : hands_->bank().answers;
    t.listed = hands_->make_list().has_value();
    t.sp = hero_.sp;
    t.requests = hands_->order().sent;
    if (t.kind == "use_item" || t.kind.starts_with("cast_") || t.kind.starts_with("dialog_")) asked_ = true;
    leaving_until_ = -1; // the plugin goes on, and sees to its windows itself
    return t;
}

void ActionRunner::finish(Track& t, Progress state, std::string reason, Json result) {
    if (t.state != Progress::waiting) return;
    t.state = state;
    t.reason = std::move(reason);
    t.result = std::move(result);
}

void ActionRunner::supersede(const Track& by) {
    for (auto& t : tracks_) {
        if (&t == &by || t.state != Progress::waiting || !uses_body(t.kind)) continue;
        // These went to the server, and what they cost or changed is still to be told.
        if (t.kind == "teleport" || t.kind == "homunculus_rest" || t.kind.starts_with("cast_")) continue;
        if (t.kind == "pick_up" && t.sent) continue;
        if (t.kind == "navigate") hands_->stop_navigation();
        finish(t, Progress::cancelled, "Superseded", t.kind == "navigate" ? spent(t) : Json{});
    }
}

void ActionRunner::took_order(Track& t) {
    own_order_ = t.order = hands_->order().serial;
    own_target_ = 0;
}

Json ActionRunner::spent(const Track& t) const { return with("spent", std::max<std::int64_t>(0, t.zeny - hero_.zeny)); }

Polled ActionRunner::poll(const Action& action) const {
    for (const auto& t : tracks_) {
        if (t.ticket != action.ticket_id) continue;
        if (t.state == Progress::waiting) return {Progress::waiting, t.sent ? "" : "Approaching", {}};
        return {t.state, t.reason, t.result};
    }
    return {Progress::unknown, "SessionLost: no record of this ticket", {}};
}

bool ActionRunner::cancel(const Action& action) {
    if (hands_) hero_ = hands_->hero();
    for (auto& t : tracks_) {
        if (t.ticket == action.ticket_id) return t.state == Progress::cancelled || (t.state == Progress::waiting && drop(t));
    }
    return false;
}

// Tracks only wait while there are hands (attach()).
bool ActionRunner::drop(Track& t) {
    const auto order = hands_->order();
    const bool ours = order.serial == own_order_ && t.order == own_order_;
    if (t.kind == "move_to") {
        // At most the 14 cells already asked for are still walked.
    } else if (t.kind == "attack") {
        if (ours && hero_.target == t.unit && own_target_ == t.unit) hands_->stop_attack();
        own_target_ = 0;
    } else if (t.kind == "navigate") {
        hands_->stop_navigation();
        finish(t, Progress::cancelled, "Cancelled", spent(t));
    } else if (t.held) {
        // Nothing was asked for yet.
    } else if (t.kind.starts_with("party_")) {
        // Whoever was asked may still answer tomorrow; the party section tells.
    } else if (!t.sent && (t.kind == "pick_up" || t.kind == "cast_ground")) {
        if (ours) hands_->drop_approach();
    } else if (t.kind == "repair" && t.phase < 2) {
        t.stopping = true;
        const auto d = hands_->dialog();
        if (!d.open || d.npc != t.unit || d.kind == DialogNow::Kind::waiting) return false; // its page is on the way
        hands_->dialog_close();
    } else {
        t.stopping = true; // teleport: the menu is closed unanswered; allocate_stat: no further point
        return false;
    }
    finish(t, Progress::cancelled, "Cancelled");
    return true;
}

void ActionRunner::stop_automation(bool close_windows) {
    if (!hands_) return;
    hero_ = hands_->hero();
    for (auto& t : tracks_) {
        if (t.state == Progress::waiting) (void)drop(t);
    }
    if (hands_->order().serial == own_order_) {
        hands_->drop_approach();
        if (own_target_ && hands_->hero().target == own_target_) hands_->stop_attack();
    }
    own_target_ = 0;
    if (!close_windows) {
        for (auto* window : {&picking_, &making_, &refining_, &bartering_}) window->ours = false;
        stop_leaving();
    } else if (asked_) {
        leaving_until_ = hands_->now_ms() + late_window_ms;
        leave_windows();
    }
}

void ActionRunner::stop_leaving() {
    asked_ = false;
    leaving_until_ = -1;
}

// While one of these is open the server drops the character's skills (rathena menuskill_id) or nearly everything
// (pc_cant_act2), without a word. Each is told once that nothing is wanted.
void ActionRunner::leave_windows() {
    const bool paying = std::ranges::any_of(tracks_, [](const Track& t) { return t.state == Progress::waiting && is_trade(t.kind); });
    const auto look = [&](Window& window, bool open, auto close) {
        window.ours = open && (window.open ? window.ours : asked_);
        window.open = open;
        if (!window.ours || !leaving() || paying) return;
        window.ours = false;
        close();
    };
    look(picking_, hands_->item_pick().has_value(), [this] { hands_->answer_pick(std::nullopt); });
    look(making_, hands_->make_list().has_value(), [this] { hands_->answer_make(std::nullopt); });
    look(refining_, hands_->refine().open, [this] { hands_->refine_close(); });
    look(bartering_, hands_->shop().mode == "barter", [this] { hands_->shop_close(); });
    if (leaving() && !paying && hands_->now_ms() > leaving_until_) stop_leaving();
}

void ActionRunner::attach(Hands* hands) {
    if (hands == hands_) return;
    for (auto& t : tracks_) {
        const bool harmless = !t.sent || t.kind == "move_to" || t.kind == "attack" || t.kind == "set_sitting";
        finish(t, harmless ? Progress::cancelled : Progress::unknown, "SessionLost");
    }
    hands_ = hands;
    hero_ = {};
    own_order_ = own_casts_ = 0;
    own_target_ = 0;
    free_at_ = 0;
    menu_until_ = -1;
    picking_ = making_ = refining_ = bartering_ = {};
    stop_leaving();
}

bool ActionRunner::navigating() const {
    return std::ranges::any_of(tracks_, [](const Track& t) { return t.state == Progress::waiting && t.kind == "navigate"; });
}

bool ActionRunner::expects_map_change() const {
    if (!hands_) return false;
    return std::ranges::any_of(tracks_, [this](const Track& t) {
        if (t.kind == "use_item" && is_wing(t.item)) {
            // The wing's answer comes before the map does.
            return t.state == Progress::waiting ||
                   (t.state == Progress::confirmed && hands_->now_ms() - t.sent_at < wing_ms);
        }
        return t.state == Progress::waiting && (t.kind == "navigate" || t.kind == "teleport" || t.kind == "respawn");
    });
}

Price ActionRunner::price_of(const Action& action) const {
    if (action.kind == "shop_buy") {
        if (!hands_ || !args_error(action.kind, action.args).empty()) return {};
        const auto shop = hands_->shop();
        std::int64_t total = 0;
        for (const auto& line : action.args["items"].as_array()) {
            const auto id = std::uint32_t(integer(line, "itemId"));
            const auto row = std::ranges::find(shop.buy, id, &ShopNow::Buy::item_id);
            if (row == shop.buy.end()) return {};
            total += row->price * integer(line, "amount");
        }
        return {true, total};
    }
    if (action.kind == "barter_buy") {
        if (!hands_ || !args_error(action.kind, action.args).empty()) return {};
        const auto shop = hands_->shop();
        std::int64_t total = 0;
        for (const auto& line : action.args["rows"].as_array()) {
            const auto* row = barter_row(shop, line);
            if (!row) return {};
            total += row->price * integer(line, "amount");
        }
        return {true, total};
    }
    if (action.kind == "refine_do") {
        if (!hands_ || !args_error(action.kind, action.args).empty()) return {};
        const auto fee = refine_fee(hands_->refine(), std::uint32_t(integer(action.args, "material")));
        return {fee.has_value(), fee.value_or(0)};
    }
    // The price is only known once the NPC names it, so the most it may cost is what counts.
    if (action.kind == "repair") return {action.args["maxTotal"].is_number(), integer(action.args, "maxTotal")};
    if (action.kind == "navigate") return {true, integer(action.args, "maxZeny")};
    return {true, 0};
}

// --- after sending

void ActionRunner::tick() {
    if (!hands_) return;
    hero_ = hands_->hero();
    const auto events = hands_->evidence();
    for (const auto& event : events) {
        if (integer(event.data, "source", -1) != std::int64_t(hero_.self)) continue;
        if (event.type == "_hit") swung_ms_ = hands_->now_ms();
        if (hero_.attack_motion_ms <= 0) continue;
        // A hit of a skill may be a trap or a storm going on; only a blow is something we do at that moment.
        const bool blow = event.type == "_hit" && integer(event.data, "skillId", -1) <= 0;
        if (!blow && event.type != "_cast_started" && event.type != "_skill_used") continue;
        free_at_ = hands_->now_ms() + hero_.attack_motion_ms + motion_margin_ms;
        if (!blow) continue;
        for (auto& t : tracks_) {
            if (t.state != Progress::waiting || !t.kind.starts_with("cast_") || t.phase != 0) continue;
            if (t.sent) t.dropped = true;
            // Blows come 2 * amotion apart. When that leaves no gap for a skill, the attack has to end first.
            if (hero_.attack_motion_ms > motion_margin_ms || (!t.sent && !t.held)) continue;
            if (!hero_.target || hands_->order().serial != t.order) continue;
            hands_->stop_attack();
            t.order = hands_->order().serial;
        }
    }
    // rathena SC_COMBO: the next step is refused before this, and too late 300 ms after it.
    if (hero_.skill_from_ms > 0) free_at_ = std::max(free_at_, hero_.skill_from_ms + combo_margin_ms);
    for (auto& t : tracks_) {
        for (const auto& event : events) {
            if (t.state != Progress::waiting) break;
            on_event(t, event);
        }
        if (t.state == Progress::waiting) step(t);
    }
    close_left_menu();
    leave_windows();
}

void ActionRunner::on_event(Track& t, const GameEvent& e) {
    if (!e.type.starts_with('_')) return;
    const auto n = [&](const char* key) { return integer(e.data, key, -1); };
    const bool ok = e.data["ok"].as_bool();
    const auto& kind = t.kind;
    if (e.type == "_teleport_barred" && (kind == "teleport" || kind == "use_item")) {
        // The server sends no menu, and answers for the wing only after this.
        return finish(t, Progress::rejected, "ServerRefused: no teleport on this map");
    }
    if (t.skill && kind != "allocate_skill") return on_skill_event(t, e);
    if (kind.starts_with("party_")) return on_party_event(t, e);

    if (e.type == "_hit") {
        const auto by = kind == "attack" ? hero_.self : kind == "companion_attack" ? t.companion : 0;
        if (by && n("source") == by && n("target") == t.unit) finish(t, Progress::confirmed);
    } else if (e.type == "_item_use_ack" && kind == "use_item" && n("index") == t.index) {
        if (!ok) return finish(t, Progress::rejected, "ServerRefused");
        auto result = with("itemId", t.item);
        result.set("left", (long long)(n("left"))).set("delta", (long long)(n("left") - t.before));
        t.sent_at = hands_->now_ms();
        finish(t, Progress::confirmed, {}, result);
    } else if (e.type == "_pickup_ack" && kind == "pick_up" && t.sent) {
        // unit: the floor item asked for last; anything else that comes into the bag answers the same way.
        if (n("result") != 0) {
            if (n("unit") <= 0 || n("unit") == t.unit) finish(t, Progress::rejected, pickup_failure(n("result")));
        } else if (n("itemId") == t.item) {
            auto result = with("itemId", t.item);
            result.set("delta", (long long)(n("amount")));
            finish(t, Progress::confirmed, {}, result);
        }
    } else if (e.type == "_ammo_ack" && kind == "equip_ammo" && n("index") == t.index) {
        finish(t, Progress::confirmed);
    } else if ((e.type == "_wear_ack" && (kind == "equip" || kind == "equip_ammo") && n("index") == t.index) ||
               (e.type == "_unwear_ack" && kind == "unequip" && n("index") == t.index)) {
        finish(t, ok ? Progress::confirmed : Progress::rejected, ok ? "" : "ServerRefused");
    } else if (e.type == "_identify_ack" && kind == "identify" && n("index") == t.index) {
        finish(t, ok ? Progress::confirmed : Progress::rejected, ok ? "" : "ServerRefused");
    } else if (e.type == "_make_ack" && kind == "make" && t.phase == 0 && n("itemId") == t.item) {
        // The materials are used up either way.
        auto result = with("itemId", t.item);
        finish(t, Progress::confirmed, {}, result.set("made", ok));
    } else if (e.type == "_buy_result" && kind == "shop_buy") {
        if (n("code") != 0) return finish(t, Progress::rejected, buy_failure(n("code")));
        auto result = spent(t);
        result.set("itemId", t.item).set("delta", (long long)(amount_of(hands_->bag(), t.item) - t.before));
        finish(t, Progress::confirmed, {}, result);
    } else if (e.type == "_buy_result" && kind == "barter_buy") {
        if (n("code") != 0 && n("code") != 12) return finish(t, Progress::rejected, buy_failure(n("code")));
        finish(t, Progress::confirmed, {}, spent(t));
    } else if (e.type == "_buy_result" && kind == "refine_do" && t.outcome < 0) {
        finish(t, Progress::rejected, buy_failure(n("code"))); // the fee cannot be paid; nothing is said otherwise
    } else if (e.type == "_refine_ack" && kind == "refine_do" && n("index") == t.index && t.outcome < 0) {
        t.outcome = int(n("result"));
        t.amount = int(n("refine"));
        t.sent_at = hands_->now_ms();
    } else if (e.type == "_card_ack" && kind == "card_insert" && n("index") == t.index) {
        finish(t, ok ? Progress::confirmed : Progress::rejected, ok ? "" : "ServerRefused");
    } else if (e.type == "_sell_result" && kind == "shop_sell") {
        if (n("code") != 0) return finish(t, Progress::rejected, "ServerRefused: code " + std::to_string(n("code")));
        finish(t, Progress::confirmed, {}, with("earned", std::max<std::int64_t>(0, hero_.zeny - t.zeny)));
    } else if (e.type == "_cart_refused" && (kind == "cart_put" || kind == "storage_to_cart")) {
        finish(t, Progress::rejected, n("result") == 1 ? "BagFull: the cart" : "Overweight: the cart");
    } else if (e.type == "_pickup_ack" && (kind == "cart_take" || kind == "storage_take") && n("result") != 0) {
        finish(t, Progress::rejected, pickup_failure(n("result")));
    } else if (e.type == "_stat_ack" && kind == "allocate_stat" && n("id") == t.stat && !ok) {
        finish(t, Progress::rejected, "ServerRefused", with("delta", t.before_there - t.before));
    } else if (e.type == "_room_refused" && kind == "room_enter") {
        finish(t, Progress::rejected, n("result") == 0 ? "ServerRefused: the room is full" : "ServerRefused: code " + std::to_string(n("result")));
    } else if ((e.type == "_pet_fed" && kind == "pet_feed") || (e.type == "_homun_fed" && kind == "homunculus_feed")) {
        finish(t, ok ? Progress::confirmed : Progress::rejected, ok ? "" : "MissingItem");
    }
}

void ActionRunner::on_party_event(Track& t, const GameEvent& e) {
    const auto n = [&](const char* key) { return integer(e.data, key, -1); };
    if (t.kind == "party_create") {
        if (e.type == "_skill_failed" && n("skillId") == 1) return finish(t, Progress::rejected, "NotLearned: basic skill 7");
        if (e.type != "_party_made") return;
        const auto result = n("result"); // rathena clif_party_created
        if (result == 0) return finish(t, Progress::confirmed);
        finish(t, Progress::rejected,
               result == 1   ? "NameTaken"
               : result == 2 ? "InParty"
               : result == 3 ? "ServerRefused: not on this map"
                             : "ServerRefused: result " + std::to_string(result));
    } else if (t.kind == "party_invite" && e.type == "_party_answer") {
        const auto& name = e.data["name"].as_string();
        if (!name.empty() && name != text(t.args, "name")) return;
        const auto result = n("result");
        finish(t, result == 2 ? Progress::confirmed : Progress::rejected, result == 2 ? "" : invite_failure(result));
    } else if (t.kind == "party_share" && e.type == "_party_options") {
        // rathena party_changeoption: 2 when the levels of the members are too far apart (party_share_level).
        const auto exp = n("exp");
        if (exp == t.before) return finish(t, Progress::confirmed);
        finish(t, Progress::rejected, exp == 2 ? "LevelsTooFar" : "ServerRefused");
    }
}

// What the server told in another way than by its answer.
void ActionRunner::step_party(Track& t) {
    const auto now = hands_->party();
    const auto& kind = t.kind;
    const bool there = kind == "party_create"   ? now.name == text(t.args, "name")
                       : kind == "party_answer" ? now.name == text(t.args, "party")
                       : kind == "party_leave"  ? now.name.empty()
                       : kind == "party_invite" ? std::ranges::find(now.members, text(t.args, "name")) != now.members.end()
                                                : false;
    if (there) finish(t, Progress::confirmed);
}

void ActionRunner::on_skill_event(Track& t, const GameEvent& e) {
    const auto n = [&](const char* key) { return integer(e.data, key, -1); };
    if (e.type == "_no_ammunition" && t.kind.starts_with("cast_") && t.sent) {
        return finish(t, Progress::rejected, "ServerRefused: no ammunition");
    }
    if (n("skillId") != t.skill && !(e.type == "_cast_stopped" && n("skillId") == 0)) return;
    if (e.type == "_skill_failed") {
        const auto cause = n("cause"); // rathena useskill_fail_cause
        // USESKILL_FAIL_SKILLINTERVAL: too soon after a blow of ours. step_teleport() asks again.
        if (cause == 4 && t.kind == "teleport" && menu_may_come(t)) return;
        const bool of_item = (cause == 71 || cause == 72) && n("itemId") > 0; // NEED_ITEM, NEED_EQUIPMENT
        const auto item = of_item ? " item " + std::to_string(n("itemId")) : std::string{};
        return finish(t, Progress::rejected,
                      cause == 1   ? "NotEnoughSp"
                      : cause == 4 ? "Cooldown"
                      : cause == 9 ? "Overweight"
                                   : "ServerRefused: cause " + std::to_string(cause) + item);
    }
    if (!t.kind.starts_with("cast_") || n("source") != std::int64_t(hero_.self)) return;
    if (e.type == "_cast_started") {
        t.sent = true;
        t.phase = 1;
        t.cast_ends = hands_->now_ms() + double(std::max<std::int64_t>(n("castMs"), 0));
    } else if (e.type == "_cast_stopped" && t.phase == 1) {
        finish(t, Progress::rejected, "Interrupted");
    } else if (e.type == "_hit") {
        finish(t, Progress::confirmed);
    } else if (e.type == "_skill_used") {
        const bool ok = e.data["ok"].as_bool(true);
        finish(t, ok ? Progress::confirmed : Progress::rejected, ok ? "" : "ServerRefused");
    }
}

void ActionRunner::step(Track& t) {
    const auto& kind = t.kind;
    if (hero_.dead && uses_body(kind) && kind != "navigate" && kind != "teleport") {
        return finish(t, Progress::rejected, "Dead");
    }
    if (kind == "move_to") return step_move(t);
    if (kind == "attack") return step_attack(t);
    if (kind.starts_with("cast_")) return step_cast(t);
    if (kind == "teleport") return step_teleport(t);
    if (kind == "pick_up") return step_pick_up(t);
    if (kind == "navigate") return step_navigate(t);
    if (kind.starts_with("dialog_")) return step_dialog(t);
    if (kind.starts_with("room_")) return step_room(t);
    if (kind.starts_with("party_")) return step_party(t);
    if (kind == "repair") return step_repair(t);
    if (kind.starts_with("refine_")) return step_refine(t);
    if (kind.starts_with("allocate_")) return step_points(t);
    if (kind == "set_sitting") {
        if (hero_.sitting == t.args["sitting"].as_bool()) finish(t, Progress::confirmed);
    } else if (kind == "homunculus_rest") {
        if (hands_->companion("homunculus").resting) finish(t, Progress::confirmed);
    } else if (kind == "mercenary_dismiss") {
        if (!hands_->companion("mercenary").known) finish(t, Progress::confirmed);
    } else if (kind == "respawn") {
        if (!hero_.dead) finish(t, Progress::confirmed);
    } else if (kind == "identify") {
        // The server forgot the list with the map, and the answer with it.
        if (hero_.moves != t.moves) finish(t, Progress::rejected, "MapChanged");
    } else if (kind == "make") {
        if (hero_.moves != t.moves) return finish(t, Progress::rejected, "MapChanged");
        // Nothing is said about arrows (rathena skill_arrow_create): what they are made of is gone from the bag.
        if (t.phase != 1 || amount_of(hands_->bag(), t.item) >= t.before) return;
        auto result = with("itemId", t.item);
        finish(t, Progress::confirmed, {}, result.set("made", true));
    } else if (kind == "dismount") {
        if (hands_->mounted()) return;
        const bool all = t.args["all"].as_bool();
        if (!all || (!hands_->falcon() && !hands_->cart().there)) return finish(t, Progress::confirmed);
        if (hands_->falcon() || t.phase == 1) return;
        t.phase = 1; // rathena clif_parse_RemoveOption: the cart goes with a second request, once all else is off
        hands_->dismount();
    } else if (kind == "shop_open") {
        const auto shop = hands_->shop();
        if (!shop.open || shop.key != text(t.args, "shopKey")) finish(t, Progress::rejected, "ServerRefused: the shop closed");
        else if (shop.mode == text(t.args, "mode")) finish(t, Progress::confirmed);
    } else if (kind.starts_with("bank_")) {
        const auto bank = hands_->bank();
        const bool look = kind == "bank_look"; // seen live: its answer was taken for that of a deposit which never arrived
        if ((look ? bank.looks : bank.answers) == t.bank) return;
        auto result = with("balance", bank.zeny);
        result.set("delta", (long long)(hero_.zeny - t.zeny));
        const int reason = look ? 0 : bank.reason;
        finish(t, reason == 0 ? Progress::confirmed : Progress::rejected, reason == 0 ? "" : bank_failure(kind, reason), result);
    } else if (kind == "storage_close") {
        if (!hands_->storage().open) finish(t, Progress::confirmed);
    } else if (kind.starts_with("storage_") || kind.starts_with("cart_")) {
        step_storage(t);
    } else if (is_trade(kind)) {
        // The host keeps the money locked until there is proof, or the player has looked. This only makes room after that.
        if (answer_is_past(t)) finish(t, Progress::unknown, "Timeout");
    } else if (kind == "card_insert") {
        if (!answer_is_past(t)) return;
        // rathena clif_parse_InsertCard: not a word about what it does not take, and the card stays where it was.
        const auto card = hands_->bag().find(std::uint16_t(integer(t.args, "cardIndex")));
        const bool there = card != hands_->bag().end() && card->second.item_id == t.item;
        finish(t, there ? Progress::rejected : Progress::unknown, there ? "NoEffect" : "Timeout");
    } else if (kind == "companion_attack") {
        const auto unit = hands_->unit_by_id(t.unit);
        if (!unit || !unit->alive) finish(t, Progress::rejected, "TargetLost");
    }
}

// Some requests get no answer, and no answer names its order: one that is only late could be taken for that of the next
// order. rathena does what a connection asks for one after the other (clif_parse), so with its answer to a later request
// for the time, that of the order cannot come any more. ro_server answers for the time without asking the map, which may
// be a little behind with the order; hence only a request made once the order has had its time counts.
bool ActionRunner::answer_is_past(Track& t) {
    if (hands_->now_ms() - t.sent_at < answer_ms) return false;
    const auto time = hands_->server_time();
    if (!t.time_asked) t.time_asked = time.asked + 1;
    return time.answered >= t.time_asked;
}

void ActionRunner::send_piece(Track& t) {
    const auto way = hands_->path(here(), t.goal);
    if (way.size() < 2) return;
    t.piece_end = way[std::min(way.size() - 1, piece_cells >> t.shorter)];
    t.asked_from = here();
    t.sent_at = hands_->now_ms();
    hands_->walk(t.piece_end);
    took_order(t);
}

void ActionRunner::step_move(Track& t) {
    const double now = hands_->now_ms();
    if (hero_.moves != t.moves) {
        // A portal takes the character away before the goal cell is reached.
        const bool portal = distance(t.seen, t.goal) <= 2;
        return finish(t, portal ? Progress::confirmed : Progress::rejected, portal ? "" : "MapChanged");
    }
    if (here() != t.seen) {
        t.seen = here();
        t.moved_at = now;
        if (t.shorter > 0 && t.seen == t.piece_end) --t.shorter;
    }
    if (here() == t.goal) return finish(t, Progress::confirmed);
    if (hands_->order().serial != t.order) return finish(t, Progress::cancelled, "Superseded");
    if (now - t.moved_at > stuck_ms) return finish(t, Progress::rejected, "Stuck");
    if (hero_.walking) {
        if (t.piece_end != t.goal && distance(here(), t.piece_end) <= 2 && now - t.sent_at >= piece_gap_ms) send_piece(t);
        return;
    }
    if (here() == t.piece_end) {
        if (now - t.sent_at >= piece_gap_ms) send_piece(t);
        return;
    }
    if (now - t.sent_at < refused_ms) return;
    if (distance(here(), t.goal) <= 1) {
        if (t.aligned) return finish(t, Progress::confirmed); // somebody stands there
        // Or the server has us on that cell already, and says nothing to a walk that goes nowhere. It says so to a walk
        // to the cell we think we are on. Then both agree, and the goal is asked for again.
        t.aligned = true;
        t.asked_from = t.piece_end = here();
        t.sent_at = now;
        hands_->walk(t.piece_end);
        return took_order(t);
    }
    // rathena answers a request it will not walk with nothing: ask for a shorter piece.
    if (here() == t.asked_from && ++t.shorter > max_shorter) {
        return finish(t, Progress::rejected, "NoPath: the server does not walk there");
    }
    send_piece(t);
}

void ActionRunner::step_attack(Track& t) {
    if (hero_.moves != t.moves) return finish(t, Progress::rejected, "MapChanged");
    const auto unit = hands_->unit_by_id(t.unit);
    if (!unit || !unit->alive) return finish(t, Progress::rejected, "TargetLost");
    const auto order = hands_->order();
    if (hero_.target != t.unit) {
        const bool ours = order.serial == t.order;
        return finish(t, ours ? Progress::rejected : Progress::cancelled, ours ? "ServerRefused" : "Superseded");
    }
    if (order.chase_given_up) {
        if (order.serial == t.order) hands_->stop_attack();
        own_target_ = 0;
        finish(t, Progress::rejected, "OutOfRange");
    }
}

void ActionRunner::send_cast(Track& t) {
    const auto id = std::uint16_t(t.skill);
    const auto level = std::uint16_t(integer(t.args, "level"));
    const auto target = own_target_;
    t.held = t.dropped = false;
    t.requests = hands_->order().sent;
    if (t.kind == "cast_ground") hands_->cast_ground(id, level, cell(int(integer(t.args, "x")), int(integer(t.args, "y"))));
    else hands_->cast_unit(id, level, t.unit);
    took_order(t);
    if (target && hands_->hero().target == target) own_target_ = target; // a skill may leave the attack standing
    const auto order = hands_->order();
    own_casts_ = order.casts;
    t.sent_at = hands_->now_ms();
    t.sent = order.sent != t.requests;
    if (!t.sent && !order.ground_skill) finish(t, Progress::rejected, "NoPath");
}

void ActionRunner::step_cast(Track& t) {
    const double now = hands_->now_ms();
    const auto order = hands_->order();
    if (hero_.moves != t.moves) {
        return finish(t, t.sent ? Progress::unknown : Progress::rejected, "MapChanged");
    }
    if (t.at_living && t.phase == 0 && hero_.sp >= t.sp && !hero_.casting) {
        // The server says nothing about a skill at somebody who is gone.
        const auto unit = hands_->unit_by_id(t.unit);
        if (!unit || !unit->alive) return finish(t, Progress::rejected, "TargetLost");
    }
    if (t.held) {
        if (order.serial != t.order) return finish(t, Progress::cancelled, "Superseded");
        if (now >= free_at_) send_cast(t);
        return;
    }
    if (!t.sent) {
        if (order.serial != t.order) return finish(t, Progress::cancelled, "Superseded");
        if (order.sent != t.requests) {
            t.sent = true;
            t.sent_at = now;
        } else if (!order.ground_skill) {
            finish(t, Progress::rejected, "OutOfRange");
        }
        return;
    }
    if (t.phase == 1) {
        // Some skills only show that the cast began; one that nothing broke off has gone off.
        if (now >= t.cast_ends + cast_settle_ms) finish(t, Progress::confirmed);
        return;
    }
    // Item Appraisal shows no cast; its SP goes when the list comes (rathena skill_consume_requirement).
    if (t.skill == mc_identify && hands_->item_pick()) return finish(t, Progress::confirmed);
    // The same with Arrow Crafting and all others that ask what to make.
    if (!t.listed && hands_->make_list()) return finish(t, Progress::confirmed);
    if (t.dropped && now >= free_at_ && order.serial == t.order && hero_.sp >= t.sp && !hero_.casting &&
        t.asked_again < max_asked_again) {
        ++t.asked_again;
        return send_cast(t);
    }
    if (hero_.walking && order.serial == t.order) t.sent_at = now; // the server casts once in range
    // It died before the server got to our request: the server drops that one without an answer.
    if (t.unit && t.unit != hero_.self && hero_.sp >= t.sp && !hero_.casting) {
        const auto unit = hands_->unit_by_id(t.unit);
        if (!unit || (unit->kind == UnitNow::Kind::monster && !unit->alive)) {
            return finish(t, Progress::rejected, "TargetLost");
        }
    }
    // rathena drops a skill out of range or sight without an answer (unit_skilluse_id2); SP that is still
    // there says nothing was cast.
    if (now - t.sent_at >= cast_answer_ms && hero_.sp >= t.sp && !hero_.casting) {
        finish(t, Progress::rejected, "Timeout: the server did not cast it");
    }
}

bool ActionRunner::menu_may_come(const Track& t) const {
    return t.phase == 0 && hands_->order().serial == t.order && (t.asked_again + 1) * menu_again_ms < menu_ms;
}

void ActionRunner::step_teleport(Track& t) {
    const double now = hands_->now_ms();
    if (hero_.moves != t.moves) return finish(t, Progress::confirmed);
    if (t.phase != 0) return;
    if (const auto menu = hands_->warp_menu()) {
        const std::size_t choice = text(t.args, "choice") == "save" ? 1 : 0;
        const bool there = choice < menu->maps.size();
        menu_until_ = -1;
        hands_->answer_warp(there && !t.stopping ? std::optional(choice) : std::nullopt);
        if (t.stopping) return finish(t, Progress::cancelled, "Cancelled");
        if (!there) return finish(t, Progress::rejected, "ServerRefused: no such place in the menu");
        t.phase = 1;
        return;
    }
    if (now - t.sent_at < menu_again_ms) return;
    if (!t.stopping && menu_may_come(t)) {
        if (hero_.casting) return;
        ++t.asked_again;
        hands_->cast_unit(std::uint16_t(t.skill), text(t.args, "choice") == "save" ? 2 : 1, hero_.self);
        took_order(t);
        own_casts_ = hands_->order().casts;
        t.sent_at = now;
        menu_until_ = now + 2 * menu_ms;
        return;
    }
    if (now - t.sent_at < (t.asked_again ? menu_again_ms : menu_ms)) return;
    // The map forbids it, or the cast was dropped. close_left_menu() still ends a menu that comes late.
    finish(t, t.stopping ? Progress::cancelled : Progress::rejected, t.stopping ? "Cancelled" : "ServerRefused: no menu came");
}

void ActionRunner::close_left_menu() {
    if (menu_until_ < 0) return;
    if (hands_->now_ms() > menu_until_ || hands_->order().casts != own_casts_) { // or the player cast since
        menu_until_ = -1;
        return;
    }
    const bool followed = std::ranges::any_of(tracks_, [](const Track& t) {
        return t.state == Progress::waiting && t.kind == "teleport";
    });
    if (followed || !hands_->warp_menu()) return;
    hands_->answer_warp(std::nullopt);
    menu_until_ = -1;
}

void ActionRunner::step_pick_up(Track& t) {
    const double now = hands_->now_ms();
    if (hero_.moves != t.moves) return finish(t, t.sent ? Progress::unknown : Progress::rejected, "MapChanged");
    const auto order = hands_->order();
    if (!t.sent) {
        if (order.serial != t.order) return finish(t, Progress::cancelled, "Superseded");
        if (order.sent != t.requests) {
            t.sent = true;
            t.sent_at = t.lay_there_at = now;
        } else if (order.pickup != t.unit) {
            finish(t, Progress::rejected, hands_->floor_item(text(t.args, "key")) ? "OutOfRange" : "TargetLost");
        }
        return;
    }
    // Somebody else took it: it is gone and nothing came to us.
    if (hands_->floor_item(text(t.args, "key"))) t.lay_there_at = now;
    else if (now - std::max(t.lay_there_at, t.sent_at) > gone_ms) finish(t, Progress::rejected, "TargetLost");
}

void ActionRunner::step_navigate(Track& t) {
    const auto nav = hands_->navigation();
    if (nav.active) return;
    using End = NavNow::End;
    const auto reject = [&](const char* code) {
        finish(t, Progress::rejected, nav.message.empty() ? code : code + (": " + nav.message), spent(t));
    };
    switch (nav.end) {
    case End::arrived: return finish(t, Progress::confirmed, {}, spent(t));
    case End::no_route: return reject("NoPath");
    case End::budget: return reject("BudgetExceeded");
    case End::stuck: return reject("Stuck");
    case End::service: return reject("ServerRefused");
    case End::dialog: return reject("Busy");
    case End::dead: return reject("Dead");
    case End::stopped:
    case End::none: return finish(t, Progress::cancelled, "Superseded", spent(t));
    }
}

// Nothing tells beforehand what an answer costs, so what went is reported: a script takes its fee before it
// goes on (mes, warp, a shop), except the one that closes first (close2).
void ActionRunner::step_dialog(Track& t) {
    const auto d = hands_->dialog();
    const auto settle = [&] { finish(t, Progress::confirmed, {}, spent(t)); };
    if (hero_.moves != t.moves || hands_->shop().open || hands_->storage().open || hands_->refine().open) return settle();
    if (t.kind == "dialog_talk") {
        if (d.open && d.npc == t.unit) settle();
        return;
    }
    if (d.open) {
        if (d.step != t.step && d.kind != DialogNow::Kind::waiting) settle();
    } else if (hero_.zeny < t.zeny || hands_->now_ms() - t.sent_at >= late_fee_ms) {
        settle();
    }
}

// The one who fills a waiting room may be taken off to the test before the client sees itself inside.
void ActionRunner::step_room(Track& t) {
    const bool there = t.kind == "room_enter" ? hero_.room == std::uint32_t(t.before) : !hero_.room;
    if (there || hero_.moves != t.moves) finish(t, Progress::confirmed);
}

// rathena npc/merchants/refine.txt repairmain: a greeting, "Actually, I do have some items...", how many are
// damaged, the price, "Yes" / "No", then the repair or why not.
void ActionRunner::step_repair(Track& t) {
    using Kind = DialogNow::Kind;
    const double now = hands_->now_ms();
    if (hero_.moves != t.moves) return finish(t, t.phase == 2 ? Progress::unknown : Progress::rejected, "MapChanged", spent(t));
    const auto d = hands_->dialog();
    const bool ours = d.open && d.npc == t.unit;
    const int broken = damaged_in(hands_->bag());
    const auto settle = [&](std::string reason) {
        if (ours) hands_->dialog_close();
        const bool paid = hero_.zeny < t.zeny;
        if (t.phase < 2) finish(t, t.stopping ? Progress::cancelled : Progress::rejected, std::move(reason), spent(t));
        else if (broken < t.before) finish(t, Progress::confirmed, {}, spent(t));
        else finish(t, paid ? Progress::unknown : Progress::rejected, std::move(reason), spent(t));
    };
    const bool silent = now - t.sent_at > page_ms;
    if (!ours) {
        if (d.open) return settle("Busy: another dialog");
        if (t.phase == 2 && broken < t.before) return settle({});
        if (silent) settle(t.stopping ? "Cancelled" : "Timeout: the NPC says nothing");
        return;
    }
    if (d.step != t.step) { // a new page
        t.step = d.step;
        t.sent_at = now;
    }
    if (d.kind == Kind::waiting) {
        if (silent) settle("Timeout: the NPC stopped talking");
        return;
    }
    if (t.stopping && t.phase < 2) return settle("Cancelled");
    if (now - t.sent_at < answer_gap_ms) return;
    if (d.kind == Kind::next) {
        t.pages += d.server_text + "\n";
        t.sent_at = now;
        return hands_->dialog_next();
    }
    if (d.kind == Kind::close) {
        if (t.phase == 2 && broken >= t.before && hero_.zeny < t.zeny && !silent) return; // paid: the bag's list follows
        return settle("ServerRefused");
    }
    if (d.kind != Kind::menu) return settle("ServerRefused: a question this client does not know");
    if (const int go_on = option_at(d.server_options, "Actually, I do have"); go_on >= 0 && t.phase == 0) {
        t.pages.clear();
        t.phase = 1;
        t.sent_at = now;
        return hands_->dialog_choose(std::size_t(go_on));
    }
    const int yes = option_at(d.server_options, "Yes");
    if (yes < 0 || t.phase != 1) return settle("ServerRefused: a menu this client does not know");
    const auto price = price_in_text(t.pages + d.server_text);
    if (price < 0) return settle("BudgetExceeded: the NPC named no price");
    if (price > integer(t.args, "maxTotal")) return settle("BudgetExceeded: " + std::to_string(price));
    if (price > hero_.zeny) return settle("NotEnoughZeny");
    t.phase = 2;
    t.sent = true;
    t.zeny = hero_.zeny;
    t.sent_at = now;
    hands_->dialog_choose(std::size_t(yes));
}

void ActionRunner::step_refine(Track& t) {
    const auto now = hands_->refine();
    if (t.kind == "refine_put") {
        if (now.lists != t.lists && now.cannot_refine) return finish(t, Progress::rejected, "InvalidTarget: it cannot be refined any further");
        if (now.lists != t.lists && now.index == t.index) return finish(t, Progress::confirmed);
        if (!now.open) finish(t, Progress::rejected, hero_.moves != t.moves ? "MapChanged" : "NotReady: the window was closed");
        return;
    }
    if (t.outcome < 0) {
        // The answer may be lost with the map; what was used up is still in the bag's list, or not.
        if (hero_.moves != t.moves) finish(t, Progress::unknown, "MapChanged");
        else if (answer_is_past(t)) finish(t, Progress::unknown, "Timeout");
        return;
    }
    // Settled once the client shows it, so that the next try is planned with the new list and the new fingerprint. The
    // thing leaves the bag, or a new list comes, right behind the answer.
    static constexpr const char* outcomes[]{"success", "broken", "downgraded", "failed"}; // rathena e_ack_itemrefining
    const bool broken = t.outcome == 1;
    const bool shown = broken ? !hands_->bag().contains(std::uint16_t(t.index)) : now.lists != t.lists || !now.open;
    if (!shown && hands_->now_ms() - t.sent_at < list_ms) return;
    auto result = spent(t);
    result.set("result", t.outcome < 4 ? Json(outcomes[t.outcome]) : Json("failed"));
    result.set("refine", broken ? Json() : Json(t.amount));
    finish(t, Progress::confirmed, {}, result);
}

void ActionRunner::step_storage(Track& t) {
    const auto route = route_of(t.kind);
    const auto left = amount_of(route.source(*hands_), t.item);
    if (left <= t.before - t.amount && amount_of(route.destination(*hands_), t.item) >= t.before_there + t.amount) {
        auto result = with("itemId", t.item);
        result.set("delta", t.amount);
        return finish(t, Progress::confirmed, {}, result);
    }
    if (!route.uses_storage() || hands_->storage().open) return;
    const bool nothing = left == t.before && hero_.moves == t.moves;
    finish(t, nothing ? Progress::rejected : Progress::unknown, "ServerRefused: the storage closed");
}

void ActionRunner::step_points(Track& t) {
    if (t.kind == "allocate_skill") {
        const auto skill = hands_->skill(std::uint32_t(t.skill));
        if (skill && skill->level > t.before) finish(t, Progress::confirmed);
        return;
    }
    const auto stat = hands_->stat(std::uint16_t(t.stat));
    if (!stat || stat->value <= t.before_there) return;
    t.before_there = stat->value;
    const auto result = with("delta", t.before_there - t.before);
    if (t.before_there - t.before >= t.amount) return finish(t, Progress::confirmed, {}, result);
    if (t.stopping) return finish(t, Progress::cancelled, "Cancelled", result);
    if (stat->points < std::max(stat->cost, 1)) return finish(t, Progress::rejected, "NotEnoughPoints", result);
    hands_->raise_stat(std::uint16_t(t.stat));
}

} // namespace client::game_api
