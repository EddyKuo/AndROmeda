#include "windows/gps.hpp"

#include "windows/gps_services.hpp"
#include "windows/price_text.hpp"

#include <algorithm>
#include <array>
#include <cctype>
#include <cstdlib>
#include <map>
#include <utility>

namespace {

// rathena unit.cpp unit_walktoxy: a walk request over battle_config
// max_walk_path cells (conf/battle/client.conf: 17) is refused, and with
// OFFICIAL_WALKPATH one over 14 cells needs a straight line. The server counts
// from the cell it has the hero on, which is up to two behind the one the client
// shows him on while he walks (seen in --walk-trace, 2026-12-26): GPS asks for at
// most 12 cells at a time.
constexpr std::size_t piece_cells = 12, server_cells = 14;
// 推論 (this client's own timings, not from a reference): ask for the next
// piece no more often than every 300 ms, when the hero stopped or is 5 cells
// from the piece's end (2 when the pieces are short); give up after 12 s without
// moving a cell. 5 cells are 750 ms at the usual speed: with 2, a slow computer
// (a dozen clients at once) sent the next piece after the hero had stopped.
constexpr double resend_ms = 300, stuck_ms = 12000;
// A walk request the server has not answered with a move after this long
// (the hero stands where it was sent from) was refused: rathena sends
// nothing back (unit_walktoxy returns 0, clif_parse_WalkToXY ignores it).
constexpr double refuse_ms = 900;
constexpr int max_shrink = 3; // pieces of 12, 6, 3, 1 cells
// 推論: after a refusal the short pieces last this many cells. Longer ones too soon let the server walk another way
// round than the client thinks, back and forth beside the wall.
constexpr int careful_cells = 6;
constexpr int piece_end_cells = 5, short_piece_end_cells = 2;
// 推論: talk when 4 cells from the Kafra (rathena npc.cpp npc_checknear
// allows AREA_SIZE 14; walking up close looks like a player). A Navi_Link
// Kafra must stand within 6 cells of the link's cell; 8 cells from it with
// none in sight for 2 s means she is not on this server (twRO's table has
// Kafras rathena does not, e.g. prontera 248,42).
constexpr int talk_cells = 4, kafra_spot_cells = 6, look_cells = 8;
constexpr double look_ms = 2000;
// 推論: answer each page after 300 ms (so the window can be seen); wait 5 s
// for the first page and 8 s for the next packet or the warp after an answer.
constexpr double answer_ms = 300, first_page_ms = 5000, warp_ms = 8000;
// 推論: no service script GPS drives asks more than two menus (Sea Captain:
// "Go to Amatsu", then "All Aboard!", cities/amatsu.txt:27, :96); a fourth
// one means GPS is lost in a script it does not know.
constexpr int max_menus = 3;

int cells_between(int x1, int y1, int x2, int y2) { return std::max(std::abs(x1 - x2), std::abs(y1 - y2)); }

std::string lower(std::string s) {
    for (auto& c : s) c = char(std::tolower(static_cast<unsigned char>(c)));
    return s;
}

std::string trim(std::string s) {
    while (!s.empty() && std::isspace(static_cast<unsigned char>(s.back()))) s.pop_back();
    std::size_t at = 0;
    while (at < s.size() && std::isspace(static_cast<unsigned char>(s[at]))) ++at;
    return s.substr(at);
}

} // namespace

const char* Gps::phase_name(Phase phase) {
    switch (phase) {
    case Phase::off: return "off";
    case Phase::walking: return "walking";
    case Phase::kafra_walk: return "kafra_walk";
    case Phase::talking: return "talking";
    case Phase::warping: return "warping";
    }
    return "off";
}

std::string Gps::kafra_menu_name(const std::string& raw) {
    // functions_kafras.txt F_KafTele: the menu name -> the warp map.
    static const std::map<std::string, std::string> names{
        {"aldebaran", "Al De Baran"},
        {"alberta", "Alberta"},
        {"comodo", "Comodo"},
        {"cmd_fild07", "Comodo Pharos Beacon"},
        {"geffen", "Geffen"},
        {"izlude", "Izlude"},
        {"yuno", "Juno"},
        {"mjolnir_02", "Mjolnir Dead Pit"},
        {"morocc", "Morocc"},
        {"gef_fild10", "Orc Dungeon"},
        {"payon", "Payon"},
        {"prontera", "Prontera"},
        {"umbala", "Umbala"},
    };
    const auto found = names.find(normalize_map(raw));
    return found == names.end() ? std::string{} : found->second;
}

