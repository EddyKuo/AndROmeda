#include "windows/world_info_windows.hpp"

#include "windows/world_info_data.hpp"
#include "windows/world_info_ui.hpp"
#include "ui/minimap_column.hpp"

#include <algorithm>
#include <cmath>
#include <ctime>
#include <fstream>
#include <iterator>
#include <map>
#include <sstream>

namespace {

const std::map<std::string, int>& names() {
    static const std::map<std::string, int> out{
        {"worldmap", 0},   {"navi", 1},     {"achievement", 2}, {"bank", 3},           {"attendance", 4},
        {"clan", 5},       {"reputation", 6}, {"sense", 7},     {"goldpc", 8},         {"captcha", 9},
        {"captchapreview", 10}, {"captchaselect", 11}, {"questhelp", 12}, {"commands", 13}, {"drops", 14}, {"gps", 99}};
    return out;
}

// A captcha as the server sends it: a zlib stream of a BMP file
// (Captcha.js inflates it with pako before showing it).
ro::TextureImage captcha_picture(const std::vector<std::uint8_t>& deflated) {
    const auto bmp = wi::inflate(deflated);
    if (!bmp) return {};
    return wi::decode_picture(std::as_bytes(std::span(*bmp)));
}

} // namespace

void WorldInfoWindows::load(const std::filesystem::path& file) { db.load(file); }

void WorldInfoWindows::set_hero(const std::string& map, ro::GridPoint cell) {
    hero_map_ = normalize_map(map);
    hero_ = cell;
    navi.update(db, hero_map_, cell);
}

const std::vector<ro::GridPoint>& WorldInfoWindows::route_on_map(const ro::GatMap& gat) {
    static const std::vector<ro::GridPoint> none;
    if (!navi.active() || navi.arrived() || navi.current() < 0) return none;
    return navi.walk(gat, hero_, db);
}

std::optional<ro::GridPoint> WorldInfoWindows::route_goal() const {
    if (!navi.active() || navi.current() < 0) return std::nullopt;
    const auto& step = navi.steps()[std::size_t(navi.current())];
    if (step.map != hero_map_ || step.x <= 0) return std::nullopt;
    return ro::GridPoint{std::uint32_t(step.x), std::uint32_t(step.y)};
}

std::string WorldInfoWindows::npc_line(const std::string& line) {
    if (line.find('<') == std::string::npos) return line;
    std::vector<NaviLink> links;
    // strip_navi also drops ^RRGGBB codes; keep them for the NPC window by
    // stripping only the tags here.
    auto out = strip_navi_tags(line, &links);
    if (!links.empty()) {
        nav_.add_links(links);
        if (data_) data_->say("對話中的地點已加入導航視窗（/navi）", {170, 210, 255, 255});
    }
    return out;
}

bool WorldInfoWindows::navigate_link(const std::string& map, int x, int y, const std::string& display) {
    const auto target = normalize_map(map);
    if (nav_.panel.place.visible && navi.active() && navi.target_map() == target && navi.target_x() == x &&
        navi.target_y() == y) {
        close(nav_id);
        return true;
    }
    navigate(map, x, y, nav_.use_services, display);
    if (navi.active()) show(nav_id, true);
    return navi.active();
}

ui::Panel& WorldInfoWindows::panel(int id) {
    switch (id) {
    case world_id: return world_.panel;
    case nav_id: return nav_.panel;
    case ach_id: return ach_.panel;
    case bank_id: return bank_.panel;
    case attend_id: return attend_.panel;
    case clan_id: return clan_.panel;
    case repute_id: return repute_.panel;
    case sense_id: return sense_.panel;
    case goldpc_id: return goldpc_.panel;
    case answer_id: return answer_.panel;
    case preview_id: return preview_.panel;
    case select_id: return select_.panel;
    case cmd_id: return cmd_.panel;
    case drop_id: return drop_.panel;
    default: return helper_.panel;
    }
}

void WorldInfoWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
}

void WorldInfoWindows::show(int id, bool visible) {
    auto& p = panel(id);
    if (p.place.visible == visible) {
        if (visible) raise(id);
        return;
    }
    p.place.visible = visible;
    if (visible) {
        raise(id);
        // Centre a window the first time on a large screen.
        if (id == world_id && p.place.x == 20 && screen_w_ > 860) p.place.x = float((screen_w_ - 780) / 2);
        if (id == drop_id && !std::exchange(drop_placed_, true)) { // at the right edge, so that most of the world map stays in sight
            p.place.x = float(std::max(0, screen_w_ - DropWindow::width - 8));
            p.place.y = float(std::clamp(screen_h_ - DropWindow::height - 100, 0, 196)); // below the minimap where there is room
        }
    }
}

