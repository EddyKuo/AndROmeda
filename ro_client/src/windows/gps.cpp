#include "windows/gps.hpp"

#include "windows/gps_services.hpp"

#include <algorithm>
#include <array>
#include <cctype>
#include <cstdlib>
#include <map>

namespace {

// rathena unit.cpp unit_walktoxy: a walk request over battle_config
// max_walk_path cells (conf/battle/client.conf: 17) is refused, and with
// OFFICIAL_WALKPATH one over 14 cells needs a straight line. GPS asks for at
// most 14 cells at a time.
constexpr std::size_t piece_cells = 14;
// 推論 (this client's own timings, not from a reference): ask for the next
// piece no more often than every 300 ms, when the hero stopped or is 2 cells
// from the piece's end; give up after 8 s without moving a cell.
constexpr double resend_ms = 300, stuck_ms = 12000;
// A walk request the server has not answered with a move after this long
// (the hero stands where it was sent from) was refused: rathena sends
// nothing back (unit_walktoxy returns 0, clif_parse_WalkToXY ignores it).
constexpr double refuse_ms = 900;
constexpr int max_shrink = 3; // pieces of 14, 7, 3, 1 cells
constexpr int piece_end_cells = 2;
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
    navi.allow = [this](const WorldInfoDb::Link& link) { return usable_link(link) && !banned_.contains(link.id); };
    return navi.start(db, map, cell, navi.target_map(), navi.target_x(), navi.target_y(), true, navi.display());
}

bool Gps::start(Navigator& navi, const WorldInfoDb& db, const std::string& map, ro::GridPoint cell, double now_ms) {
    if (!navi.active()) {
        say("GPS：請先在導航視窗選目的地");
        return false;
    }
    banned_.clear();
    const auto target = navi.display();
    if (!replan(navi, db, map, cell)) {
        navi.allow = {};
        say("GPS：找不到前往 " + target + " 的路線");
        return false;
    }
    phase_ = Phase::walking;
    map_ = normalize_map(map);
    sent_.reset();
    shrink_ = side_ = 0;
    at_portal_ms_ = -1, portal_try_ = 0;
    sent_ms_ = -1e12;
    moved_ms_ = now_ms;
    last_cell_ = cell;
    near_ms_ = unreachable_ms_ = -1;
    talk_npc_ = 0;
    stage_ = 0;
    pending_.reset();
    set_status("GPS：出發");
    say("GPS：出發，目的地 " + navi.display());
    ++version;
    return true;
}

void Gps::stop(Navigator& navi, const std::string& message) {
    if (phase_ == Phase::off) return;
    phase_ = Phase::off;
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
    talk_npc_ = 0;
    stage_ = 0;
    pending_.reset();
    sent_.reset();
    near_ms_ = -1;
    moved_ms_ = view.now_ms;
    if (!replan(navi, db, normalize_map(view.map), view.cell)) {
        stop(navi, "GPS：" + reason + "，也找不到其他路線，GPS 已停止");
        return;
    }
    say("GPS：" + reason + "，改走別的路");
    ++version;
}

void Gps::on_dialog(const Dialog& dialog) {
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
        stop(navi, "GPS：對話視窗被關掉，GPS 已停止");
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
            stop(navi, "GPS：Zeny 不夠，沒辦法搭" + who_ + "，GPS 已停止");
        } else if (stage_ != 2) {
            skip_link(navi, db, view, who_ + "的對話結束了");
        }
        break; // after the destination without "zeny": wait for the warp
    }
    case Kind::input:
        stop(navi, "GPS：" + who_ + "要你輸入東西，請自己處理，GPS 已停止");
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