int Gps::destination_option(const std::vector<std::string>& options, const std::vector<std::string>& shown,
                            const std::string& map, const std::string& display) {
    // F_KafSet: @wrpC$[i] = @wrpD$[i] + " -> " + @wrpP[i] + " z".
    const auto name = lower(kafra_menu_name(map));
    for (std::size_t i = 0; i < options.size(); ++i) {
        const auto arrow = options[i].find(" -> ");
        if (!name.empty() && lower(trim(options[i].substr(0, arrow))) == name) return int(i);
    }
    if (display.empty()) return -1;
    for (std::size_t i = 0; i < shown.size(); ++i) {
        const auto& s = shown[i];
        if (!s.starts_with(display)) continue;
        const auto rest = s.substr(display.size());
        if (rest.empty() || rest[0] == ' ' || rest[0] == '-') return int(i);
    }
    return -1;
}

int Gps::teleport_option(const std::vector<std::string>& options, const std::vector<std::string>& shown) {
    for (std::size_t i = 0; i < options.size(); ++i) {
        if (trim(options[i]) == "Use Teleport Service") return int(i); // F_Kafra .@K_Menu0$
    }
    for (std::size_t i = 0; i < shown.size(); ++i) {
        if (shown[i].find("使用傳送服務") != std::string::npos) return int(i); // tools/twro_text/tables/kafra.tsv
    }
    return -1;
}

bool Gps::is_kafra(const std::string& name) {
    return name.find("Kafra") != std::string::npos || name.find("卡普拉") != std::string::npos;
}

bool Gps::usable_link(const WorldInfoDb::Link& link) {
    if (link.type == 200) return true;
    // Navi_Link type 204 with a Kafra label: the Kafra teleport links
    // (world_info.tsv: "卡普拉 職員" prontera 146,89 -> izlude 128,98, ...).
    if (is_kafra(link.label)) return link.type == 204 && !kafra_menu_name(link.to_map).empty();
    // gps-services: a ship, the Eden Teleport Officer, ... whose menu names
    // the link's destination (windows/gps_services.cpp).
    if (link.type < 201 || link.type > 205) return false;
    const auto* service = gps_service(link.label);
    return service && gps_service_goes_to(*service, normalize_map(link.to_map));
}

bool Gps::affordable_link(const WorldInfoDb::Link& link, std::optional<std::int64_t> budget) {
    if (!usable_link(link)) return false;
    if (!budget || *budget > 0 || link.type == 200) return true;
    const auto* service = is_kafra(link.label) ? nullptr : gps_service(link.label);
    return service && service->free;
}

std::int64_t Gps::fare(const Navigator& like, const WorldInfoDb& db, const std::string& map, ro::GridPoint cell,
                       const std::string& to, int x, int y, std::int64_t budget) {
    constexpr std::size_t maps_saved = 2; // 推論: some minutes on foot, for the 600 to 1800 z of a Kafra
    if (budget <= 0) return 0;
    const auto steps = [&](std::int64_t most) -> std::optional<std::size_t> {
        Navigator navi;
        navi.gat_of = like.gat_of;
        navi.allow = [most](const WorldInfoDb::Link& link) { return affordable_link(link, most); };
        if (!navi.start(db, map, cell, to, x, y, true, to)) return std::nullopt;
        return navi.steps().size();
    };
    const auto on_foot = steps(0), paid = steps(budget);
    return paid && (!on_foot || *on_foot >= *paid + maps_saved) ? budget : 0;
}

int Gps::menu_option(const std::string& label, const std::string& map, const std::string& display,
                     const std::vector<std::string>& options, const std::vector<std::string>& shown, bool* destination) {
    if (destination) *destination = false;
    int at = -1;
    if (is_kafra(label)) {
        // F_KafTele's destination list, else F_Kafra's first menu.
        at = destination_option(options, shown, map, display);
        if (at < 0) return teleport_option(options, shown);
    } else {
        const auto* service = gps_service(label);
        if (!service) return -1;
        at = gps_service_destination(*service, normalize_map(map), display, options, shown);
        if (at < 0) return gps_service_go_on(*service, options);
    }
    if (destination) *destination = true;
    return at;
}