void WorldInfoWindows::stop_typing() {
    nav_.stop_typing();
    bank_.stop_typing();
    answer_.stop_typing();
    drop_.stop_typing();
}

void WorldInfoWindows::close(int id) {
    if (id == bank_id) {
        // Bank.js onClose: CZ_REQ_CLOSE_BANKING.
        bank_.stop_typing();
        if (data_ && bank_.panel.place.visible) data_->bank_close();
    }
    if (id == nav_id) nav_.stop_typing();
    if (id == answer_id) answer_.stop_typing();
    if (id == drop_id) drop_.stop_typing();
    panel(id).place.visible = false;
}

void WorldInfoWindows::toggle(int id) {
    if (panel(id).place.visible) {
        close(id);
        return;
    }
    if (id == bank_id) {
        // Bank.js toggle: CZ_REQ_OPEN_BANKING; the window shows on
        // ZC_BANKING_CHECK (follow_server).
        if (data_) data_->bank_open();
        else show(bank_id, true);
        return;
    }
    if (id == attend_id && data_) {
        // CheckAttendance: CZ_OPEN_UI 5; shown on ZC_UI_OPEN 7.
        data_->open_ui(world_info::in_ui_attendance);
        return;
    }
    if (id == drop_id && drop_.empty() && !hero_map_.empty()) drop_.open_map(hero_map_);
    show(id, true);
}

void WorldInfoWindows::navigate(const std::string& map, int x, int y, bool services, const std::string& display) {
    if (!db.loaded()) {
        if (data_) data_->say("沒有導航資料", {255, 120, 120, 255});
        return;
    }
    const std::string target = normalize_map(map);
    const std::string from = hero_map_.empty() ? target : hero_map_;
    if (!navi.start(db, from, hero_, target, x, y, services, display.empty() ? db.map_name(target) : display)) {
        if (data_) data_->say("找不到前往 " + db.map_name(target) + " 的路線", {255, 120, 120, 255});
        return;
    }
    nav_.dirty();
    world_.dirty();
}

