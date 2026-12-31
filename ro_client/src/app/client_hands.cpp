#include "app/client_hands.hpp"

#include "app/client_app.hpp"
#include "app/player_input.hpp"
#include "game_api/game_facts.hpp"
#include "windows/trait_panel.hpp"

#include <algorithm>
#include <utility>

namespace client {

using namespace game_api;

namespace {

constexpr double closing_ms = 5000; // own choice: how long another page may still take to come

// rathena clif_parse_RemoveOption: riding, the dragons and the mado are taken off before the cart.
constexpr std::uint32_t taken_off_first = 0x20 | 0x80000 | 0x800000 | 0x1000000 | 0x2000000 | 0x4000000 | 0x400000;
constexpr std::uint32_t warg_rider = 0x200000; // not touched by it: only its skill ends it

} // namespace

void ClientHands::forget() {
    (void)reader_.feed().read(cursor_);
    page_.text.clear();
    page_.options.clear();
    page_.npc = 0;
    page_done_ = trip_ = false;
    trip_npc_ = closing_ = 0;
}

void ClientHands::note_dialog(const ro::protocol::NpcDialog& packet) {
    using Kind = ro::protocol::NpcDialog::Kind;
    if (packet.npc != page_.npc || packet.kind == Kind::clear || (packet.kind == Kind::say && page_done_)) {
        page_.text.clear();
        page_.options.clear();
        page_.npc = packet.npc;
        page_done_ = false;
    }
    if (packet.kind == Kind::say) {
        if (!page_.text.empty()) page_.text += '\n';
        page_.text += packet.message;
        return;
    }
    if (packet.kind == Kind::clear) return;
    page_.options = packet.kind == Kind::menu ? packet.options : std::vector<std::string>{};
    page_done_ = true;
}

void ClientHands::clean_up() {
    auto& wi = app_.game_windows.world_info;
    if (trip_) {
        if (wi.gps.kafra()) trip_npc_ = wi.gps.kafra();
        if (wi.gps.active()) return;
        trip_ = false;
        wi.navi.stop();
        closing_ = trip_npc_, closing_until_ = now_ms() + closing_ms;
    }
    if (!closing_) return;
    if (now_ms() > closing_until_) {
        closing_ = 0;
    } else if (app_.npc_window.place.visible && app_.npc_window.npc() == closing_) {
        app_.npc_cancel(); // the script would hold the character until it is answered
    }
}

// --- what is there -------------------------------------------------------------

double ClientHands::now_ms() const { return double(SDL_GetTicks()); }

HeroNow ClientHands::hero() const {
    using namespace ro::protocol;
    HeroNow out;
    const auto& o = *app_.online;
    const auto& hero = app_.hero;
    out.ready = o.ready() && bool(app_.world.map);
    out.dead = o.dead();
    out.sitting = hero.sitting;
    out.casting = o.casts.contains(o.self());
    out.walking = hero.walking();
    out.manual = app_.hold_walk.held() || player_input::typing_now(app_.chat.typing, app_.typed_ms, now_ms()) || app_.game_windows.typing() || app_.amount_prompt.visible ||
                 app_.aiming.has_value();
    out.x = int(hero.cell.x), out.y = int(hero.cell.y);
    out.self = o.self();
    out.char_id = o.ticket().character.char_id;
    out.target = o.target();
    out.attack_range = o.attack_range();
    out.attack_motion_ms = int(o.sheet().get(sp_aspd));
    if (o.hero_combo.opened_ms >= 0) out.skill_from_ms = o.hero_combo.usable_from();
    out.sp = o.sheet().get(sp_sp);
    out.zeny = o.sheet().get(sp_zeny);
    out.weight = o.weight(), out.max_weight = o.max_weight();
    out.skill_points = int(o.sheet().get(sp_skill_point));
    out.room = o.room.id;
    out.map = normalize_map(app_.world.name);
    out.moves = o.map_moves;
    return out;
}

std::optional<UnitNow> ClientHands::unit(const std::string& key) const {
    const auto id = reader_.unit_id(key);
    return id ? unit_by_id(*id) : std::nullopt;
}

std::optional<UnitNow> ClientHands::unit_by_id(std::uint32_t id) const {
    auto& o = *app_.online;
    using Kind = UnitNow::Kind;
    UnitNow out;
    out.id = id;
    if (id == o.self()) {
        out.kind = Kind::player;
        out.x = int(app_.hero.cell.x), out.y = int(app_.hero.cell.y);
        out.alive = !o.dead();
        return out;
    }
    const auto found = o.actors().find(id);
    if (found == o.actors().end()) return std::nullopt;
    const auto& actor = found->second;
    const std::string_view kind = unit_kind(actor.info.kind, actor.info.char_id, actor.info.look.job);
    out.kind = kind == "monster"     ? Kind::monster
               : kind == "player"    ? Kind::player
               : kind == "npc"       ? Kind::npc
               : kind == "warp"      ? Kind::warp
               : kind == "companion" ? Kind::companion
                                     : Kind::other;
    out.x = int(actor.motion.cell.x), out.y = int(actor.motion.cell.y);
    out.alive = !actor.dying && !actor.motion.dead() && actor.info.state != ro::protocol::unit_dead;
    // The server tells a killed monster's HP a moment before it dies, and takes no more orders about it.
    if (out.kind == Kind::monster && actor.info.max_hp > 0 && actor.info.hp <= 0) out.alive = false;
    out.attackable = out.kind == Kind::monster || (out.kind == Kind::player && o.click_attacks_player(id, false));
    return out;
}

std::optional<FloorNow> ClientHands::floor_item(const std::string& key) const {
    const auto id = reader_.item_id(key);
    if (!id) return std::nullopt;
    auto& o = *app_.online;
    const auto found = o.items().find(*id);
    if (found == o.items().end()) return std::nullopt;
    const auto& item = found->second.info;
    return FloorNow{*id,         item.item_id,          int(item.at.x), int(item.at.y), item.amount,
                    o.refused.contains(*id), o.requested(*id)};
}

std::vector<ro::GridPoint> ClientHands::path(ro::GridPoint from, ro::GridPoint to) const {
    if (!app_.world.map) return {};
    const auto& gat = app_.world.map->altitude;
    if (from.x >= gat.width() || from.y >= gat.height() || to.x >= gat.width() || to.y >= gat.height()) return {};
    return gat.find_path(from, to);
}

bool ClientHands::walkable(ro::GridPoint cell) const {
    if (!app_.world.map) return false;
    const auto& gat = app_.world.map->altitude;
    return cell.x < gat.width() && cell.y < gat.height() && gat.tile(cell).walkable();
}

std::optional<SkillNow> ClientHands::skill(std::uint32_t id) const {
    const auto& skills = app_.online->skills();
    const auto found = id <= 0xffff ? skills.find(std::uint16_t(id)) : skills.end();
    if (found == skills.end()) return std::nullopt;
    const auto& entry = found->second;
    SkillNow out{entry.level, entry.target, entry.sp, entry.range, 0, entry.upgradable};
    for (const auto& cooling : app_.online->cooldowns.active(now_ms())) {
        if (cooling.kind == "global" || (cooling.kind == "skill" && cooling.id == id)) {
            out.ready_in_ms = std::max(out.ready_in_ms, cooling.left_ms);
        }
    }
    return out;
}

double ClientHands::item_ready_in_ms(std::uint32_t item_id) const {
    const auto& cooldowns = app_.online->cooldowns;
    const auto* delay = cooldowns.item_delay(item_id);
    double left = 0;
    for (const auto& cooling : cooldowns.active(now_ms())) {
        const bool same = cooling.kind == "item"     ? cooling.id == item_id
                          : cooling.kind == "status" ? delay && !delay->status.empty() && cooling.status == delay->status
                                                     : false;
        if (same) left = std::max(left, cooling.left_ms);
    }
    return left;
}

const Items& ClientHands::bag() const { return app_.online->inventory(); }
const Items& ClientHands::cart_items() const { return app_.online->cart(); }
const Items& ClientHands::storage_items() const { return app_.online->storage(); }

StorageNow ClientHands::storage() const {
    const auto& o = *app_.online;
    const auto count = o.storage_count();
    return {o.storage_open(), std::string_view(storage_kind(o.storage_name())) == "personal", count.amount, count.max};
}

CartNow ClientHands::cart() const {
    const auto count = app_.online->cart_count();
    return {app_.online->has_cart(), count.count, count.max_count, count.weight, count.max_weight};
}

DialogNow ClientHands::dialog() const {
    using Kind = DialogNow::Kind;
    using Wait = NpcWindow::Wait;
    const auto& window = app_.npc_window;
    DialogNow out;
    out.step = reader_.dialog_step();
    if (!window.place.visible) return out;
    out.open = true;
    out.npc = window.npc();
    switch (window.wait()) {
    case Wait::none: out.kind = Kind::waiting; break;
    case Wait::next: out.kind = Kind::next; break;
    case Wait::close: out.kind = Kind::close; break;
    case Wait::menu: out.kind = Kind::menu; break;
    case Wait::number: out.kind = Kind::number; break;
    case Wait::text: out.kind = Kind::text; break;
    }
    if (out.kind == Kind::menu) out.options = window.options();
    if (out.npc == page_.npc) {
        out.server_text = page_.text;
        if (out.kind == Kind::menu) out.server_options = page_.options;
    }
    return out;
}

std::optional<RoomNow> ClientHands::npc_room(std::uint32_t id) const {
    for (const auto& [owner, sign] : app_.online->room_signs) {
        if (sign.id == id && is_npc_id(owner)) return RoomNow{id, sign.type == 0};
    }
    return std::nullopt;
}

PartyNow ClientHands::party() const {
    const auto& o = *app_.online;
    PartyNow out;
    if (o.party_invite) out.invitation = o.party_invite->party_name;
    if (!o.party.joined()) return out;
    out.name = o.party.name;
    if (const auto& options = o.social.party_options; options.known) {
        out.exp = options.exp == 1;
        out.items = options.pickup && options.division;
    }
    for (const auto& [account, member] : o.party.members) {
        out.members.push_back(member.info.name);
        if (account == o.self()) out.leader = member.info.leader;
    }
    return out;
}

ShopNow ClientHands::shop() const {
    using Mode = ShopWindow::Mode;
    const auto& window = app_.shop;
    ShopNow out;
    if (!window.place.visible || app_.vend_role != 0 || window.mode() == Mode::none) {
        const auto *market = app_.online->shops_inv.market(), *barter = app_.online->shops_inv.barter();
        if (!market && !barter) return out;
        out.open = true;
        out.key = reader_.shop_key();
        out.revision = reader_.shop_revision();
        out.mode = barter ? "barter" : "buy";
        if (barter) {
            for (const auto& item : barter->items) {
                ShopNow::Barter row{item.shop_index, item.item_id, item.price, item.stock, {}};
                for (const auto& cost : item.currencies) row.cost.push_back({cost.item_id, cost.amount, int(cost.refine)});
                out.barter.push_back(std::move(row));
            }
            return out;
        }
        for (const auto& item : market->items) out.buy.push_back({item.item_id, item.price});
        return out;
    }
    out.open = true;
    out.key = reader_.shop_key();
    out.revision = reader_.shop_revision();
    out.mode = window.mode() == Mode::choose ? "choose" : window.mode() == Mode::buy ? "buy" : "sell";
    for (const auto& row : window.rows()) {
        if (window.mode() == Mode::buy) out.buy.push_back({row.item_id, row.price});
        else if (window.mode() == Mode::sell) out.sell[row.index] = row.price;
    }
    return out;
}

RefineNow ClientHands::refine() const {
    const auto& data = app_.online->mail_refine;
    const auto& state = data.refine_state;
    RefineNow out;
    out.open = state.open;
    out.cannot_refine = state.cannot_refine;
    out.lists = data.refine_lists;
    if (!state.open || !state.index || !bag().contains(*state.index)) return out; // also when it broke
    out.index = state.index;
    out.blessing = state.blessing;
    for (const auto& one : state.materials) out.materials.push_back({one.item_id, one.zeny});
    return out;
}

OrderNow ClientHands::order() const {
    const auto& o = *app_.online;
    const auto& orders = o.orders();
    return {orders.given, orders.sent, orders.casts, o.pickup_target(), o.ground_skill_pending(), orders.chase_given_up};
}

TimeNow ClientHands::server_time() const {
    const auto& clock = app_.online->server_clock;
    return {clock.asked(), clock.answered()};
}

NavNow ClientHands::navigation() const {
    const auto& gps = app_.game_windows.world_info.gps;
    using From = Gps::End;
    using To = NavNow::End;
    NavNow out;
    out.active = gps.active();
    out.message = gps.last_message();
    if (out.active && gps.retargeted(app_.game_windows.world_info.navi)) {
        out.active = false;
        out.end = To::stopped;
        return out;
    }
    switch (gps.end()) {
    case From::none: out.end = To::none; break;
    case From::arrived: out.end = To::arrived; break;
    case From::no_route: out.end = To::no_route; break;
    case From::budget: out.end = To::budget; break;
    case From::stuck: out.end = To::stuck; break;
    case From::service: out.end = To::service; break;
    case From::dialog: out.end = To::dialog; break;
    case From::dead: out.end = To::dead; break;
    case From::stopped: out.end = To::stopped; break;
    }
    return out;
}

bool ClientHands::route_exists(const std::string& map, int x, int y, std::int64_t max_zeny) const {
    const auto& wi = app_.game_windows.world_info;
    Navigator scratch;
    scratch.gat_of = wi.navi.gat_of;
    scratch.allow = [max_zeny](const WorldInfoDb::Link& link) { return Gps::affordable_link(link, max_zeny); };
    return scratch.start(wi.db, normalize_map(app_.world.name), app_.hero.cell, normalize_map(map), x > 0 ? x : -1,
                         y > 0 ? y : -1, true, map);
}

std::optional<WarpMenuNow> ClientHands::warp_menu() const {
    const auto& window = app_.npc_window;
    if (!window.place.visible || window.npc() != coverage::warp_menu_id || window.wait() != NpcWindow::Wait::menu) {
        return std::nullopt;
    }
    return WarpMenuNow{app_.online->extras.warp_maps()}; // the codes, not the titles the menu shows
}

std::optional<ItemPickNow> ClientHands::item_pick() const {
    const auto& list = app_.online->window_data.pick_list;
    if (list.kind == ItemPick::Kind::none) return std::nullopt;
    ItemPickNow out{pick_kind(list.kind), {}};
    for (const auto& row : list.rows) out.indexes.push_back(row.index);
    return out;
}

std::optional<MakeNow> ClientHands::make_list() const {
    const auto& list = app_.online->equip_misc.make;
    if (list.kind == MakeList::Kind::none) return std::nullopt;
    return MakeNow{make_kind(list.kind), list.items};
}

CompanionNow ClientHands::companion(const std::string& which) const {
    const auto& data = app_.online->window_data;
    const auto percent = [](std::int64_t hp, std::int64_t max) { return max > 0 ? int(hp * 100 / max) : 0; };
    if (which == "pet") return {data.pet.known, true, false, data.pet.gid, 100};
    if (which == "homunculus") {
        constexpr std::uint8_t resting = 0x2, alive = 0x4;
        const auto& h = data.homun;
        return {h.known, (h.flags & alive) != 0, (h.flags & resting) != 0, h.gid, percent(h.hp, h.max_hp)};
    }
    const auto& m = data.merc;
    return {m.known, m.hp > 0, false, m.gid, percent(m.hp, m.max_hp)};
}

std::optional<int> ClientHands::item_weight(std::uint32_t item_id) const {
    const auto* facts = reader_.catalog().item(item_id);
    return facts ? std::optional(facts->weight) : std::nullopt;
}

std::optional<int> ClientHands::item_slots(std::uint32_t item_id) const {
    const auto* facts = reader_.catalog().item(item_id);
    return facts ? std::optional(facts->slots) : std::nullopt;
}

std::string ClientHands::item_name(std::uint32_t item_id) const {
    const auto shown = app_.db ? app_.db->item_appearance(item_id) : std::nullopt;
    if (shown && !shown->display_name.empty()) return shown->display_name;
    const auto* facts = reader_.catalog().item(item_id);
    return !facts ? std::string{} : facts->name.empty() ? facts->aegis : facts->name;
}

bool ClientHands::quest_item(std::uint32_t item_id) const {
    const auto name = item_name(item_id);
    return std::ranges::any_of(app_.online->window_data.quests, [&](const auto& entry) {
        const auto* info = app_.game_windows.quest_db.find(entry.first);
        return info && quest_text_names(info->title + "\n" + info->summary + "\n" + info->description, item_id, name);
    });
}

std::optional<Hands::StatNow> ClientHands::stat(std::uint16_t id) const {
    using namespace ro::protocol;
    const auto& sheet = app_.online->sheet();
    const auto now = [&](std::uint16_t cost, std::uint16_t points) {
        return StatNow{int(sheet.get(id)), int(sheet.get(cost)), int(sheet.get(points))};
    };
    if (id >= sp_str && id <= sp_luk) return now(std::uint16_t(sp_ustr + (id - sp_str)), sp_status_point);
    if (!trait_panel::is_trait(id) || !trait_panel::known(sheet)) return std::nullopt;
    return now(std::uint16_t(trait_panel::sp_upow + (id - trait_panel::sp_pow)), trait_panel::sp_trait_point);
}

bool ClientHands::mounted() const { return (app_.online->self_state.option & taken_off_first) != 0; }
bool ClientHands::falcon() const { return (app_.online->self_state.option & 0x10) != 0; } // rathena OPTION_FALCON
bool ClientHands::halter_mounted() const {
    return app_.online->all_riding(app_.online->self()) || (app_.online->self_state.option & warg_rider) != 0;
}

std::vector<GameEvent> ClientHands::evidence() { return reader_.feed().read(cursor_); }

// --- what is done --------------------------------------------------------------

void ClientHands::walk(ro::GridPoint cell) { app_.online->request_move(cell, app_.hero); }
void ClientHands::set_sitting(bool sit) { app_.online->set_sitting(sit, app_.hero); }
void ClientHands::attack(std::uint32_t unit) { app_.online->attack(unit, app_.hero); }
void ClientHands::stop_attack() { app_.online->stop_attack(); }
void ClientHands::cast_unit(std::uint16_t skill, std::uint16_t level, std::uint32_t unit) {
    app_.online->use_skill(skill, unit, app_.hero, app_.world, level);
}
void ClientHands::cast_ground(std::uint16_t skill, std::uint16_t level, ro::GridPoint cell) {
    app_.online->use_skill_ground(skill, cell, app_.hero, app_.world, level);
}
void ClientHands::drop_approach() { app_.online->drop_approach(); }
void ClientHands::use_item(std::uint16_t index, std::uint32_t unit, std::optional<ro::GridPoint> cell) {
    // The server answers with the skill of the item at once; what comes later is not for this one.
    static constexpr double answer_ms = 3000;
    app_.item_aim.reset();
    if (unit || cell) app_.item_aim = ClientApp::ItemAim{unit, cell, now_ms() + answer_ms};
    app_.online->use_item(index);
}
void ClientHands::pick_up(std::uint32_t item) { app_.online->pick_up(item, app_.hero, app_.world); }
void ClientHands::equip(std::uint16_t index) { app_.online->equip(index); }
void ClientHands::unequip(std::uint16_t index) { app_.online->unequip(index); }
void ClientHands::dismount() { app_.online->remove_option(); }

void ClientHands::answer_warp(std::optional<std::size_t> choice) {
    app_.online->extras.choose(coverage::warp_menu_id, choice ? std::uint8_t(*choice + 1) : std::uint8_t(0xff));
    app_.npc_window.reset();
}

void ClientHands::answer_pick(std::optional<std::uint16_t> index) {
    auto& data = app_.online->window_data;
    const auto& rows = data.pick_list.rows;
    const auto row = std::ranges::find_if(rows, [&](const auto& r) { return index && r.index == *index; });
    data.pick(row == rows.end() ? std::nullopt : std::optional(std::size_t(row - rows.begin())));
}

void ClientHands::answer_make(std::optional<std::uint32_t> item) {
    app_.online->equip_misc.answer_make(item.value_or(0xffffffffu));
}

void ClientHands::respawn() { app_.online->respawn(); }

bool ClientHands::navigate(const std::string& map, int x, int y, std::int64_t max_zeny) {
    auto& wi = app_.game_windows.world_info;
    if (wi.gps.active()) wi.gps.stop(wi.navi, {});
    const auto here = normalize_map(app_.world.name), to = normalize_map(map);
    // 0, 0: anywhere on the map.
    max_zeny = Gps::fare(wi.navi, wi.db, here, app_.hero.cell, to, x > 0 ? x : -1, y > 0 ? y : -1, max_zeny);
    if (!wi.navi.start(wi.db, here, app_.hero.cell, to, x > 0 ? x : -1, y > 0 ? y : -1, true, to)) return false;
    if (!wi.gps.start(wi.navi, wi.db, here, app_.hero.cell, now_ms(), max_zeny)) {
        wi.navi.stop();
        return false;
    }
    trip_ = true;
    trip_npc_ = closing_ = 0;
    return true;
}

void ClientHands::stop_navigation() {
    auto& wi = app_.game_windows.world_info;
    if (wi.gps.active()) wi.gps.stop(wi.navi, "GPS：外掛的行程已停止");
    clean_up();
}

void ClientHands::talk(std::uint32_t npc) {
    closing_ = 0;
    app_.online->talk(npc);
}

// The script goes on after a "next", so closing takes as many pages as it still has (clean_up()). Behind a close button
// there are none: what the same NPC opens then is a new window ("close2; select(...)"), and the menu in it is a question.
void ClientHands::dialog_close() {
    const bool over = app_.npc_window.wait() == NpcWindow::Wait::close;
    closing_ = over ? 0 : app_.npc_window.npc(), closing_until_ = now_ms() + closing_ms;
    app_.npc_cancel();
}

void ClientHands::dialog_next() {
    closing_ = 0;
    app_.online->dialog_next(app_.npc_window.npc());
    app_.npc_window.answered();
}

void ClientHands::dialog_choose(std::size_t option) {
    closing_ = 0;
    const auto npc = app_.npc_window.npc();
    app_.online->dialog_choose(npc, std::uint8_t(option + 1));
    app_.npc_window.answered();
    if (CoverageExtras::owns_dialog(npc)) app_.npc_window.reset(); // no reply follows
}

void ClientHands::dialog_number(std::int32_t value) {
    closing_ = 0;
    app_.online->dialog_number(app_.npc_window.npc(), value);
    app_.npc_window.answered();
    SDL_StopTextInput(app_.window);
}

void ClientHands::dialog_text(const std::string& text) {
    closing_ = 0;
    app_.online->dialog_text(app_.npc_window.npc(), text);
    app_.npc_window.answered();
    SDL_StopTextInput(app_.window);
}

void ClientHands::room_enter(std::uint32_t room) { app_.online->room_enter(room); }
void ClientHands::room_leave() { app_.online->room_exit(); }

void ClientHands::party_create(const std::string& name) { app_.online->party_create(name); }
void ClientHands::party_share(bool evenly, std::optional<bool> items) {
    auto& social = app_.online->social;
    const auto& now = social.party_options;
    social.set_party_options(evenly ? 1 : 0, items.value_or(now.pickup), items.value_or(now.division));
}
void ClientHands::party_invite(const std::string& name) { app_.online->party_invite_player(name); }
void ClientHands::party_answer(bool join) { app_.online->party_answer(join); }
void ClientHands::party_leave() { app_.online->party_leave(); }

void ClientHands::shop_open(bool sell) { app_.online->shop_choose(app_.shop.npc(), sell); }
void ClientHands::shop_buy(const std::vector<ro::protocol::BuyOrder>& orders) {
    auto& stores = app_.online->shops_inv;
    if (app_.shop.place.visible || !stores.market()) return app_.online->shop_buy(orders);
    std::vector<std::pair<std::uint32_t, std::int32_t>> items;
    for (const auto& order : orders) items.push_back({order.item_id, order.amount});
    stores.buy_and_close(items);
}
void ClientHands::shop_sell(const std::vector<ro::protocol::SellOrder>& orders) { app_.online->shop_sell(orders); }

void ClientHands::shop_close() {
    using Mode = ShopWindow::Mode;
    auto& stores = app_.online->shops_inv;
    if (!app_.shop.place.visible && (stores.market() || stores.barter())) return stores.close_store();
    if (app_.shop.mode() == Mode::buy || app_.shop.mode() == Mode::sell) app_.online->shops_inv.npc_trade_quit();
    app_.shop.close();
}

void ClientHands::barter_buy(const std::vector<std::pair<std::uint32_t, std::uint32_t>>& rows) {
    app_.online->shops_inv.barter_rows(rows);
}
void ClientHands::refine_put(std::uint16_t index) { app_.online->mail_refine.refine_select(index); }
void ClientHands::refine_do(std::uint16_t index, std::uint32_t material, int blessings) {
    app_.online->mail_refine.refine(index, material, std::uint8_t(blessings));
}
void ClientHands::refine_close() { app_.online->mail_refine.refine_close(); }
void ClientHands::insert_card(std::uint16_t card, std::uint16_t gear) { app_.online->window_data.insert_card(card, gear); }

void ClientHands::move_item(Move way, std::uint16_t index, std::uint32_t amount) {
    auto& o = *app_.online;
    switch (way) {
    case Move::bag_to_storage: o.storage_put(index, amount); break;
    case Move::storage_to_bag: o.storage_take(index, amount); break;
    case Move::cart_to_storage: o.cart_to_storage(index, amount); break;
    case Move::storage_to_cart: o.storage_to_cart(index, amount); break;
    case Move::bag_to_cart: o.cart_put(index, amount); break;
    case Move::cart_to_bag: o.cart_take(index, amount); break;
    }
}

void ClientHands::storage_close() { app_.online->storage_close(); }

BankNow ClientHands::bank() const {
    const auto& w = app_.online->world_info;
    return {w.bank_known, w.bank_money, w.bank_answers, w.bank_reason, w.bank_looked};
}
void ClientHands::bank_look() { app_.online->world_info.bank_look(); }
void ClientHands::bank_deposit(std::int32_t zeny) { app_.online->world_info.bank_deposit(zeny); }
void ClientHands::bank_withdraw(std::int32_t zeny) { app_.online->world_info.bank_withdraw(zeny); }
void ClientHands::raise_stat(std::uint16_t id) { app_.online->status_up(id); }
void ClientHands::raise_skill(std::uint16_t id) { app_.online->upgrade_skill(id); }

void ClientHands::feed(const std::string& which) {
    if (which == "pet") app_.online->window_data.pet_command(1);
    else app_.online->window_data.homun_command(1);
}

void ClientHands::dismiss_mercenary() {
    auto& data = app_.online->window_data;
    // As the button of its window: 2 ends the contract, and the server says nothing about it.
    data.merc_command(2);
    data.merc = {};
    ++data.merc_version;
}

void ClientHands::companion_attack(const std::string& which, std::uint32_t unit) {
    app_.online->companions.attack(which == "mercenary" ? CompanionData::merc : CompanionData::homun, unit);
}

} // namespace client