void Gps::set_status(std::string text) {
    if (text == status_) return;
    status_ = std::move(text);
    ++version;
}

void Gps::say(const std::string& text) {
    if (text.empty()) return;
    messages.push_back(text);
    last_message_ = text;
}

bool Gps::replan(Navigator& navi, const WorldInfoDb& db, const std::string& map, ro::GridPoint cell) {
    navi.allow = [this](const WorldInfoDb::Link& link) {
        if (!affordable_link(link, budget_) || banned_.contains(link.id)) return false;
        const auto price = prices_.find(link.id);
        return !budget_ || price == prices_.end() || price->second <= *budget_;
    };
    return navi.start(db, map, cell, navi.target_map(), navi.target_x(), navi.target_y(), true, navi.display());
}

bool Gps::start(Navigator& navi, const WorldInfoDb& db, const std::string& map, ro::GridPoint cell, double now_ms,
                std::optional<std::int64_t> budget) {
    if (!navi.active()) {
        say("GPS：請先在導航視窗選目的地");
        return false;
    }
    banned_.clear();
    goal_map_ = navi.target_map(), goal_x_ = navi.target_x(), goal_y_ = navi.target_y();
    budget_ = budget;
    over_budget_ = false;
    const auto target = navi.display();
    bool found = replan(navi, db, map, cell);
    if (!found && !prices_.empty()) {
        // Perhaps only for the prices: then she is asked again, and the trip ends for the money.
        prices_.clear();
        found = replan(navi, db, map, cell);
    }
    if (!found) {
        navi.allow = {};
        end_ = End::no_route;
        say("GPS：找不到前往 " + target + " 的路線");
        return false;
    }
    phase_ = Phase::walking;
    end_ = End::none;
    map_ = normalize_map(map);
    sent_.reset();
    shrink_ = side_ = careful_ = 0;
    at_portal_ms_ = -1, portal_try_ = 0;
    sent_ms_ = -1e12;
    moved_ms_ = now_ms;
    last_cell_ = cell;
    near_ms_ = unreachable_ms_ = -1;
    talk_npc_ = 0;
    stage_ = 0;
    portal_talk_ = false;
    passing_.clear();
    pending_.reset();
    set_status("GPS：出發");
    say("GPS：出發，目的地 " + navi.display());
    ++version;
    return true;
}

void Gps::stop(Navigator& navi, const std::string& message, End end) {
    if (phase_ == Phase::off) return;
    phase_ = Phase::off;
    end_ = end;
    navi.allow = {};
    status_.clear();
    sent_.reset();
    talk_npc_ = 0;
    stage_ = 0;
    pending_.reset();
    say(message);
    ++version;
}

void Gps::player_moved(Navigator& navi) {
    if (active()) stop(navi, "GPS：你自己移動了，GPS 已停止");
}

void Gps::skip_link(Navigator& navi, const WorldInfoDb& db, const View& view, const std::string& reason) {
    // The service failed: leave it out and plan round it (as a missing
    // Kafra); the dialog was already closed or cancelled by the caller.
    const int current = navi.current();
    if (current >= 0 && std::size_t(current) < navi.steps().size()) {
        const int link = navi.steps()[std::size_t(current)].link;
        if (link >= 0 && std::size_t(link) < db.links.size()) banned_.insert(db.links[std::size_t(link)].id);
    }
    phase_ = Phase::walking;
    portal_talk_ = false;
    talk_npc_ = 0;
    stage_ = 0;
    pending_.reset();
    sent_.reset();
    near_ms_ = -1;
    moved_ms_ = view.now_ms;
    if (!replan(navi, db, normalize_map(view.map), view.cell)) {
        stop(navi, "GPS：" + reason + "，也找不到其他路線，GPS 已停止", over_budget_ ? End::budget : End::service);
        return;
    }
    say("GPS：" + reason + "，改走別的路");
    ++version;
}