bool WorldInfoWindows::command(const std::string& line, std::string& reply) {
    std::stringstream in(line);
    std::string verb;
    in >> verb;
    std::string rest;
    std::getline(in, rest);
    rest.erase(0, rest.find_first_not_of(' '));
    if (verb == "/navi" || verb == "/navigation") {
        if (rest.empty()) {
            toggle(nav_id);
            return true;
        }
        if (rest == "stop" || rest == "off") {
            navi.stop();
            reply = "導航已停止";
            return true;
        }
        // ProcessCommand.js "navi": "/navi map x y" ("-1 -1": no cell).
        std::stringstream args(rest);
        std::string map;
        int x = -1, y = -1;
        args >> map >> x >> y;
        navigate(map, x, y, nav_.use_services, {});
        if (navi.active()) show(nav_id, true);
        return true;
    }
    if (verb == "/drops") { // "/drops 藍色藥草": an item, a monster or a map; alone: this map
        if (rest.empty()) {
            toggle(drop_id);
        } else {
            drop_.find(rest);
            show(drop_id, true);
        }
        return true;
    }
    if (verb == "/gps") {
        // gps: "/gps" as the GPS button; "/gps map [x y]" picks the target
        // (as /navi) and starts GPS on it.
        const double now = data_ ? data_->now_ms : 0;
        if (rest.empty()) {
            gps_button(now);
            return true;
        }
        if (rest == "stop" || rest == "off" || rest == "cancel") {
            stop_gps_and_route();
            return true;
        }
        if (rest == "pause") {
            gps.stop(navi, "GPS 已暫停，再按 GPS 繼續，按「取消」清掉路線");
            return true;
        }
        std::stringstream args(rest);
        std::string map;
        int x = -1, y = -1;
        args >> map >> x >> y;
        gps.stop(navi, {});
        navigate(map, x, y, true, {});
        if (navi.active()) gps.start(navi, db, hero_map_, hero_, now);
        return true;
    }
    if (verb == "/cl") {
        // ProcessCommand.js "cl": clan chat.
        if (!data_) return true;
        if (!data_->clan.known) reply = "沒有加入代理公會";
        else if (!rest.empty()) data_->clan_chat(hero_name, rest);
        return true;
    }
    if (verb == "/captcha_register") {
        // This client's command for CaptchaUpload.js: "/captcha_register
        // ANSWER file.bmp" (CZ_REQ_UPLOAD_MACRO_DETECTOR + the deflated BMP).
        std::stringstream args(rest);
        std::string answer, file;
        args >> answer;
        std::getline(args, file);
        file.erase(0, file.find_first_not_of(' '));
        std::ifstream f(std::filesystem::u8path(file), std::ios::binary);
        const std::vector<std::uint8_t> bytes{std::istreambuf_iterator<char>(f), {}};
        if (answer.empty() || bytes.size() < 54 || bytes[0] != 'B' || bytes[1] != 'M') {
            reply = "用法：/captcha_register 答案 圖片.bmp";
        } else if (data_) {
            data_->captcha_register(answer, wi::deflate(bytes));
        }
        return true;
    }
    if (verb == "/captcha_preview") {
        // CaptchaPreview: CZ_REQ_PREVIEW_MACRO_DETECTOR with the captcha index.
        if (data_) data_->captcha_preview(rest.empty() ? 0 : std::atoi(rest.c_str()));
        return true;
    }
    static const std::map<std::string, int> open{
        {"/worldmap", world_id},   {"/achievement", ach_id}, {"/bank", bank_id},       {"/clan", clan_id},
        {"/reputation", repute_id}, {"/repute", repute_id},  {"/attendance", attend_id}, {"/sense", sense_id},
        {"/questhelp", helper_id}, {"/goldpc", goldpc_id}};
    if (const auto found = open.find(line); found != open.end()) {
        toggle(found->second);
        return true;
    }
    if (line == "/macro_register" || line == "/macro_detector") {
        // CZ_OPEN_UI 2 / 3: the server answers ZC_UI_OPEN 2 / 3.
        if (data_) {
            data_->open_ui(line == "/macro_register" ? world_info::in_ui_macro_register
                                                      : world_info::in_ui_macro_detector);
        }
        return true;
    }
    return false;
}

bool WorldInfoWindows::key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) {
    const bool alt = (mod & SDL_KMOD_ALT) != 0, ctrl = (mod & SDL_KMOD_CTRL) != 0;
    if (typing()) {
        if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
            enter();
        } else if (key == SDLK_ESCAPE) {
            stop_typing();
        } else if (key == SDLK_BACKSPACE) {
            backspace();
        } else if (alt || ctrl) {
            // Shortcuts still work while a box has the focus (Ctrl+B closes
            // the bank with its amount box focused).
            stop_typing();
            return key_shortcut(key, alt, ctrl);
        }
        return true;
    }
    if (key_shortcut(key, alt, ctrl)) return true;
    if (key == SDLK_ESCAPE) {
        for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
            if (!panel(*it).place.visible) continue;
            close(*it);
            return true;
        }
    }
    (void)ctx;
    return false;
}

bool WorldInfoWindows::key_shortcut(SDL_Keycode key, bool alt, bool ctrl) {
    // roBrowserLegacy shortcuts: WorldMap Alt+0, Achievement Alt+K, Bank
    // Ctrl+B, Clan Ctrl+G (src/Preferences/ShortCutControls.js).
    int id = -1;
    if (alt && !ctrl && key == SDLK_0) id = world_id;
    if (alt && !ctrl && key == SDLK_K) id = ach_id;
    if (ctrl && !alt && key == SDLK_B) id = bank_id;
    if (ctrl && !alt && key == SDLK_G) id = clan_id;
    if (id < 0) return false;
    toggle(id);
    return true;
}

void WorldInfoWindows::text_input(const std::string& utf8) {
    if (nav_.typing()) nav_.type(utf8);
    else if (bank_.typing()) bank_.type(utf8);
    else if (answer_.typing()) answer_.type(utf8);
    else if (drop_.typing()) drop_.type(utf8);
}

void WorldInfoWindows::enter() {
    if (nav_.typing()) nav_.submit(db);
    else if (bank_.typing()) bank_.stop_typing();
    else if (answer_.typing() && last_ctx_) answer_.submit(*last_ctx_);
    else if (drop_.typing()) drop_.submit();
}

