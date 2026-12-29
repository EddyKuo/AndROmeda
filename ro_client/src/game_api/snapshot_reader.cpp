#include "game_api/snapshot_internal.hpp"

#include "game_api/game_facts.hpp"
#include "ro/appearance.hpp"
#include "windows/world_info_db.hpp"

#include <algorithm>
#include <utility>

namespace client::game_api {

namespace {

constexpr std::size_t max_pending = 4096; // as the feed: a host that stopped reading loses the oldest

// The unit ID in "unitId:firstSeenSeq", also of a unit that has left. 0: not a unit's key.
std::uint32_t id_in(const std::string& key) {
    std::uint32_t id = 0;
    for (const char c : key) {
        if (c < '0' || c > '9') return c == ':' ? id : 0;
        id = id * 10 + std::uint32_t(c - '0');
    }
    return 0;
}

} // namespace

std::string plain_map(std::string name) { return normalize_map(std::move(name)); }

// --- Impl: who is who ---------------------------------------------------------

Json SnapshotReader::Impl::key(std::uint32_t id) const {
    if (!id) return {};
    if (id == online().self()) return "self";
    const auto* known = r.units_.key_of(id);
    return known ? Json(*known) : Json();
}

bool SnapshotReader::Impl::own_companion(std::uint32_t id) const {
    const auto& o = online();
    return id && (id == o.window_data.pet.gid || (o.window_data.homun.known && id == o.window_data.homun.gid) ||
                  (o.window_data.merc.known && id == o.window_data.merc.gid) || o.summon_hp.contains(id));
}

bool SnapshotReader::Impl::party_member(std::uint32_t id) const {
    return online().party.joined() && online().party.members.contains(id);
}

bool SnapshotReader::Impl::monster(std::uint32_t id) const {
    const auto actor = online().actors().find(id);
    if (actor == online().actors().end()) return false;
    const auto& info = actor->second.info;
    return std::string_view(unit_kind(info.kind, info.char_id, info.look.job)) == "monster";
}

AttackEvidence::Side SnapshotReader::Impl::side(std::uint32_t id) const {
    using Side = AttackEvidence::Side;
    if (!id) return Side::unknown;
    if (id == online().self() || own_companion(id) || party_member(id)) return Side::us;
    const auto actor = online().actors().find(id);
    if (actor == online().actors().end()) return Side::unknown;
    const auto& info = actor->second.info;
    // Somebody's companion may be a party member's: nothing tells whose it is.
    return std::string_view(unit_kind(info.kind, info.char_id, info.look.job)) == "player" ? Side::other : Side::unknown;
}

const std::string& SnapshotReader::Impl::item_name(std::uint32_t item) const {
    const auto [it, fresh] = r.item_names_.try_emplace(item);
    if (fresh) {
        if (const auto info = r.ctx_.db ? r.ctx_.db->item_appearance(item) : std::nullopt) it->second = info->display_name;
        const auto* facts = r.facts_.item(item);
        if (it->second.empty() && facts) it->second = facts->name;
    }
    return it->second;
}

std::string SnapshotReader::Impl::map_name() const {
    if (r.ctx_.world && !r.ctx_.world->name.empty()) return plain_map(r.ctx_.world->name);
    return plain_map(online().ticket().zone.map);
}

const ro::GatMap* SnapshotReader::Impl::gat() const {
    return r.ctx_.world && r.ctx_.world->map ? &r.ctx_.world->map->altitude : nullptr;
}

// --- the session ----------------------------------------------------------------

SnapshotReader::~SnapshotReader() { detach(); }

void SnapshotReader::set_context(const ReaderContext& context) {
    if (context.db != ctx_.db) {
        item_names_.clear();
        bag_records_ = cart_records_ = storage_records_ = {};
    }
    ctx_ = context; // the Online it had may be gone already: do not touch it
}

void SnapshotReader::attach() {
    auto& online = *ctx_.online;
    units_.clear();
    floor_.clear();
    evidence_.clear(), drops_.clear(), fought_.clear(), judged_.clear();
    changes_.forget();
    aims_.clear();
    last_hit_.clear();
    dead_.clear();
    cast_ms_.clear();
    online.feed = &feed_;
    online.unit_keys = &units_;
    online.floor_keys = &floor_;
    for (const auto& [id, actor] : online.actors()) {
        const bool player = actor.info.kind == 0 && actor.info.char_id;
        if (actor.dying && !player) continue;
        const auto& key = units_.seen(id);
        if (player && (actor.dying || actor.info.state == ro::protocol::unit_dead)) dead_.insert(id);
        if (Impl{*this}.monster(id)) evidence_.seen(key, now_ms_);
    }
    for (const auto& [id, item] : online.items()) floor_.seen(id), drops_.lying(id);
    (void)feed_.read(cursor_); // what an earlier session left
    bag_version_ = online.inventory_version();
    // A list that has not come yet must not look like finding everything in it.
    bag_known_ = !online.inventory().empty() && !online.bag_loading();
}

void SnapshotReader::detach() {
    if (ctx_.online && ctx_.online->feed == &feed_) {
        ctx_.online->feed = nullptr;
        ctx_.online->unit_keys = ctx_.online->floor_keys = nullptr;
    }
    ctx_ = {};
    units_.clear();
    floor_.clear();
    evidence_.clear(), drops_.clear(), fought_.clear(), judged_.clear();
    changes_ = {};
    aims_.clear();
    last_hit_.clear();
    dead_.clear();
    cast_ms_.clear();
    out_.clear();
    (void)feed_.read(cursor_);
    bag_known_ = was_connected_ = false;
}

void SnapshotReader::reset() {
    if (ctx_.online) attach();
    out_.clear();
}

void SnapshotReader::emit(std::string type, std::string key, Json data) {
    if (out_.size() >= max_pending) out_.erase(out_.begin(), out_.begin() + max_pending / 4);
    out_.push_back({std::move(type), std::move(key), std::move(data), now_ms_});
}

void SnapshotReader::emit(std::vector<GameEvent> events) {
    for (auto& event : events) emit(std::move(event.type), std::move(event.key), std::move(event.data));
}

// --- once a frame -----------------------------------------------------------------

void SnapshotReader::follow(const GameEvent& event) {
    const Impl impl{*this};
    const auto& type = event.type;
    const auto id_of = [&](const Json& key) {
        return key.as_string() == "self" ? ctx_.online->self() : id_in(key.as_string());
    };
    if (type == "MapChanged") {
        evidence_.clear(), drops_.clear(), fought_.clear(), judged_.clear();
        aims_.clear();
        last_hit_.clear();
        dead_.clear();
    } else if (type == "UnitSeen") {
        const auto id = id_in(event.key);
        if (impl.monster(id)) evidence_.seen(event.key, event.at_ms);
        const auto actor = ctx_.online->actors().find(id);
        if (actor != ctx_.online->actors().end() && actor->second.info.state == ro::protocol::unit_dead) dead_.insert(id);
    } else if (type == "UnitLost") {
        evidence_.lost(event.key);
        fought_.erase(event.key);
        judged_.erase(event.key);
        last_hit_.erase(event.key);
        dead_.erase(id_in(event.key));
        aims_.erase(id_in(event.key));
    } else if (type == "Death") {
        const auto id = id_in(event.key);
        if (event.key != "self") dead_.insert(id);
        // The body is still there: the client lets it fade.
        const auto body = ctx_.online->actors().find(id);
        if (event.key != "self" && !judged_.contains(event.key) && impl.monster(id) && body != ctx_.online->actors().end()) {
            const auto hit = fought_.find(event.key);
            const bool ours = hit != fought_.end() && event.at_ms - hit->second <= AttackEvidence::window_ms;
            const auto others = evidence_.engaged_by_others(event.key, false, true, event.at_ms);
            std::optional<bool> whose;
            if (others && ours != *others) whose = ours;
            const auto at = body->second.motion.cell;
            drops_.died(at.x, at.y, whose, event.at_ms);
        }
    } else if (type == "_resurrected") {
        dead_.erase(std::uint32_t(event.data["id"].as_number()));
    } else if (type == "DamageObserved" || type == "CastStarted") {
        const auto &from = event.data["source"], &to = event.data["target"];
        const auto source = id_of(from), target = id_of(to);
        const bool damage = type == "DamageObserved";
        if (damage && !to.is_null() && !event.data["miss"].as_bool()) last_hit_[to.as_string()] = from;
        // The monster is told by its key: it may have died in the same frame.
        const auto is_monster = [&](const Json& key, std::uint32_t id) {
            return id && key.as_string() != "self" && impl.monster(id);
        };
        const bool source_monster = is_monster(from, source), target_monster = is_monster(to, target);
        if (target_monster && !source_monster) evidence_.hit_by(to.as_string(), impl.side(source), event.at_ms);
        if (damage && target_monster && source == ctx_.online->self()) fought_[to.as_string()] = event.at_ms;
        if (source_monster && target && !target_monster && !event.data["area"].as_bool()) {
            evidence_.aimed_at(from.as_string(), impl.side(target), event.at_ms);
        }
    } else if (type == "_cast_started") {
        const auto source = std::uint32_t(event.data["source"].as_number());
        aims_[source] = {std::uint32_t(event.data["target"].as_number()), int(event.data["x"].as_number()),
                         int(event.data["y"].as_number())};
        if (source == ctx_.online->self()) {
            cast_ms_[std::uint32_t(event.data["skillId"].as_number())] = std::int64_t(event.data["castMs"].as_number());
        }
    } else if (type == "_list_end" && event.data["type"].as_number() == 0) {
        bag_known_ = true;
    }
}

// The server tells the last HP some 250 ms before the death. A monster of ours alone is judged then, so that what it
// drops is known to be ours as it falls; every other case waits for the death, which may still bring more to light.
void SnapshotReader::judge_kills() {
    for (const auto& [key, hit_ms] : fought_) {
        const auto id = units_.id_of(key);
        const auto body = id ? ctx_.online->actors().find(*id) : ctx_.online->actors().end();
        if (body == ctx_.online->actors().end()) continue;
        const auto& info = body->second.info;
        if (info.max_hp <= 0 || info.hp != 0) {
            judged_.erase(key); // alive, or alive again
            continue;
        }
        if (judged_.contains(key) || now_ms_ - hit_ms > AttackEvidence::window_ms) continue;
        if (evidence_.engaged_by_others(key, false, true, now_ms_) != false) continue;
        judged_.insert(key);
        const auto at = body->second.motion.cell;
        drops_.died(at.x, at.y, true, now_ms_);
    }
}

void SnapshotReader::observe_windows() {
    DialogTracker::View talk;
    if (const auto* window = ctx_.online ? ctx_.dialog : nullptr; window && window->place.visible) {
        talk.open = true;
        talk.npc = window->npc();
        talk.prompts = window->prompts();
        switch (window->wait()) {
        case NpcWait::none: talk.kind = "waiting"; break;
        case NpcWait::next: talk.kind = "next"; break;
        case NpcWait::close: talk.kind = "close"; break;
        case NpcWait::menu: talk.kind = "menu"; break;
        case NpcWait::number: talk.kind = "number"; break;
        case NpcWait::text: talk.kind = "text"; break;
        }
        talk.text = window->plain_text();
        // As the server numbers them, empty ones too: the answer is a position in this list.
        if (window->wait() == NpcWait::menu) talk.options = window->options();
    }
    const auto before = dialog_.view().npc;
    const bool was_open = dialog_.view().open;
    const auto change = dialog_.observe(std::move(talk));
    if (was_open && (change == DialogTracker::Change::closed || (dialog_.view().open && dialog_.view().npc != before))) {
        emit("DialogClosed", {}, Json(Json::Object{{"npc", ctx_.online ? Impl{*this}.key(before) : Json()}}));
    }
    if (dialog_.view().open && (!was_open || dialog_.view().npc != before)) {
        emit("DialogOpened", {}, Json(Json::Object{{"npc", Impl{*this}.key(dialog_.view().npc)}}));
    }

    if (dialog_.view().open) last_npc_ = dialog_.view().npc;

    ShopTracker::View deal;
    if (const auto* window = ctx_.online && ctx_.npc_shop ? ctx_.shop : nullptr;
        window && window->place.visible && window->mode() != ShopWindow::Mode::none) {
        deal.open = true;
        deal.npc = window->npc();
        deal.mode = window->mode() == ShopWindow::Mode::choose ? "choose" : window->mode() == ShopWindow::Mode::buy ? "buy" : "sell";
        for (const auto& row : window->rows()) {
            // max of a buying row is the client's own cap, not the stock.
            deal.rows.push_back({row.item_id, row.index, row.price, window->mode() == ShopWindow::Mode::sell ? row.max : 0});
        }
    }
    if (const auto* market = ctx_.online && !deal.open ? ctx_.online->shops_inv.market() : nullptr) {
        // A script's shop with a stock (marketshop): the server does not say whose it is, but one has just talked.
        deal.open = true;
        deal.npc = last_npc_;
        deal.mode = "buy";
        for (const auto& item : market->items) {
            const bool endless = item.stock == shops_inv::unlimited;
            deal.rows.push_back({item.item_id, 0, item.price, endless ? 0 : int(item.stock), item.weight, !endless});
        }
    }
    if (const auto* barter = ctx_.online && !deal.open ? ctx_.online->shops_inv.barter() : nullptr) {
        deal.open = true;
        deal.npc = last_npc_;
        deal.mode = "barter";
        for (const auto& item : barter->items) {
            const bool endless = item.stock == shops_inv::unlimited;
            ShopTracker::Row row{item.item_id, 0, item.price, endless ? 0 : int(item.stock), item.weight, !endless};
            row.number = item.shop_index;
            row.refine = int(item.refine);
            for (const auto& cost : item.currencies) row.cost.push_back({cost.item_id, cost.amount, int(cost.refine)});
            deal.rows.push_back(std::move(row));
        }
    }
    shop_.observe(std::move(deal));
}

void SnapshotReader::update(double now_ms) {
    now_ms_ = now_ms;
    auto* online = ctx_.online;
    if (online && online->feed != &feed_) {
        attach();
        emit("SessionChanged", {}, Json(Json::Object{{"map", Impl{*this}.map_name()}, {"expected", Json()}}));
    }
    if (online) {
        for (auto& event : feed_.read(cursor_)) {
            if (event.type == "Death") {
                const auto hit = last_hit_.find(event.key);
                event.data.set("by", hit == last_hit_.end() ? Json() : hit->second);
            } else if (event.type == "MapChanged") {
                event.data.set("map", plain_map(event.data["map"].as_string())).set("expected", expected_map_change_);
            }
            follow(event);
            if (event.type.starts_with('_')) continue;
            if (out_.size() >= max_pending) out_.erase(out_.begin(), out_.begin() + max_pending / 4);
            out_.push_back(std::move(event));
        }
        judge_kills();
        for (const auto& [id, item] : online->items()) drops_.item(id, item.info.at.x, item.info.at.y, now_ms_);
        drops_.keep(online->items());
        std::erase_if(aims_, [&](const auto& aim) { return !online->casts.contains(aim.first); });

        const auto& sheet = online->sheet();
        const auto value = [&](std::uint16_t id) {
            const auto it = sheet.params.find(id);
            return it == sheet.params.end() ? std::nullopt : std::optional(it->second);
        };
        using namespace ro::protocol;
        emit(changes_.character({value(sp_base_level), value(sp_base_exp), value(sp_next_base_exp), value(sp_job_level),
                                 value(sp_job_exp), value(sp_next_job_exp), value(sp_zeny)}));
        if (bag_known_ && !online->bag_loading() && (bag_version_ != online->inventory_version() || !changes_.has_bag())) {
            bag_version_ = online->inventory_version();
            std::map<std::uint32_t, std::int64_t> bag;
            for (const auto& [index, item] : online->inventory()) bag[item.item_id] += item.amount;
            emit(changes_.bag(std::move(bag)));
        }
    }
    const bool connected = online && online->connected();
    was_connected_ = was_connected_ || connected;
    if (was_connected_) emit(changes_.link(connected, online ? online->status() : std::string{}));
    observe_windows();
}

std::vector<GameEvent> SnapshotReader::take_events() { return std::exchange(out_, {}); }

std::optional<std::uint32_t> SnapshotReader::unit_id(const std::string& key) const {
    if (key == "self") return ctx_.online ? std::optional(ctx_.online->self()) : std::nullopt;
    return units_.id_of(key);
}

std::uint64_t SnapshotReader::dialog_step() {
    observe_windows();
    return dialog_.step();
}

std::string SnapshotReader::shop_key() {
    observe_windows();
    return shop_.key();
}

std::uint64_t SnapshotReader::shop_revision() {
    observe_windows();
    return shop_.revision();
}

std::optional<std::int64_t> SnapshotReader::shop_price(std::uint32_t item_id) const {
    if (shop_.view().mode != "buy") return std::nullopt;
    for (const auto& row : shop_.view().rows) {
        if (row.item_id == item_id) return row.price;
    }
    return std::nullopt;
}

// --- by name -----------------------------------------------------------------------

std::vector<std::string> SnapshotReader::sections() {
    return {"session", "login", "self",      "status", "units", "ground_items", "hazards", "bag",
            "cart",    "skills", "party", "party_info", "companions", "quests", "nav", "dialog", "shop", "refine", "storage"};
}

std::vector<std::string> SnapshotReader::queries() {
    return {"query.resolve_name", "query.catalog", "query.path", "query.los", "query.route", "query.shop_quote"};
}

std::optional<Section> SnapshotReader::section(const std::string& name) {
    const Impl impl{*this};
    if (name == "session") return impl.session();
    if (name == "login") return ctx_.login ? std::optional(login_section(*ctx_.login)) : std::nullopt;
    if (!impl.in_map()) return std::nullopt;
    if (name == "self") return impl.self();
    if (name == "status") return impl.status();
    if (name == "units") return impl.units();
    if (name == "ground_items") return impl.ground_items();
    if (name == "hazards") return impl.hazards();
    // Half a list is not a bag: wait for its end.
    if (name == "bag") return ctx_.online->bag_loading() ? std::nullopt : std::optional(impl.items(ctx_.online->inventory(), bag_records_));
    if (name == "cart") return impl.items(ctx_.online->cart(), cart_records_);
    if (name == "storage") {
        return ctx_.online->storage_open() ? std::optional(impl.items(ctx_.online->storage(), storage_records_)) : std::nullopt;
    }
    if (name == "skills") return impl.skills();
    if (name == "party") return impl.party();
    if (name == "party_info") return impl.party_info();
    if (name == "companions") return impl.companions();
    if (name == "quests") return impl.quests();
    if (name == "nav") return impl.nav();
    if (name == "refine") return impl.refine();
    if (name == "dialog" || name == "shop") {
        observe_windows();
        return name == "dialog" ? impl.dialog() : impl.shop();
    }
    return std::nullopt;
}

Json SnapshotReader::query(const std::string& method, const Json& params, std::string& error) {
    const Impl impl{*this};
    error.clear();
    if (method == "query.resolve_name") return impl.resolve_name(params, error);
    if (method == "query.catalog") return impl.catalog(params, error);
    if (method == "query.path") return impl.path(params, error);
    if (method == "query.los") return impl.los(params, error);
    if (method == "query.route") return impl.route(params, error);
    if (method == "query.shop_quote") {
        observe_windows();
        return impl.shop_quote(params, error);
    }
    error = "Unsupported: " + method;
    return {};
}

} // namespace client::game_api
