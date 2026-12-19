// gps (docs/3-features/35-movement/351-gps.md): the client side of the
// GPS step machine (windows/gps.hpp). Each frame it hands the machine what
// the hero and the NPC window look like, carries out its commands with the
// same calls a click would make (walk request, NPC click, next / menu /
// close answers), draws the status line under the minimap and reports the
// state for the MCP control (client_control.cpp).
#include "app/client_app.hpp"
#include "ui/minimap_column.hpp"

namespace client {

void ClientApp::gps_dialog(const ro::protocol::NpcDialog& packet) {
    auto& gps = game_windows.world_info.gps;
    if (!gps.active()) return;
    using In = ro::protocol::NpcDialog::Kind;
    using Out = Gps::Dialog::Kind;
    Gps::Dialog d;
    switch (packet.kind) {
    case In::say: d.kind = Out::say; break;
    case In::next: d.kind = Out::next; break;
    case In::close: d.kind = Out::close; break;
    case In::menu: d.kind = Out::menu; break;
    case In::clear: d.kind = Out::clear; break;
    default: d.kind = Out::input; break; // number / text
    }
    d.npc = packet.npc;
    d.message = packet.message;
    d.options = packet.options;
    // The options as the NPC window shows them (npc_dialog.cpp apply).
    for (const auto& option : packet.options) d.shown.push_back(twro_text.menu_option(option));
    gps.on_dialog(d);
}

void ClientApp::gps_player_moved() {
    auto& wi = game_windows.world_info;
    wi.gps.player_moved(wi.navi);
}

void ClientApp::run_gps() {
    auto& wi = game_windows.world_info;
    auto& gps = wi.gps;
    if (online && gps.active()) {
        Gps::View view;
        view.now_ms = double(SDL_GetTicks());
        view.map = world.name;
        view.cell = hero.cell;
        view.ready = online->ready() && bool(world.map);
        view.walking = hero.walking();
        view.dead = online->dead();
        view.gat = world.map ? &world.map->altitude : nullptr;
        using ro::protocol::UnitKind;
        for (const auto& [id, actor] : online->actors()) {
            const auto kind = UnitKind(actor.info.kind);
            if (kind != UnitKind::npc && kind != UnitKind::npc2) continue;
            view.npcs.push_back({id,
                                 ro::protocol::display_name(actor.info.name) + " " +
                                     ro::protocol::display_name(actor.server_name),
                                 int(actor.motion.cell.x), int(actor.motion.cell.y)});
        }
        view.dialog_open = npc_window.place.visible;
        view.dialog_npc = npc_window.npc();
        for (const auto& c : gps.tick(wi.navi, wi.db, view)) {
            using K = Gps::Command::Kind;
            switch (c.kind) {
            case K::walk: online->request_move(c.cell, hero); break;
            case K::talk: online->talk(c.npc); break;
            // The same calls as npc_button() / npc_cancel() (client_actions.cpp).
            case K::next:
                if (npc_window.wait() == NpcWindow::Wait::next) {
                    online->dialog_next(c.npc);
                    npc_window.answered();
                }
                break;
            case K::choose:
                online->dialog_choose(c.npc, std::uint8_t(c.choice));
                npc_window.answered();
                break;
            case K::cancel_menu: npc_cancel(); break;
            case K::close:
                online->dialog_close(c.npc);
                npc_window.reset();
                break;
            case K::hide_window:
                online->clear_cutin();
                npc_window.reset();
                break;
            }
        }
    }
    if (!gps.messages.empty()) {
        for (const auto& line : gps.messages) {
            if (online) online->chat_lines.push_back({line, ro::Rgba{150, 230, 170, 255}});
        }
        gps.messages.clear();
    }
}

void ClientApp::draw_gps_status() {
    const auto& gps = game_windows.world_info.gps;
    if (!text || !gps.active() || gps.status().empty()) return;
    static std::string drawn_text;
    static ro::RasterImage image;
    if (drawn_text != gps.status() || ui::stale(image.image)) {
        drawn_text = gps.status();
        image = ui::tooltip(*text, {drawn_text});
    }
    // Under the minimap, right-aligned with it (render_windows.cpp draws the
    // minimap at width - minimap.width() - 8, 8).
    const float y = minimap.visible ? float(8 + minimap.height() + 4) : 8.f;
    world.renderer->draw_overlay(image, float(width - 8 - int(image.image.width)), y, width, height);
}

// batch 10: ZC_BATTLEFIELD_NOTIFY_POINT, "A : B" right-aligned under the
// minimap (rustnarok-client draw.rs:1526-1531: under the minimap, as the top
// middle belongs to the announcements), under the GPS line when that shows.
void ClientApp::draw_bg_score() {
    if (!text || !online) return;
    const auto line = online->bg_queue.score_text();
    if (line.empty()) return;
    static std::string drawn_text;
    static ro::RasterImage image;
    if (drawn_text != line || ui::stale(image.image)) {
        drawn_text = line;
        image = ui::tooltip(*text, {drawn_text});
    }
    float y = minimap.visible ? float(8 + minimap.height() + 4) : 8.f;
    const auto& gps = game_windows.world_info.gps;
    if (gps.active() && !gps.status().empty()) y += float(image.image.height) + 4; // the GPS line: same one-line box
    world.renderer->draw_overlay(image, float(width - 8 - int(image.image.width)), y, width, height);
}

control::Json ClientApp::gps_state() const {
    using control::Json;
    const auto& wi = game_windows.world_info;
    const auto& gps = wi.gps;
    const auto& navi = wi.navi;
    Json g;
    g.set("active", gps.active()).set("armed", wi.gps_armed()).set("phase", Gps::phase_name(gps.phase()))
        .set("status", gps.status()).set("last_message", gps.last_message()).set("kafra", int(gps.kafra()))
        .set("talk_stage", gps.talk_stage());
    if (const auto at = gps.walk_target()) g.set("walk_to", Json(Json::Array{int(at->x), int(at->y)}));
    Json skipped = Json(Json::Array{});
    for (const auto id : gps.skipped_links()) skipped.push(int(id));
    g.set("skipped_links", skipped);
    Json route;
    route.set("active", navi.active()).set("arrived", navi.arrived()).set("target_map", navi.target_map())
        .set("target", Json(Json::Array{navi.target_x(), navi.target_y()})).set("current", navi.current());
    Json steps = Json(Json::Array{});
    for (const auto& s : navi.steps()) {
        steps.push(Json(Json::Object{{"map", s.map},
                                     {"at", Json(Json::Array{s.x, s.y})},
                                     {"to_map", s.to_map},
                                     {"to", Json(Json::Array{s.to_x, s.to_y})},
                                     {"type", s.type},
                                     {"label", s.label}}));
    }
    route.set("steps", steps);
    g.set("route", route);
    return g;
}

} // namespace client