void WorldInfoWindows::backspace() {
    if (nav_.typing()) nav_.backspace();
    else if (bank_.typing()) bank_.backspace();
    else if (answer_.typing()) answer_.backspace();
    else if (drop_.typing()) drop_.backspace();
}

bool WorldInfoWindows::contains(float x, float y) const {
    if (gps_panel_.place.visible && gps_panel_.contains(x, y)) return true; // gps
    if (cmd_panel_.place.visible && cmd_panel_.contains(x, y)) return true; // 指令
    if (npc_panel_.place.visible && npc_panel_.contains(x, y)) return true; // minimap-markers: NPC
    for (int id = 0; id < count; ++id) {
        if (panel(id).contains(x, y)) return true;
    }
    return false;
}

bool WorldInfoWindows::mouse_down(float x, float y, int, const WindowContext& ctx) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto& p = panel(id);
        if (!p.contains(x, y)) continue;
        raise(id);
        const auto hot = p.hot_at(x, y);
        if (!hot) {
            stop_typing();
            p.place.start_drag(x, y, p.width());
            return true;
        }
        if (id != nav_id) nav_.stop_typing();
        if (id != bank_id) bank_.stop_typing();
        if (id != answer_id) answer_.stop_typing();
        if (id != drop_id) drop_.stop_typing();
        if (hot->action == ui::Panel::close) {
            close(id);
            return true;
        }
        on_hot(id, *hot, ctx);
        return true;
    }
    return false;
}

bool WorldInfoWindows::right_down(float x, float y) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (!panel(*it).contains(x, y)) continue;
        const auto map = *it == world_id && drops.loaded() ? world_.map_at(x, y, db) : std::nullopt;
        if (!map) return false;
        drop_.open_map(*map);
        show(drop_id, true);
        world_.hover(-1, -1); // its card goes, the list says more
        return true;
    }
    return false;
}

std::optional<item_tooltip::Source> WorldInfoWindows::item_at(float x, float y) const {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (panel(*it).contains(x, y)) return panel(*it).item_at(x, y);
    }
    return std::nullopt;
}

// gps: the GPS / 取消 / 指令 buttons left of the minimap are drawn under every
// window, so they take a click only when no window is there:
// GameWindows::mouse_down calls this last, after every window group, and
// layer_contains leaves them out of world_info's group (as the cash shop
// buttons, shop_enchant icons_mouse_down). Before 2026-12-11 they were
// checked inside mouse_down, so a click on another window over them still
// pressed GPS when world_info was higher in the window stack.
bool WorldInfoWindows::buttons_mouse_down(float x, float y, const WindowContext& ctx) {
    if (cmd_panel_.place.visible && cmd_panel_.contains(x, y)) {
        if (cmd_panel_.hot_at(x, y)) toggle(cmd_id);
        return true;
    }
    if (npc_panel_.place.visible && npc_panel_.contains(x, y)) { // minimap-markers
        if (npc_panel_.hot_at(x, y)) npc_clicked_ = true;
        return true;
    }
    if (gps_panel_.place.visible && gps_panel_.contains(x, y)) {
        if (const auto hot = gps_panel_.hot_at(x, y)) {
            if (hot->action == 2) stop_gps_and_route();
            else gps_button(ctx.world ? ctx.world->now_ms : 0);
        }
        return true;
    }
    return false;
}

bool WorldInfoWindows::windows_contain(float x, float y) const {
    for (int id = 0; id < count; ++id) {
        if (panel(id).contains(x, y)) return true;
    }
    return false;
}