void Gps::learn_prices(const Navigator& navi, const WorldInfoDb& db, const Dialog& menu) {
    const int link = navi.current() < 0 ? -1 : navi.steps()[std::size_t(navi.current())].link;
    if (link < 0 || std::size_t(link) >= db.links.size() || !is_kafra(label_)) return;
    const auto& from = db.links[std::size_t(link)].map;
    for (const auto& other : db.links) {
        if (other.type != 204 || other.map != from || !is_kafra(other.label)) continue;
        const int i = destination_option(menu.options, menu.shown, other.to_map, db.map_name(other.to_map));
        const auto price = i < 0 ? -1 : price_in_text(menu.options[std::size_t(i)]);
        if (price >= 0) prices_[other.id] = price;
    }
}

void Gps::on_dialog(const Dialog& dialog) {
    if (phase_ == Phase::walking) {
        if (!passing_.empty() && passing_.back().npc != dialog.npc) passing_.clear();
        passing_.push_back(dialog);
        return;
    }
    if ((phase_ != Phase::talking && phase_ != Phase::warping) || dialog.npc != talk_npc_) return;
    seen_dialog_ = true;
    switch (dialog.kind) {
    case Dialog::Kind::say: said_.push_back(dialog.message); break;
    case Dialog::Kind::clear: break;
    default:
        pending_ = dialog;
        pending_ms_ = -1; // stamped by the next tick
        break;
    }
}

std::vector<Gps::Command> Gps::drive_dialog(Navigator& navi, const WorldInfoDb& db, const View& view) {
    std::vector<Command> out;
    const double now = view.now_ms;
    if (pending_ && pending_ms_ < 0) pending_ms_ = now;
    if (!seen_dialog_ && now - talk_ms_ > first_page_ms) {
        skip_link(navi, db, view, who_ + "沒有回應");
        return out;
    }
    if (seen_dialog_ && !view.dialog_open && !pending_ && !closed_) {
        stop(navi, "GPS：對話視窗被關掉，GPS 已停止", End::dialog);
        return out;
    }
    // Nothing came after the last answer, and no warp: the script ended
    // without one (a quest it wants, a fee, a script GPS does not know).
    if (!pending_ && answered_ms_ >= 0 && now - answered_ms_ > warp_ms) {
        skip_link(navi, db, view, who_ + "沒有把你傳送過去");
        return out;
    }
    if (!pending_ || now - pending_ms_ < answer_ms) return out;
    const auto d = std::move(*pending_);
    pending_.reset();
    using Kind = Dialog::Kind;
    if (portal_talk_) {
        const bool pays = std::ranges::any_of(said_, [](const auto& line) { return lower(line).find("zeny") != std::string::npos; });
        if (pays || (d.kind != Kind::next && d.kind != Kind::close)) {
            stop(navi, "GPS：出口的 NPC 要你決定，請自己回答，GPS 已停止", End::dialog);
            return out;
        }
    }
    switch (d.kind) {
    case Kind::next:
        out.push_back({Command::Kind::next, {}, talk_npc_});
        answered_ms_ = now;
        break;
    case Kind::menu: {
        bool destination = false;
        const int i = menus_ < max_menus
                          ? menu_option(label_, destination_, destination_display_, d.options, d.shown, &destination)
                          : -1;
        if (i < 0) {
            // The script's own cancel (CZ_CHOOSE_MENU 0xff ends a select,
            // rathena clif_parse_NpcSelectMenu -> npc_scriptcont).
            out.push_back({Command::Kind::cancel_menu, {}, talk_npc_});
            closed_ = true;
            skip_link(navi, db, view, who_ + "的選單沒有" + destination_display_);
            break;
        }
        const auto* service = is_kafra(label_) ? nullptr : gps_service(label_);
        if (budget_ && destination && !(service && service->free)) {
            learn_prices(navi, db, d);
            auto price = price_in_text(d.options[std::size_t(i)]);
            for (const auto& line : said_) price = std::max(price, price_in_text(line));
            if (price < 0 || price > *budget_) {
                out.push_back({Command::Kind::cancel_menu, {}, talk_npc_});
                closed_ = true;
                over_budget_ = true;
                skip_link(navi, db, view, who_ + (price < 0 ? "沒有說要多少錢" : "的車資超過上限"));
                break;
            }
            *budget_ -= price;
        }
        out.push_back({Command::Kind::choose, {}, talk_npc_, i + 1});
        ++menus_;
        answered_ms_ = now;
        said_.clear(); // a "zeny" page counts only after the last answer
        if (destination) {
            stage_ = 2;
            phase_ = Phase::warping;
            set_status("GPS：傳送到" + destination_display_);
        } else {
            stage_ = std::max(stage_, 1);
            set_status(is_kafra(label_) ? "GPS：選擇傳送服務" : "GPS：和" + who_ + "對話");
        }
        break;
    }
    case Kind::close: {
        // ZC_CLOSE_DIALOG: the script waits for CZ_CLOSE_DIALOG (rathena
        // script.cpp buildin_close / close2 -> state CLOSE). After the
        // destination it is either a "not enough zeny" page (F_KafTele,
        // Fisk "I said 250 zeny!", cities/alberta.txt:207) or close2 before
        // the warp (Eden Teleport Officer, re/quests/eden/eden_common.txt:232;
        // the ships' "Have a nice trip~", re/cities/dewata.txt:40).
        out.push_back({Command::Kind::close, {}, talk_npc_});
        closed_ = true;
        answered_ms_ = now;
        bool zeny = false;
        for (const auto& line : said_) zeny = zeny || lower(line).find("zeny") != std::string::npos;
        if (stage_ == 2 && zeny) {
            stop(navi, "GPS：Zeny 不夠，沒辦法搭" + who_ + "，GPS 已停止", End::budget);
        } else if (stage_ != 2) {
            skip_link(navi, db, view, who_ + "的對話結束了");
        }
        break; // after the destination without "zeny": wait for the warp
    }
    case Kind::input:
        stop(navi, "GPS：" + who_ + "要你輸入東西，請自己處理，GPS 已停止", End::dialog);
        break;
    default: break;
    }
    return out;
}