std::vector<Gps::Command> Gps::tick(Navigator& navi, const WorldInfoDb& db, const View& view) {
    std::vector<Command> out;
    if (phase_ == Phase::off) return out;
    if (view.dead) {
        stop(navi, "GPS：角色倒下了，GPS 已停止");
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
        map_ = map;
        sent_.reset();
        shrink_ = side_ = 0;
        at_portal_ms_ = -1, portal_try_ = 0;
        sent_ms_ = -1e12;
        moved_ms_ = now;
        near_ms_ = unreachable_ms_ = -1;
        last_cell_ = view.cell;
    }
    navi.update(db, map, view.cell);
    if (!navi.active() || navi.current() < 0) {
        stop(navi, "GPS：找不到路線，GPS 已停止");
        return out;
    }
    if (navi.arrived()) {
        stop(navi, "GPS：已抵達 " + navi.display());
        return out;
    }
    const bool talking = phase_ == Phase::talking || phase_ == Phase::warping;
    if (view.dialog_open && !hid && (!talking || view.dialog_npc != talk_npc_)) {
        stop(navi, "GPS：有其他對話視窗開著，GPS 已停止");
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
        // Moving again: the side step worked; go back to longer pieces one
        // step at a time (the wall may still be ahead).
        last_cell_ = hero, moved_ms_ = now;
        side_ = 0;
        if (shrink_ > 0 && sent_ && hero == *sent_) --shrink_;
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
                if (!replan(navi, db, map, hero)) stop(navi, "GPS：找不到其他路線，GPS 已停止");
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
    const auto& path = navi.walk(*view.gat, hero, db);
    // Beside a portal (on a cell the client's .gat may not join to it):
    // try the portal cells below instead of giving up.
    const bool portal_step = navi.current() + 1 < int(navi.steps().size()) && step.type < 201;
    const bool near_portal = portal_step && cells_between(int(hero.x), int(hero.y), step.x, step.y) <= 3;
    if (path.empty() && !near_portal) {
        // No path from here (or the hero stands outside the map's cells).
        if (unreachable_ms_ < 0) unreachable_ms_ = now;
        if (now - unreachable_ms_ > 3000) stop(navi, "GPS：走不到下一個地點，GPS 已停止");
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
            if (shrink_ < max_shrink) ++shrink_;
            else ++side_;
            sent_.reset();
        }
        const bool waiting = sent_ && !view.walking && hero == sent_from_; // not answered yet
        std::optional<ro::GridPoint> target = path[std::min(path.size() - 1, piece_cells >> shrink_)];
        if (side_ > 0) target = side_step(*view.gat, hero, path[1], side_);
        const bool near_end = sent_ && cells_between(int(hero.x), int(hero.y), int(sent_->x), int(sent_->y)) <= piece_end_cells;
        const bool same_walk = sent_ && target && *sent_ == *target && view.walking;
        if (target && !waiting && now - sent_ms_ >= resend_ms && (!view.walking || near_end) && !same_walk) {
            out.push_back({Command::Kind::walk, *target});
            sent_ = *target;
            sent_from_ = hero;
            sent_ms_ = now;
        }
    } else if (portal_step) {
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
            const auto& [dx, dy] = around[std::size_t(portal_try_++) % around.size()];
            const int x = step.x + dx, y = step.y + dy;
            if (x >= 0 && y >= 0 && ro::GridPoint{std::uint32_t(x), std::uint32_t(y)} != hero) {
                const ro::GridPoint cell{std::uint32_t(x), std::uint32_t(y)};
                out.push_back({Command::Kind::walk, cell});
                sent_ = cell;
                sent_from_ = hero;
                sent_ms_ = now;
            }
        }
    }
    if (path.size() >= 2) at_portal_ms_ = -1;
    // The cells tried round a portal are counted per step, not per visit:
    // stepping off the portal cell and back must not start the list again.
    if (navi.current() != portal_step_) portal_step_ = navi.current(), portal_try_ = 0;
    if (now - moved_ms_ > stuck_ms) stop(navi, "GPS：卡住走不動，GPS 已停止");
    return out;
}

GpsPress gps_press(bool gps_active, bool armed, bool has_route) {
    if (gps_active) return GpsPress::pause;
    if (armed) return GpsPress::disarm;
    return has_route ? GpsPress::start : GpsPress::find;
}