void WorldInfoWindows::on_hot(int id, const ui::Hot& hot, const WindowContext& ctx) {
    switch (id) {
    case drop_id:
        if (const auto wish = drop_.on_hot(hot)) {
            if (wish->world_map) show(world_id, true);
            else navigate(wish->map, -1, -1, nav_.use_services, {});
            if (!wish->world_map && navi.active()) show(nav_id, true);
        }
        break;
    case world_id:
        if (hot.action == WorldMapWindow::drops) {
            toggle(drop_id);
            break;
        }
        // WorldMap.js onWorldMapSectionClick: Navigation.navigateToMap.
        if (const auto map = world_.on_hot(hot, db)) {
            if (world_.teleport_mode()) {
                // A GM command, as if typed: the server answers (or refuses
                // without GM rights) in the chat box.
                commands_.push_back("@warp " + *map);
            } else {
                navigate(*map, -1, -1, nav_.use_services, {});
                if (navi.active()) show(nav_id, true);
            }
        }
        break;
    case nav_id:
        if (const auto target = nav_.on_hot(hot, db)) {
            if (target->map.empty()) navi.stop();
            else navigate(target->map, target->x, target->y, nav_.use_services, target->display);
            nav_.dirty();
            world_.dirty();
        }
        break;
    case ach_id: ach_.on_hot(hot, ctx, db); break;
    case bank_id: bank_.on_hot(hot, ctx); break;
    case attend_id: attend_.on_hot(hot, ctx); break;
    case repute_id: repute_.on_hot(hot); break;
    case answer_id: answer_.on_hot(hot, ctx); break;
    case select_id: select_.on_hot(hot, ctx, int(hero_.x), int(hero_.y)); break;
    case cmd_id:
        if (const auto pick = cmd_.on_hot(hot)) { // a command picked: the menu goes
            if (pick->send) commands_.push_back(pick->text);
            else prefill_ = pick->text;
            close(cmd_id);
        }
        break;
    case helper_id:
        // QuestHelper: a <NAVI> link starts navigation (Navigation.setNaviInfo).
        if (const auto link = helper_.on_hot(hot)) {
            navigate(link->map, link->x, link->y, nav_.use_services, link->name);
            if (navi.active()) show(nav_id, true);
        }
        break;
    default: break;
    }
}

void WorldInfoWindows::mouse_up() {
    for (int id = 0; id < count; ++id) panel(id).place.dragging = false;
}

void WorldInfoWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w, screen_h_ = screen_h;
    for (int id = 0; id < count; ++id) {
        auto& p = panel(id);
        p.place.drag_to(x, y, p.width(), p.height(), screen_w, screen_h);
    }
    // A map is pointed at only where no other window of the group lies over it.
    const auto top = std::find_if(order_.rbegin(), order_.rend(), [&](int id) { return panel(id).contains(x, y); });
    if (top != order_.rend() && *top == world_id) world_.hover(x, y);
    else world_.hover(-1, -1);
}

bool WorldInfoWindows::wheel(float x, float y, float dy) {
    if (nav_.panel.contains(x, y)) {
        nav_.scroll(dy > 0 ? -1 : 1);
        return true;
    }
    if (ach_.panel.contains(x, y)) {
        ach_.scroll(dy > 0 ? -1 : 1);
        return true;
    }
    if (drop_.panel.contains(x, y)) {
        drop_.scroll(dy > 0 ? -3 : 3);
        return true;
    }
    return contains(x, y);
}