std::optional<ro::GridPoint> Gps::side_step(const ro::GatMap& gat, ro::GridPoint hero, ro::GridPoint refused, int n) {
    // The cells one and two away in the eight directions, nearest first;
    // the n-th walkable one (counted round, so every retry tries another).
    static constexpr std::array<std::array<int, 2>, 16> around{{{1, 0}, {-1, 0}, {0, 1}, {0, -1}, {1, 1}, {-1, -1},
                                                               {1, -1}, {-1, 1}, {2, 0}, {-2, 0}, {0, 2}, {0, -2},
                                                               {2, 2}, {-2, -2}, {2, -2}, {-2, 2}}};
    std::vector<ro::GridPoint> open;
    for (const auto& [dx, dy] : around) {
        const int x = int(hero.x) + dx, y = int(hero.y) + dy;
        if (x < 0 || y < 0 || x >= int(gat.width()) || y >= int(gat.height())) continue;
        const ro::GridPoint cell{std::uint32_t(x), std::uint32_t(y)};
        if (cell != refused && gat.tile(cell).walkable()) open.push_back(cell);
    }
    if (open.empty()) return std::nullopt;
    return open[std::size_t(n - 1) % open.size()];
}

// The window belongs to the portal the hero walks into: next to it, and a script's page came from that NPC.
bool Gps::talks_at_portal(const Navigator& navi, const View& view) const {
    const auto& step = navi.steps()[std::size_t(navi.current())];
    return step.type == 200 && phase_ == Phase::walking && !passing_.empty() && passing_.back().npc == view.dialog_npc &&
           cells_between(int(view.cell.x), int(view.cell.y), step.x, step.y) <= talk_cells;
}