// Windows the server opens or closes, and navigation requests from NPCs.
void WorldInfoWindows::follow_server(const WindowContext& ctx) {
    if (!ctx.world) return;
    auto& w = *ctx.world;
    if (w.bank_version != seen_bank_) {
        seen_bank_ = w.bank_version;
        if (w.bank_shown) show(bank_id, true);
        else bank_.panel.place.visible = false;
    }
    if (w.ui_open_version != seen_ui_) {
        seen_ui_ = w.ui_open_version;
        if (w.ui_open_type == world_info::out_ui_attendance) show(attend_id, true);
        if (w.ui_open_type == world_info::out_ui_macro) show(select_id, true);
        if (w.ui_open_type == world_info::out_ui_captcha) {
            w.say("登錄驗證圖片：/captcha_register 答案 圖片.bmp（需要 GM 權限）");
        }
    }
    if (w.attendance_version != seen_attend_) {
        seen_attend_ = w.attendance_version;
        if (w.attendance_close) {
            attend_.panel.place.visible = false;
            w.attendance_close = false;
        }
    }
    if (w.repute_open) {
        // Reputation.js onReputeOpen: the group (0: all) of that table.
        repute_.select(int(w.repute_open->first));
        w.repute_open.reset();
        show(repute_id, true);
    }
    if (w.sense_version != seen_sense_) {
        seen_sense_ = w.sense_version;
        if (w.sense) show(sense_id, true);
    }
    if (w.goldpc_version != seen_goldpc_) {
        seen_goldpc_ = w.goldpc_version;
        // PCGoldTimer.onAppend: shown while active.
        show(goldpc_id, w.goldpc_active);
    }
    if (w.navi_version != seen_navi_ && w.navi) {
        seen_navi_ = w.navi_version;
        // Navigation.js onNavigationActive / setNaviInfo: the cell when there
        // is one; a monster (kind 3) or map-only request walks to the map.
        const auto& r = *w.navi;
        const bool cell = r.kind == 0 && r.x > 0;
        std::string display = db.map_name(normalize_map(r.map));
        if (cell) display += " (" + std::to_string(r.x) + "," + std::to_string(r.y) + ")";
        // rathena script.hpp NAV_*: 1 airship, 10 scroll, 100 Kafra (sums);
        // anything but NAV_NONE allows service links.
        // A script names a place just because the hero walks past (academy.txt OnTouch, navigateto int_land): that
        // must not send a trip that is under way somewhere else.
        if (gps.active()) {
            if (data_) data_->say("GPS 還在走，沒有改去 " + display, {180, 200, 255, 255});
        } else {
            navigate(r.map, cell ? r.x : -1, cell ? r.y : -1, r.services != 0, display);
            if (!r.hide_window && navi.active()) show(nav_id, true);
        }
        w.navi.reset();
    }
    if (w.captcha_version != seen_captcha_) {
        seen_captcha_ = w.captcha_version;
        if (w.answer_image.complete) {
            answer_.set_image(captcha_picture(w.answer_image.image));
            w.answer_image.complete = false;
            show(answer_id, true);
        }
        if (w.preview_image.complete && w.preview_image.image.size() != preview_bytes_) {
            preview_bytes_ = w.preview_image.image.size();
            preview_.set_image(captcha_picture(w.preview_image.image));
            show(preview_id, true);
        }
        // ZC_CLOSE_MACRO_DETECTOR: the answer window goes away.
        if (w.captcha_status >= 0) {
            answer_.stop_typing();
            answer_.panel.place.visible = false;
        }
    }
    // A newly completed achievement: a banner for a few seconds
    // (Achievement.js onAchievementUpdate shows msg 2681 "You have achieved < %s >").
    if (!w.ach_completed_now.empty()) {
        const auto id = w.ach_completed_now.back();
        w.ach_completed_now.clear();
        const auto found = db.achievements.find(id);
        const std::string title = found != db.achievements.end() ? found->second.title : "成就 " + std::to_string(id);
        w.say("達成成就 < " + title + " >", {255, 214, 90, 255});
        auto& out = banner_.begin(ctx.text, 360, 56, "成就達成", "");
        (void)out;
        banner_.label(ctx.text, 360 / 2 - 140, ui::title_h + 8, "< " + title + " >", ui::gold, 15);
        banner_.place.visible = true;
        banner_until_ = w.now_ms + 5000;
    }
}

void WorldInfoWindows::draw(const WindowContext& ctx, const QuestDb& quest_db, std::uint32_t quest,
                            const std::function<void(const ro::RasterImage&, float, float)>& put) {
    data_ = ctx.world;
    last_ctx_.reset();
    last_ctx_.emplace(ctx);
    follow_server(ctx);
    const double now_ms = ctx.world ? ctx.world->now_ms : 0;
    // An item looked at in 掉落物 is marked on the world map, until 清除 or another item.
    if (const auto item = drop_.panel.place.visible ? drop_.item() : 0; std::exchange(looked_at_, item) != item && item) world_.mark(item);
    for (const int id : order_) {
        auto& p = panel(id);
        if (!p.place.visible) continue;
        switch (id) {
        case world_id: world_.refresh(ctx, db, hero_map_, navi, drops); break;
        case drop_id: drop_.refresh(ctx, db, drops, hero_map_); break;
        case nav_id: nav_.refresh(ctx, db, navi); break;
        case ach_id: ach_.refresh(ctx, db, std::uint32_t(std::time(nullptr))); break;
        case bank_id: bank_.refresh(ctx); break;
        case attend_id: attend_.refresh(ctx, db); break;
        case clan_id: clan_.refresh(ctx); break;
        case repute_id: repute_.refresh(ctx, db); break;
        case sense_id: sense_.refresh(ctx); break;
        case goldpc_id: goldpc_.refresh(ctx); break;
        case answer_id: answer_.refresh(ctx, now_ms); break;
        case preview_id: preview_.refresh(ctx); break;
        case select_id: select_.refresh(ctx, unit_name); break;
        case helper_id: helper_.refresh(ctx, quest_db, quest, db); break;
        case cmd_id: cmd_.refresh(ctx.text); break;
        default: break;
        }
        if (!p.width()) continue;
        put(p.image(), std::round(p.place.x), std::round(p.place.y));
    }

    // PvP ranking (MapState.js onNotifyRanking -> PvPCount.setData, which
    // draws "ranking/total" with a sprite font) and the PvPTimer (shown at
    // rank 1 of more than 0: how long the hero has stayed first). Drawn at
    // the top right under the minimap; not a window to click.
    if (ctx.world && (ctx.world->map_flags & 1) && ctx.world->pvp_total > 0) {
        const auto& w = *ctx.world;
        const int seconds = w.pvp_since_ms >= 0 ? int((now_ms - w.pvp_since_ms) / 1000) : -1;
        const unsigned stamp = w.pvp_version * 7919u + w.pvp_rank;
        if (stamp != pvp_drawn_ || seconds != pvp_second_ || !pvp_.width()) {
            pvp_drawn_ = stamp, pvp_second_ = seconds;
            auto& out = pvp_.begin(ctx.text, 170, seconds >= 0 ? 76 : 54, "PvP", "");
            (void)out;
            pvp_.label(ctx.text, ui::pad, ui::title_h + 6,
                       "排名 " + std::to_string(w.pvp_rank) + " / " + std::to_string(w.pvp_total), ui::gold, 15);
            if (seconds >= 0) {
                char buffer[16];
                std::snprintf(buffer, sizeof buffer, "%02d:%02d:%02d", seconds / 3600, seconds / 60 % 60, seconds % 60);
                pvp_.label(ctx.text, ui::pad, ui::title_h + 28, std::string("第一名維持 ") + buffer, ui::white, 12);
            }
        }
        put(pvp_.image(), float(screen_w_ - pvp_.width() - 8), 196.f); // below the minimap
    }
    if (banner_.place.visible) {
        if (now_ms > banner_until_) banner_.place.visible = false;
        else put(banner_.image(), float((screen_w_ - banner_.width()) / 2), 90.f);
    }
}

bool WorldInfoWindows::knows(const std::string& name) const { return names().contains(name); }

std::optional<std::array<float, 2>> WorldInfoWindows::centre_of(const std::string& name, int action, int arg) const {
    const auto found = names().find(name);
    if (found == names().end()) return std::nullopt;
    // gps: action 1 the GPS button, 2 the 取消 button (when shown).
    if (name == "gps") return gps_panel_.place.visible ? gps_panel_.centre_of(action == 2 ? 2 : 1, 0) : std::nullopt;
    const auto& p = panel(found->second);
    if (!p.place.visible) return std::nullopt;
    return p.centre_of(action, arg);
}

void WorldInfoWindows::open(const std::string& name) {
    const auto found = names().find(name);
    if (found == names().end()) return;
    if (name == "gps") return gps_button(data_ ? data_->now_ms : 0);
    // The attendance window shows its table even when the server has no
    // event (for screenshots); the others open as their shortcut does.
    if (found->second == attend_id) show(attend_id, !attend_.panel.place.visible);
    else toggle(found->second);
}

// --- gps -----------------------------------------------------------------------

void WorldInfoWindows::stop_gps_and_route() {
    gps_armed_ = false;
    gps.stop(navi, {});
    navi.stop();
    nav_.dirty();
    world_.dirty();
    if (data_) data_->say("GPS 已關閉，導航路線已取消", {150, 230, 170, 255});
}

// The GPS button walks four states (the user's design, 2026-12-11; the
// rule is gps_press in gps.hpp, tested in gps_test.cpp): find, start /
// resume, pause, and 取消 as its own button (stop_gps_and_route).
void WorldInfoWindows::gps_button(double now_ms) {
    switch (gps_press(gps.active(), gps_armed_, navi.active() && !navi.arrived())) {
    case GpsPress::pause: gps.stop(navi, "GPS 已暫停，再按 GPS 繼續，按「取消」清掉路線"); return;
    case GpsPress::disarm: gps_armed_ = false; return; // pressed again while waiting for a target
    case GpsPress::find:
        // No target yet: pick one in the navigation window (or on the world
        // map); GPS starts when navigation does (draw_under).
        gps_armed_ = true;
        nav_.use_services = true;
        show(nav_id, true);
        if (data_) data_->say("GPS：在導航視窗選好目的地，GPS 就會出發", {170, 210, 255, 255});
        return;
    case GpsPress::start: gps.start(navi, db, hero_map_, hero_, now_ms); return; // start / resume
    }
}