std::vector<Gps::Command> Gps::tick(Navigator& navi, const WorldInfoDb& db, const View& view) {
    std::vector<Command> out;
    if (phase_ == Phase::off) return out;
    if (view.dead) {
        stop(navi, "GPS：角色倒下了，GPS 已停止", End::dead);
        return out;
    }
    if (ordered() && navi.active() && retargeted(navi)) {
        // Arriving there would be told as arriving where the program wanted to go.
        stop(navi, "GPS：目的地改了，外掛的行程已停止");
        return out;
    }
    if (!view.ready || view.map.empty()) return out;
    const double now = view.now_ms;
    const auto map = normalize_map(view.map);
    bool hid = false;
    if (map != map_) {
        // A new map: the portal or the Kafra's / service NPC's warp worked.
        // A Kafra script ends with `warp ...; end;` (F_KafTele) and sends no
        // close, so only the window goes.
        if (phase_ == Phase::talking || phase_ == Phase::warping) {
            if (view.dialog_open && view.dialog_npc == talk_npc_) {
                out.push_back({Command::Kind::hide_window, {}, talk_npc_});
                hid = true;
            }
            phase_ = Phase::walking;
            talk_npc_ = 0;
            stage_ = menus_ = 0;
            answered_ms_ = -1;
            closed_ = false;
            pending_.reset();
        }
        portal_talk_ = false;
        passing_.clear();
        map_ = map;
        sent_.reset();
        shrink_ = side_ = careful_ = 0;
        at_portal_ms_ = -1, portal_try_ = 0;
        sent_ms_ = -1e12;
        moved_ms_ = now;
        near_ms_ = unreachable_ms_ = -1;
        last_cell_ = view.cell;
    }
    navi.update(db, map, view.cell);
    if (!navi.active() || navi.current() < 0) {
        stop(navi, "GPS：找不到路線，GPS 已停止", End::no_route);
        return out;
    }
    if (navi.arrived()) {
        stop(navi, "GPS：已抵達 " + navi.display(), retargeted(navi) ? End::stopped : End::arrived);
        return out;
    }
    if (view.dialog_open && !hid && talks_at_portal(navi, view)) {
        const auto& step = navi.steps()[std::size_t(navi.current())];
        phase_ = Phase::warping;
        portal_talk_ = seen_dialog_ = true;
        closed_ = false;
        talk_npc_ = view.dialog_npc;
        stage_ = 2, menus_ = 0;
        who_ = "出口的 NPC";
        label_.clear();
        destination_ = step.to_map;
        destination_display_ = db.map_name(step.to_map);
        said_.clear();
        pending_.reset();
        talk_ms_ = answered_ms_ = now;
        set_status("GPS：走進" + destination_display_ + "的出口");
        for (const auto& page : std::exchange(passing_, {})) on_dialog(page);
    }
    const bool talking = phase_ == Phase::talking || phase_ == Phase::warping;
    if (view.dialog_open && !hid && (!talking || view.dialog_npc != talk_npc_)) {
        stop(navi, "GPS：有其他對話視窗開著，GPS 已停止", End::dialog);
        return out;
    }
    if (talking) {
        auto more = drive_dialog(navi, db, view);
        out.insert(out.end(), more.begin(), more.end());
        return out;
    }
    const auto& step = navi.steps()[std::size_t(navi.current())];
    const ro::GridPoint hero = view.cell;
    if (hero != last_cell_) {
        // Moving again: the side step worked; back to long pieces once the
        // wall is some cells behind.
        behind_ = last_cell_;
        last_cell_ = hero, moved_ms_ = now;
        side_ = 0;
        if (careful_ > 0 && --careful_ == 0) shrink_ = 0;
    }

    if (step.type >= 201 && step.type <= 205) {
        // A Kafra Employee or another service NPC (gps_services.hpp).
        const bool kafra_step = is_kafra(step.label);
        const auto* service = kafra_step ? nullptr : gps_service(step.label);
        who_ = kafra_step ? std::string("卡普拉職員") : service ? std::string(service->who) : step.label;
        phase_ = Phase::kafra_walk;
        set_status("GPS：走向" + who_);
        const Npc* kafra = nullptr;
        int best = kafra_spot_cells + 1;
        for (const auto& npc : view.npcs) {
            if (kafra_step ? !is_kafra(npc.name) : !(service && gps_service_npc(*service, npc.name))) continue;
            const int d = cells_between(npc.x, npc.y, step.x, step.y);
            if (d < best) best = d, kafra = &npc;
        }
        if (kafra && cells_between(int(hero.x), int(hero.y), kafra->x, kafra->y) <= talk_cells) {
            phase_ = Phase::talking;
            portal_talk_ = false;
            talk_npc_ = kafra->id;
            stage_ = 0;
            menus_ = 0;
            pending_.reset();
            said_.clear();
            seen_dialog_ = closed_ = false;
            talk_ms_ = now;
            answered_ms_ = -1;
            label_ = step.label;
            destination_ = step.to_map;
            destination_display_ = db.map_name(step.to_map);
            set_status("GPS：和" + who_ + "對話");
            out.push_back({Command::Kind::talk, {}, kafra->id});
            return out;
        }
        if (!kafra && cells_between(int(hero.x), int(hero.y), step.x, step.y) <= look_cells) {
            if (near_ms_ < 0) near_ms_ = now;
            if (now - near_ms_ > look_ms) {
                if (step.link >= 0 && std::size_t(step.link) < db.links.size()) banned_.insert(db.links[std::size_t(step.link)].id);
                say("GPS：這裡沒有" + who_ + "，改走別的路");
                near_ms_ = -1;
                sent_.reset();
                if (!replan(navi, db, map, hero)) stop(navi, "GPS：找不到其他路線，GPS 已停止", End::no_route);
                return out;
            }
        } else {
            near_ms_ = -1;
        }
    } else {
        phase_ = Phase::walking;
        const bool last = navi.current() + 1 == int(navi.steps().size());
        set_status(last ? "GPS：走向目的地" : "GPS：走向" + db.map_name(step.to_map) + "的出口");
    }

    if (!view.gat) return out;
    // A step of one cell that was not answered: that cell is a wall on the server. Plan round it.
    if (sent_ && !view.walking && hero == sent_from_ && now - sent_ms_ >= refuse_ms && side_ == 0 &&
        cells_between(int(hero.x), int(hero.y), int(sent_->x), int(sent_->y)) == 1) {
        navi.refuse(*view.gat, *sent_);
        refused_ = *sent_;
    }
    const auto& path = navi.walk(*view.gat, hero, db);
    // Beside a portal (on a cell the client's .gat may not join to it):
    // try the portal cells below instead of giving up.
    const bool portal_step = navi.current() + 1 < int(navi.steps().size()) && step.type < 201;
    const bool near_portal = portal_step && cells_between(int(hero.x), int(hero.y), step.x, step.y) <= 3;
    if (path.empty() && !near_portal) {
        // No path from here (or the hero stands outside the map's cells).
        if (unreachable_ms_ < 0) {
            unreachable_ms_ = now;
            // Another room of the map the goal is on (prt_in): its rooms were not known when the trip was planned
            // from outside, they are now that it is loaded.
            if (navi.current() + 1 == int(navi.steps().size()) && replan(navi, db, map, hero)) return out;
        }
        if (now - unreachable_ms_ > 3000) stop(navi, "GPS：走不到下一個地點，GPS 已停止", End::no_route);
        return out;
    }
    unreachable_ms_ = -1;
    if (path.size() >= 2) {
        // The server ignored the last request: the hero has not left the
        // cell it was sent from. Ask for a shorter piece, and past one-cell
        // pieces a step to the side, so a wall only the server knows about
        // is walked round.
        const bool refused = sent_ && !view.walking && hero == sent_from_ && now - sent_ms_ >= refuse_ms;
        if (refused) {
            careful_ = careful_cells;
            if (shrink_ < max_shrink) ++shrink_;
            else ++side_;
            sent_.reset();
        }
        const bool waiting = sent_ && !view.walking && hero == sent_from_; // not answered yet
        // Not onto a cell an NPC stands on: rathena moves a character that stops there to a free cell beside it
        // (unit_walktoxy_timer, official_cell_stack_limit), which can be back where it came from.
        const auto taken = [&](ro::GridPoint c) {
            return std::ranges::any_of(view.npcs, [&](const Npc& n) { return n.x == int(c.x) && n.y == int(c.y); });
        };
        const bool near_end = sent_ && cells_between(int(hero.x), int(hero.y), int(sent_->x), int(sent_->y)) <=
                                           (shrink_ == 0 ? piece_end_cells : short_piece_end_cells);
        const bool asks = !waiting && now - sent_ms_ >= resend_ms && (!view.walking || near_end);
        std::size_t at = std::min(path.size() - 1, piece_cells >> shrink_);
        // The server looks for its own way to that cell, by other rules than ours, and one that gets longer than 14 cells
        // is refused. While the hero walks it still has him a cell behind.
        const auto too_long = [&](ro::GridPoint c) {
            const auto cells_from = [&](ro::GridPoint at) { // with the first one; none at all: refused too
                const auto cells = view.gat->find_path(at, c, ro::PathRules::rathena).size();
                return cells ? cells : server_cells + 2;
            };
            if (cells_from(hero) > server_cells + 1) return true;
            return view.walking && cells_between(int(behind_.x), int(behind_.y), int(hero.x), int(hero.y)) == 1 &&
                   cells_from(behind_) > server_cells + 1;
        };
        while (asks && at > 1 && ((at + 1 < path.size() && taken(path[at])) || too_long(path[at]) ||
                                  navi.enters_warp(*view.gat, hero, path[at]))) --at;
        if (at == 1 && path.size() > 2 && taken(path[1])) {
            navi.refuse(*view.gat, path[1]); // the next tick walks round it
            return out;
        }
        std::optional<ro::GridPoint> target = path[at];
        for (int i = 0; side_ > 0 && i < 16; ++i) {
            target = side_step(*view.gat, hero, refused_, side_ + i);
            if (!target || !taken(*target)) break;
        }
        const bool same_walk = sent_ && target && *sent_ == *target && view.walking;
        if (target && asks && !same_walk) {
            out.push_back({Command::Kind::walk, *target});
            sent_ = *target;
            sent_from_ = hero;
            sent_ms_ = now;
        }
    } else if (const auto inner = navi.inner_portal(); portal_step || inner) {
        // At the walkable cell nearest the portal and still on this map: the
        // portal cells are blocked in the client's .gat but may not be on the
        // server (gef_dun00 107,169: its 2,1 area starts a row past the
        // nearest cell the client allows). Ask for the portal cell and the
        // cells round it in turn; the server walks there if its map lets it.
        if (at_portal_ms_ < 0) at_portal_ms_ = now;
        if (now - at_portal_ms_ >= refuse_ms && now - sent_ms_ >= refuse_ms) {
            // The portal cell, then rings of 1 and 2 cells round it: twRO's
            // Navi_Link may place the portal a cell or two off the server's
            // warp area (gef_dun00 1F-2F: 105,167 against 107,169 2,1).
            static constexpr std::array<std::array<int, 2>, 25> around{
                {{0, 0},  {0, 1},   {0, -1}, {1, 0},  {-1, 0}, {1, 1},  {-1, -1}, {1, -1}, {-1, 1},
                 {0, 2},  {0, -2},  {2, 0},  {-2, 0}, {1, 2},  {-1, 2}, {1, -2},  {-1, -2}, {2, 1},
                 {2, -1}, {-2, 1},  {-2, -1}, {2, 2}, {-2, 2}, {2, -2}, {-2, -2}}};
            if (!inner && std::size_t(portal_try_) >= around.size()) {
                // A door of Navi_Link that this server does not have (morocc 204,287 to the Eden Group: rathena only
                // has the officer at 161,97). Nothing more to be tried here: another way, or the end.
                portal_try_ = 0;
                at_portal_ms_ = -1;
                skip_link(navi, db, view, "這裡的傳送點沒有反應");
                return out;
            }
            const auto& [dx, dy] = around[std::size_t(portal_try_++) % around.size()];
            // A portal back into this map (gef_tower 157,126) is not the step: the path ended at its cell.
            const int x = (inner ? int(inner->x) : step.x) + dx, y = (inner ? int(inner->y) : step.y) + dy;
            if (x >= 0 && y >= 0 && ro::GridPoint{std::uint32_t(x), std::uint32_t(y)} != hero) {
                const ro::GridPoint cell{std::uint32_t(x), std::uint32_t(y)};
                out.push_back({Command::Kind::walk, cell});
                sent_ = cell;
                sent_from_ = hero;
                sent_ms_ = now;
            }
        }
    } else if (path.size() == 1 && navi.current() + 1 == int(navi.steps().size())) {
        // The goal is behind a counter, and this is the cell nearest to it, if over 3 cells away (alberta_in 182,97).
        stop(navi, "GPS：已抵達 " + navi.display(), retargeted(navi) ? End::stopped : End::arrived);
        return out;
    }
    if (path.size() >= 2) at_portal_ms_ = -1;
    // The cells tried round a portal are counted per step, not per visit:
    // stepping off the portal cell and back must not start the list again.
    if (navi.current() != portal_step_) portal_step_ = navi.current(), portal_try_ = 0;
    if (now - moved_ms_ > stuck_ms) stop(navi, "GPS：卡住走不動，GPS 已停止", End::stuck);
    return out;
}

GpsPress gps_press(bool gps_active, bool armed, bool has_route) {
    if (gps_active) return GpsPress::pause;
    if (armed) return GpsPress::disarm;
    return has_route ? GpsPress::start : GpsPress::find;
}