void WorldInfoWindows::draw_under(const WindowContext& ctx,
                                  const std::function<void(const ro::RasterImage&, float, float)>& put) {
    namespace mc = minimap_column;
    data_ = ctx.world;
    const double now = ctx.world ? ctx.world->now_ms : 0;
    if (gps_armed_ && navi.active() && !navi.arrived()) {
        gps_armed_ = false;
        gps.start(navi, db, hero_map_, hero_, now);
    }
    const bool lit = gps.active() || gps_armed_;
    // 取消 (action 2) sits left of GPS (action 1) while there is something
    // to cancel: a route, or GPS waiting for a target.
    const bool cancel = gps_cancel_shown(navi.active() && !navi.arrived(), gps_armed_);
    const int column_x = std::max(0, mc::left(screen_w_));
    const int cancel_w = cancel ? mc::button_w + mc::spacing : 0;
    gps_panel_.place.x = float(std::max(0, column_x - cancel_w));
    gps_panel_.place.y = float(mc::slot_y(mc::gps_slot));
    gps_panel_.place.visible = true;
    if (!gps_panel_.width() || lit != gps_lit_ || cancel != gps_cancel_) {
        gps_lit_ = lit;
        gps_cancel_ = cancel;
        const int w = cancel_w + mc::button_w;
        auto& img = gps_panel_.begin(ctx.text, w, mc::button_h, {}, {});
        ui::fill(img, 0, 0, w, mc::button_h, ro::Rgba{0, 0, 0, 0});
        if (cancel) mc::button(gps_panel_, ctx.text, 0, 0, "取消", 2);
        mc::button(gps_panel_, ctx.text, cancel_w, 0, "GPS", 1, lit);
    }
    if (cancel) mc::note("gps_cancel", gps_panel_.place.x, gps_panel_.place.y, false);
    mc::note("gps", float(column_x), gps_panel_.place.y, lit);
    put(gps_panel_.image(), gps_panel_.place.x, gps_panel_.place.y);
    // The 指令 button: opens the command menu (command_menu.hpp).
    const bool cmd_lit = cmd_.panel.place.visible;
    cmd_panel_.place.x = float(column_x);
    cmd_panel_.place.y = float(mc::slot_y(mc::command_slot));
    cmd_panel_.place.visible = true;
    if (!cmd_panel_.width() || cmd_lit != cmd_lit_) {
        cmd_lit_ = cmd_lit;
        auto& img = cmd_panel_.begin(ctx.text, mc::button_w, mc::button_h, {}, {});
        ui::fill(img, 0, 0, mc::button_w, mc::button_h, ro::Rgba{0, 0, 0, 0});
        mc::button(cmd_panel_, ctx.text, 0, 0, "指令", 1, cmd_lit);
    }
    mc::note("commands", cmd_panel_.place.x, cmd_panel_.place.y, cmd_lit);
    put(cmd_panel_.image(), cmd_panel_.place.x, cmd_panel_.place.y);
    // minimap-markers: the NPC button, lit while the minimap shows NPC and
    // warp marks (ClientSettings::minimap_npcs).
    npc_panel_.place.x = float(column_x);
    npc_panel_.place.y = float(mc::slot_y(mc::npc_slot));
    npc_panel_.place.visible = true;
    if (!npc_panel_.width() || npcs_shown != npc_lit_) {
        npc_lit_ = npcs_shown;
        auto& img = npc_panel_.begin(ctx.text, mc::button_w, mc::button_h, {}, {});
        ui::fill(img, 0, 0, mc::button_w, mc::button_h, ro::Rgba{0, 0, 0, 0});
        mc::button(npc_panel_, ctx.text, 0, 0, "NPC", 1, npcs_shown);
    }
    mc::note("minimap_npcs", npc_panel_.place.x, npc_panel_.place.y, npcs_shown);
    put(npc_panel_.image(), npc_panel_.place.x, npc_panel_.place.y);
}
