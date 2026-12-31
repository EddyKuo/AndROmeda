// plugins: the plugin window and panels, the login consent box, the keys, and make_plugin_host() around a
// fake core. With a folder as argument the windows are also written there as BMP files, to look at.
#include "fake_plugin_host.hpp"

#include "app/client_options.hpp"
#include "login/plugin_consent_box.hpp"
#include "plugins/make_plugin_host.hpp"
#include "plugins/plugin_instances.hpp"
#include "plugins/plugin_keys.hpp"
#include "plugins/plugin_settings.hpp"
#include "plugins/private_file.hpp"
#include "ui/minimap_column.hpp"
#include "windows/plugin_ui_window.hpp"

#include <SDL3/SDL_surface.h>

#include <fstream>
#include <iostream>
#include <iterator>

namespace client::plugins {
std::unique_ptr<Host> make_host(HostSetup) { return nullptr; } // the real core has tests of its own
} // namespace client::plugins

namespace fs = std::filesystem;
using namespace client::plugins;
using client::control::Json;
using client::game_api::PluginRow;
using Calls = std::vector<std::string>;

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) std::cerr << "FAIL: " << what << '\n', ++failures;
}

fs::path gallery;

void save(const ro::TextureImage& image, const std::string& name) {
    if (gallery.empty() || image.pixels.empty()) return;
    std::vector<ro::Rgba> pixels(image.pixels);
    const auto surface = SDL_CreateSurfaceFrom(int(image.width), int(image.height), SDL_PIXELFORMAT_RGBA32, pixels.data(), int(image.width) * 4);
    SDL_SaveBMP(surface, path_utf8(gallery / (name + ".bmp")).c_str());
    SDL_DestroySurface(surface);
}

struct Screen { // a window of the client with only the plugin window in it
    const TextRenderer& text;
    FakePluginHost& host;
    PluginUi ui;
    WindowContext ctx{text};
    double now = 0;
    int images = 0;

    Screen(const TextRenderer& font, FakePluginHost& fake) : text(font), host(fake) { ctx.plugins = &host, frame(); }
    void frame() {
        now += 200, images = 0;
        const auto put = [&](const ro::RasterImage&, float, float) { ++images; };
        const auto before = host.calls.size();
        ui.draw_under(ctx, now, put);
        ui.draw(ctx, put);
        require(host.calls.size() == before, "drawing tells the host nothing");
    }
    bool click(const std::string& window, int action, int arg = -1) {
        const auto* panel = ui.find(window);
        const auto at = panel ? panel->centre_of(action, arg) : std::nullopt;
        if (!at) return false;
        const bool used = ui.mouse_down((*at)[0], (*at)[1], ctx);
        ui.mouse_up();
        frame();
        return used;
    }
    void shot(const std::string& window, const std::string& name) {
        if (const auto* panel = ui.find(window)) save(panel->image().image, name);
    }
    Calls calls() { return std::exchange(host.calls, {}); }
};

PluginRow agent() {
    PluginRow row;
    row.id = "ro-agent", row.name = "自動助手", row.version = "1.0.0", row.state = "Stopped", row.mode = "observe";
    row.wanted_permissions = {"read.self", "read.world", "read.bag", "read.skills", "query.catalog", "ui.panel", "control.acquire", "act.move",
                              "act.attack", "act.item", "act.dialog", "act.shop.buy", "act.storage.withdraw"};
    return row;
}

void manager(const TextRenderer& text) {
    FakePluginHost host;
    host.rows = {agent()};
    PluginRow broken;
    broken.id = broken.name = "壞掉的外掛", broken.state = "Invalid", broken.last_error = "執行檔不在外掛資料夾裡";
    host.rows.push_back(broken);
    Screen screen(text, host);
    require(screen.images == 1, "only the button at first");
    require(!screen.ui.buttons_mouse_down(5, 5), "a click elsewhere is not the button's");
    const float bx = float(minimap_column::left(1024)) + 5, by = float(minimap_column::slot_y(minimap_column::plugin_slot)) + 5;
    require(screen.ui.contains(bx, by) && !screen.ui.windows_contain(bx, by), "the button is not one of the windows");
    require(screen.ui.buttons_mouse_down(bx, by), "the button");
    screen.frame();
    require(screen.images == 2, "opens the window");
    screen.shot("plugins", "manager-status");
    require(screen.click("plugins", PluginUi::start) && screen.calls() == Calls{"start ro-agent"}, "開始");
    require(!screen.ui.find("plugins")->centre_of(PluginUi::stop), "nothing to stop yet");
    require(screen.click("plugins", PluginUi::attach) && screen.calls() == Calls{"attach ro-agent"}, "waiting for a program started outside");
    host.rows[0].state = "Active", host.rows[0].mode = "active", host.rows[0].controls = true, host.rows[0].pending = 2;
    screen.frame();
    screen.shot("plugins", "manager-active");
    require(!screen.ui.find("plugins")->centre_of(PluginUi::start) && !screen.ui.find("plugins")->centre_of(PluginUi::attach), "already running");
    require(screen.click("plugins", PluginUi::pause) && screen.click("plugins", PluginUi::stop) && screen.click("plugins", PluginUi::emergency) &&
                screen.calls() == Calls{"pause ro-agent", "stop ro-agent", "emergency"},
            "暫停, 停止, 緊急停止");
    host.rows[0].state = "Faulted", host.rows[0].last_error = "外掛程式沒有回應，連線已關閉。可以按「開始」再試一次。";
    screen.frame();
    screen.shot("plugins", "manager-faulted");
    require(screen.click("plugins", PluginUi::select, 1), "the broken one");
    screen.shot("plugins", "manager-invalid");
    require(!screen.ui.find("plugins")->centre_of(PluginUi::start) && screen.ui.find("plugins")->centre_of(PluginUi::emergency),
            "cannot be started; the emergency stop is always there");
    screen.click("plugins", PluginUi::select, 0);

    // Permissions, one by one; a high-risk one needs a second click.
    screen.click("plugins", PluginUi::tab, PluginUi::permission_tab);
    require(screen.click("plugins", PluginUi::read_all) &&
                screen.calls() == Calls{"ro-agent read.self on", "ro-agent read.world on", "ro-agent read.bag on", "ro-agent read.skills on",
                                        "ro-agent query.catalog on"},
            "the read permissions at once, and only those");
    screen.shot("plugins", "manager-permissions");
    require(screen.click("plugins", PluginUi::permission, 0) && screen.calls() == Calls{"ro-agent read.self off"}, "taken back");
    require(screen.click("plugins", PluginUi::permission, 7) && screen.calls() == Calls{"ro-agent act.move on"}, "one granted");
    require(screen.click("plugins", PluginUi::scroll_down), "the rest of the list");
    require(screen.click("plugins", PluginUi::permission, 11) && screen.calls().empty(), "buying is not granted by one click");
    screen.shot("plugins", "manager-risk");
    require(screen.click("plugins", PluginUi::risk_no) && screen.calls().empty(), "nor by 取消");
    screen.click("plugins", PluginUi::permission, 11);
    require(screen.click("plugins", PluginUi::risk_yes) && screen.calls() == Calls{"ro-agent act.shop.buy on"}, "but by 確定允許");
    require(screen.click("plugins", PluginUi::permission, 11) && screen.calls() == Calls{"ro-agent act.shop.buy off"}, "taking back needs no question");

    // Limits: digits only, kept until saved.
    screen.click("plugins", PluginUi::tab, PluginUi::limit_tab);
    require(!screen.ui.typing() && screen.click("plugins", PluginUi::limit_field, 0) && screen.ui.typing(), "a click into a box");
    screen.ui.text_input("5a0-0.0");
    screen.ui.key(SDLK_TAB);
    screen.ui.text_input("99999999999999999999");
    screen.frame();
    screen.shot("plugins", "manager-limits");
    require(screen.calls().empty() && host.money.max_per_purchase == 0, "nothing before 儲存");
    require(screen.click("plugins", PluginUi::limit_save) && host.money.max_per_purchase == 5000 && host.money.max_total == 9999999999999 &&
                host.money.min_zeny_left == 0 && screen.calls() == Calls{"limits"} && !screen.ui.typing(),
            "saved");
    screen.click("plugins", PluginUi::limit_field, 2);
    screen.ui.text_input("7");
    require(screen.ui.key(SDLK_ESCAPE) && !screen.ui.typing() && screen.calls().empty(), "Escape leaves the box and saves nothing");
    require(screen.ui.key(SDLK_ESCAPE), "Escape again closes the window");
    screen.frame();
    require(screen.images == 1 && !screen.ui.key(SDLK_ESCAPE), "then it is not used");
    screen.click("plugins", PluginUi::tab, PluginUi::status_tab);

    // A plugin asks to play: the window opens by itself, once per question.
    host.rows[0].state = "Active", host.rows[0].mode = "observe", host.rows[0].last_error.clear();
    host.rows[0].awaiting = "方案：獵人練功\n地圖：斐揚迷宮 1 樓\n會做：移動、攻擊、用技能、喝藥水\n每次購買上限：5,000 Zeny";
    screen.frame();
    require(screen.images == 2, "opened by the question");
    screen.shot("plugins", "manager-question");
    screen.ui.key(SDLK_ESCAPE);
    screen.frame();
    require(screen.images == 1, "closed: the same question does not open it again");
    host.rows[0].asked_id = "2";
    screen.frame();
    require(screen.images == 2, "asked again, it does");
    require(screen.click("plugins", PluginUi::allow) && screen.calls().empty(), "and is not answered by a click that was on its way");
    screen.ui.key(SDLK_ESCAPE);
    screen.frame();
    host.rows[0].awaiting += "\n改了";
    screen.frame();
    require(screen.images == 2 && screen.calls().empty(), "a new one does; nothing was answered meanwhile");
    require(screen.click("plugins", PluginUi::allow) && screen.calls().empty(), "a click that was already on its way is not a yes");
    screen.frame(), screen.frame();
    host.rows[0].awaiting += "\n每次購買上限：9,000,000 Zeny"; // changed under the player's finger
    {
        const auto at = *screen.ui.find("plugins")->centre_of(PluginUi::allow);
        screen.ui.mouse_down(at[0], at[1], screen.ctx);
        screen.ui.mouse_up();
        require(screen.calls().empty(), "nor is one for the question before");
    }
    screen.frame(), screen.frame(), screen.frame(), screen.frame();
    require(screen.click("plugins", PluginUi::allow) && screen.click("plugins", PluginUi::refuse) && screen.calls() == Calls{"accept ro-agent", "refuse ro-agent"},
            "允許 and 拒絕");

    // A program behind --control may stop a plugin and take rights away, but not give any.
    screen.ui.set_scripted(true);
    require(screen.click("plugins", PluginUi::allow) && screen.calls().empty(), "it cannot say yes");
    screen.shot("plugins", "manager-scripted");
    screen.click("plugins", PluginUi::tab, PluginUi::permission_tab);
    screen.click("plugins", PluginUi::read_all);
    host.rows[0].permissions = {"read.self"};
    screen.frame();
    screen.click("plugins", PluginUi::scroll_up);
    screen.click("plugins", PluginUi::permission, 1);
    screen.click("plugins", PluginUi::scroll_down);
    screen.click("plugins", PluginUi::permission, 11);
    screen.click("plugins", PluginUi::risk_yes);
    require(screen.calls().empty(), "nor permit anything");
    screen.click("plugins", PluginUi::risk_no);
    screen.click("plugins", PluginUi::scroll_up);
    require(screen.click("plugins", PluginUi::permission, 0) && screen.calls() == Calls{"ro-agent read.self off"}, "taking away is open to it");
    const auto money = host.money;
    screen.click("plugins", PluginUi::tab, PluginUi::limit_tab);
    screen.click("plugins", PluginUi::limit_field, 0);
    screen.ui.text_input("9");
    screen.ui.key(SDLK_RETURN);
    screen.frame();
    screen.click("plugins", PluginUi::limit_save);
    require(screen.calls().empty() && host.money.max_per_purchase == money.max_per_purchase, "nor raise a limit, by click or by Enter");
    require(screen.click("plugins", PluginUi::refuse) && screen.click("plugins", PluginUi::emergency) &&
                screen.calls() == Calls{"refuse ro-agent", "emergency"},
            "it may refuse and stop");
    screen.ui.set_scripted(false);
    screen.click("plugins", PluginUi::tab, PluginUi::status_tab);

    // No host: nothing is drawn, nothing is used.
    screen.ctx.plugins = nullptr;
    screen.frame();
    require(screen.images == 0 && screen.ui.marks().empty() && !screen.ui.contains(bx, by) && !screen.ui.key(SDLK_ESCAPE), "without a host there is nothing");
}

void panels(const TextRenderer& text) {
    FakePluginHost host;
    host.rows = {agent()};
    client::game_api::Panel panel;
    panel.plugin_id = "ro-agent", panel.panel_id = "main", panel.title = "自動助手", panel.revision = 3;
    panel.controls = *Json::parse(R"([{"id":"run","type":"button","label":"開始練功"},{"id":"mode","type":"select","label":"方案","options":["獵人練功","補貨","只撿物品"]},
        {"id":"loot","type":"toggle","label":"撿物品","value":true},{"id":"lost","type":"button","label":"沒排進去的按鈕"}])");
    panel.rows = *Json::parse(R"([{"type":"text","text":"正在移動到狩獵點，路上遇到魔物會先打完再走，血量低於四成就喝藥水。","tone":"good"},
        {"type":"pair","label":"目標","value":"波利"},{"type":"pair","label":"下一步","value":null},{"type":"bar","label":"HP","value":3200,"max":5000,"tone":"good"},
        {"type":"bar","label":"負重","value":120,"max":0},{"type":"controls","ids":["run","mode","loot","nothing"]},
        {"type":"table","columns":["物品","數量"],"rows":[["紅色藥水",25],["蝴蝶翅膀",null]]},{"type":"unheard of","text":"x"}])");
    host.shown = {panel};
    host.marks = *Json::parse(R"([{"shape":"cell","x":10,"y":12,"label":"目標"}])");
    Screen screen(text, host);
    const std::string name = "ro-agent/main";
    require(screen.images == 2 && screen.ui.marks().size() == 1, "a registered panel is shown, and its marks");
    screen.shot(name, "panel");
    require(screen.click(name, PluginUi::control, 0) && screen.calls() == Calls{"ro-agent/main/run r3 ''"}, "a button");
    require(screen.click(name, PluginUi::control, 2) && screen.calls() == Calls{"ro-agent/main/loot r3 'false'"}, "a toggle that was on");
    require(screen.click(name, PluginUi::control, 2) && screen.calls() == Calls{"ro-agent/main/loot r3 'true'"}, "and back");
    require(screen.click(name, PluginUi::control, 3) && screen.calls() == Calls{"ro-agent/main/lost r3 ''"}, "a control in no row is still there");
    require(screen.click(name, PluginUi::control, 1) && screen.calls().empty(), "a list opens");
    screen.shot(name, "panel-list");
    require(screen.click(name, PluginUi::option, 1) && screen.calls() == Calls{"ro-agent/main/mode r3 '補貨'"}, "and gives the option's text");
    require(!screen.ui.find(name)->centre_of(PluginUi::option), "then it is closed");

    // Many rows: the wheel and the arrows reach the last one, and nothing is drawn outside.
    Json::Array rows;
    for (int i = 0; i < 100; ++i) rows.push_back(Json(Json::Object{{"type", Json("pair")}, {"label", Json("第 " + std::to_string(i) + " 列")}, {"value", Json(i)}}));
    rows.push_back(Json(Json::Object{{"type", Json("controls")}, {"ids", Json(Json::Array{Json("run")})}}));
    host.shown[0].rows = Json(rows), host.shown[0].revision = 4;
    screen.frame();
    const auto* window = screen.ui.find(name);
    require(window->height() < 460 && !window->centre_of(PluginUi::control, 0), "a long panel stays small");
    for (int i = 0; i < 100; ++i) screen.ui.wheel(window->place.x + 50, window->place.y + 50, -1);
    screen.frame();
    screen.shot(name, "panel-scrolled");
    require(screen.click(name, PluginUi::control, 0) && screen.calls() == Calls{"ro-agent/main/run r4 ''"}, "the last row, with the new revision");

    require(screen.click(name, ui::Panel::close) && screen.images == 1, "closed");
    host.shown[0].revision = 5;
    screen.frame();
    require(screen.images == 1, "an update does not open it again");
    std::string reply;
    screen.ui.command("/plugin panel", reply);
    screen.frame();
    require(screen.images == 2, "/plugin panel does");
    // Its panel comes to the front while the question is open: 允許 is still what the player clicks.
    host.rows[0].awaiting = "方案：獵人練功";
    screen.frame();
    screen.ui.command("/plugin panel", reply);
    screen.frame(), screen.frame(), screen.frame();
    require(screen.click("plugins", PluginUi::allow) && screen.calls() == Calls{"accept ro-agent"}, "a panel never covers the question");
    host.rows[0].awaiting.clear();
    screen.ui.key(SDLK_ESCAPE);
    screen.frame();
    host.shown.clear();
    screen.frame();
    require(screen.images == 1 && !screen.ui.find(name), "gone with its plugin");

    // Hostile contents.
    panel.title = std::string(500, 'W') + "\n\x01";
    panel.controls = Json("x");
    panel.rows = *Json::parse(R"([{"type":"bar","label":"a","value":-5,"max":-1},{"type":"table","columns":[],"rows":[[],["a"]]},{"type":"controls","ids":[1,null]},
        {"type":"text"},{"type":"pair"},3,null,{"type":"text","text":"\u0000\u0001"}])");
    host.shown = {panel};
    screen.frame();
    require(screen.images == 2, "odd rows do no harm");
    screen.shot(name, "panel-odd");
}

// Permissions and limits come from a settings file: no 外掛 window, only the plugin's own panel.
void panel_only(const TextRenderer& text) {
    FakePluginHost host;
    host.source = "設定.yaml";
    host.rows = {agent()};
    auto& row = host.rows[0];
    row.state = "Waiting";
    Screen screen(text, host);
    const std::string stand_in = "ro-agent/", name = "ro-agent/main";
    const float bx = float(minimap_column::left(1024)) + 5, by = float(minimap_column::slot_y(minimap_column::plugin_slot)) + 5;
    const auto seen = [&](const std::string& what) {
        const auto* panel = screen.ui.find(what);
        return panel && panel->place.visible;
    };
    const auto run = [&](const std::string& line) {
        std::string reply;
        require(screen.ui.command(line, reply), "used: " + line);
        screen.frame();
        return reply;
    };
    const auto wait = [&] { screen.frame(), screen.frame(), screen.frame(); };
    require(text.measure("助手", 12) <= minimap_column::button_w - 4, "the button's label fits");
    require(screen.images == 2 && seen(stand_in) && !seen("plugins"), "nothing connected yet: a small panel says so");
    require(!screen.ui.find(stand_in)->centre_of(PluginUi::start), "and there is nothing to press while it waits");
    row.state = "Faulted", row.last_error = "外掛程式沒有回應，連線已關閉。";
    screen.frame();
    screen.shot(stand_in, "only-faulted");
    require(screen.click(stand_in, PluginUi::start) && screen.calls() == Calls{"start ro-agent"}, "開始");
    row.state = "Invalid";
    screen.frame();
    require(!screen.ui.find(stand_in)->centre_of(PluginUi::start), "one that cannot be loaded has no 開始");

    // The panel takes the place of the small one, and the other way round.
    client::game_api::Panel panel;
    panel.plugin_id = "ro-agent", panel.panel_id = "main", panel.title = "RO Agent", panel.revision = 1;
    panel.controls = *Json::parse(R"([{"id":"start","type":"button","label":"開始"},{"id":"pause","type":"button","label":"暫停"},{"id":"reload","type":"button","label":"重載設定"}])");
    panel.rows = *Json::parse(R"([{"type":"text","text":"正在移動到狩獵點"},{"type":"pair","label":"方案","value":"獵人練功"}])");
    screen.ui.mouse_down(30, 155, screen.ctx), screen.ui.mouse_move(230, 255, 1024, 768), screen.ui.mouse_up();
    const float x = screen.ui.find(stand_in)->place.x;
    host.shown = {panel}, row.state = "Active", row.last_error.clear();
    screen.frame();
    require(screen.images == 2 && seen(name) && !screen.ui.find(stand_in) && x > 200 && screen.ui.find(name)->place.x == x, "one panel, where the player put it");
    require(!screen.ui.find(name)->centre_of(PluginUi::start), "no strip while all is well");
    screen.shot(name, "only-panel");

    // The button and /plugin show and hide it, and nothing else.
    require(screen.ui.buttons_mouse_down(bx, by) && !seen(name), "the button hides it");
    screen.frame();
    require(screen.images == 1 && run("/plugin").empty() && seen(name) && run("/plugin panel").empty() && !seen(name), "/plugin and /plugin panel are the same");
    require(!screen.ui.key(SDLK_ESCAPE) && screen.ui.buttons_mouse_down(bx, by) && seen(name) && !screen.ui.key(SDLK_ESCAPE) && !seen("plugins"),
            "Escape leaves the panel alone, and there never is a window");

    // Paused by the host: the client's own line and 繼續, for the player's hand only.
    screen.ui.buttons_mouse_down(bx, by); // put away
    row.state = "Paused", row.last_error = "花費已超過你設定的累計上限，外掛已暫停。要改上限，請改「設定.yaml」，存檔後按「重載設定」。";
    screen.frame();
    require(seen(name), "a reason the player has not seen brings the panel up");
    require(screen.click(name, PluginUi::start) && screen.calls().empty(), "a click that was on its way when the strip came is not one on 繼續");
    wait();
    screen.shot(name, "only-paused");
    screen.ui.set_scripted(true);
    require(screen.click(name, PluginUi::start) && screen.calls().empty() && !run("/plugin start").empty() && screen.calls().empty(), "a program does not lift it");
    for (const std::string verb : {"stop", "restart"}) {
        require(!run("/plugin " + verb + " ro-agent").empty() && screen.calls().empty(), "nor by way of " + verb);
    }
    require(screen.click(name, PluginUi::control, 0) && screen.calls() == Calls{"ro-agent/main/start r1 ''"}, "nor by the plugin's own 開始");
    host.commands = {"agent"};
    run("/agent start");
    require(screen.calls() == Calls{"command /agent start"}, "nor by its command");
    screen.ui.set_scripted(false);
    require(screen.click(name, PluginUi::start) && screen.calls() == Calls{"start ro-agent"}, "繼續");
    require(screen.click(name, PluginUi::control, 0) && screen.calls() == Calls{"start ro-agent", "ro-agent/main/start r1 ''"}, "the plugin's own 開始 is heard");
    require(screen.click(name, PluginUi::control, 1) && screen.calls() == Calls{"ro-agent/main/pause r1 ''"}, "暫停 does not make it go on");
    run("/agent start");
    require(screen.calls() == Calls{"start ro-agent", "command /agent start"}, "nor is /agent start lost");
    require(run("/plugin start").empty() && screen.calls() == Calls{"start ro-agent"}, "/plugin start");
    screen.ui.buttons_mouse_down(bx, by);
    screen.frame();
    require(!seen(name), "seen once, it stays away when put away");
    row.state = "Active", row.last_error.clear();
    screen.frame();

    // A question: a small box with 允許 and 拒絕, and not one tab.
    row.awaiting = "方案：獵人練功\n地圖：斐揚迷宮 1 樓", row.asked_id = "1";
    screen.frame();
    require(seen("plugins"), "asked");
    screen.shot("plugins", "only-question");
    require(!screen.ui.find("plugins")->centre_of(PluginUi::tab) && !screen.ui.find("plugins")->centre_of(PluginUi::select), "only the question");
    require(screen.click("plugins", PluginUi::allow) && screen.calls().empty(), "not by a click that was on its way");
    wait();
    screen.ui.set_scripted(true);
    require(screen.click("plugins", PluginUi::allow) && screen.calls().empty(), "nor by a program");
    screen.ui.set_scripted(false);
    require(screen.ui.key(SDLK_ESCAPE) && !seen("plugins"), "put off");
    require(screen.ui.buttons_mouse_down(bx, by) && seen("plugins") && seen(name), "the button brings it back");
    screen.frame();
    require(screen.click("plugins", PluginUi::allow) && screen.calls() == Calls{"accept ro-agent"}, "允許");
    require(screen.click("plugins", PluginUi::refuse) && screen.calls() == Calls{"refuse ro-agent"}, "拒絕");
    row.awaiting.clear();
    screen.frame();
    require(!seen("plugins"), "answered, it is gone");

    // Gone: said in the panel and in the chat; an outside program can be waited for.
    host.shown.clear(), row.state = "Stopped";
    screen.frame();
    screen.ui.buttons_mouse_down(bx, by);
    require(!run("/agent start").empty() && screen.calls().empty() && seen(stand_in), "a command nobody would hear");
    screen.shot(stand_in, "only-stopped");
    run("/plugin attach"), run("/plugin stop");
    require(screen.calls() == Calls{"attach ro-agent", "emergency"}, "attach and the emergency stop have their words");
}

void commands(const TextRenderer& text) {
    std::string reply;
    PluginUi without;
    require(without.command("/plugin", reply) && !reply.empty(), "/plugin without a host says so and is not said aloud");
    require(!without.command("/agent start", reply) && !without.command("hello", reply), "everything else goes on as before");

    FakePluginHost host;
    host.rows = {agent()};
    Screen screen(text, host);
    const auto run = [&](const std::string& line) {
        reply.clear();
        const bool used = screen.ui.command(line, reply);
        screen.frame();
        return used;
    };
    require(run("/plugin") && screen.images == 2 && run("/PLUGIN") && screen.images == 1, "opens and closes the window");
    require(run("/plugin stop") && screen.calls() == Calls{"emergency"}, "stop without a name stops everything");
    require(run("/plugin start ro-agent") && run("/plugin pause") && run("/plugin restart ro-agent") && run("/plugin stop ro-agent") &&
                screen.calls() == Calls{"start ro-agent", "pause ro-agent", "stop ro-agent", "start ro-agent", "stop ro-agent"},
            "the others take a name, or the only plugin");
    require(run("/plugin start nobody") && !reply.empty() && run("/plugin dance") && !reply.empty() && screen.calls().empty(), "unknown names and verbs");
    require(run("/plugin list") && reply.find("ro-agent") != std::string::npos, "the list");
    require(run("/agent start") && !reply.empty() && screen.calls().empty(), "a plugin that is not running: said to the player, not to the chat");
    require(!run("/who") && !run("hello") && !run("/"), "not the plugin's");
    host.commands = {"agent"};
    require(run("/agent start") && screen.calls() == Calls{"command /agent start"}, "a running plugin's own command");
}

void keys() {
    FakePluginHost host;
    host.keys = {"Ctrl+Shift+F9", "F", "Alt+E", "Return", "F11"};
    KeyBindings bindings;
    const auto press = [&](SDL_Keycode key, int mod, bool typing = false, bool by_hand = true) { return handle_key(&host, bindings, key, SDL_Keymod(mod), typing, by_hand); };
    require(press(SDLK_F12, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT) && press(SDLK_F12, SDL_KMOD_RCTRL | SDL_KMOD_RSHIFT, true) && host.calls == Calls{"emergency", "emergency"},
            "the emergency stop, also while typing");
    host.calls.clear();
    require(!press(SDLK_F12, SDL_KMOD_LCTRL) && host.calls.empty(), "not a part of it");
    require(press(SDLK_F9, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT) && host.calls == Calls{"key Ctrl+Shift+F9"}, "a plugin's key");
    host.calls.clear();
    require(press(SDLK_F9, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT, false, false) && host.calls == Calls{"script key Ctrl+Shift+F9"}, "the host is told that a script pressed it");
    require(!press(SDLK_F9, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT, true), "not while typing");
    require(!press(SDLK_E, SDL_KMOD_LALT) && !press(SDLK_F, 0) && !press(SDLK_RETURN, 0), "the client's own keys stay the client's");
    bindings.set_custom(*KeyBindings::find(emergency_key), KeyCombo{SDLK_F11, false, false, false});
    host.calls.clear();
    require(press(SDLK_F11, 0) && host.calls == Calls{"emergency"} && !press(SDLK_F12, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT), "moved by the player");
    require(!handle_key(nullptr, bindings, SDLK_F11, SDL_KMOD_NONE, false, true), "no host");
}

void consent_box(const TextRenderer& text) {
    FakePluginHost host;
    host.rows = {agent()};
    ConsentAsk ask;
    ask.id = "ro-agent", ask.name = "自動助手", ask.version = "1.0.0";
    ask.folder = "D:/遊戲/一個很長很長的資料夾名稱/而且裡面還有另一個很長的資料夾名稱/client/plugins/ro-agent";
    ask.required = {"read.self", "read.world", "read.bag", "read.skills", "query.catalog", "query.path", "ui.panel", "control.acquire", "act.move", "act.attack",
                    "act.skill", "act.item", "act.session.login", "act.char.select"};
    ask.optional = {{"act.shop.buy"}, {"act.storage.deposit"}, {"act.char.create"}, {"act.navigate"}};
    ConsentBox box;
    const auto middle = [&](const Consent& consent, const std::string& id) {
        const auto* c = box.panel(text, consent, 1280, 720, std::nullopt).find(id);
        require(c != nullptr, "the box has " + id);
        return c ? ui::Rect{c->rect.x + c->rect.w / 2, c->rect.y + c->rect.h / 2, 0, 0} : ui::Rect{};
    };
    const auto click = [&](Consent& consent, const std::string& id) {
        const auto at = middle(consent, id);
        box.mouse_down(consent, at.x, at.y);
    };
    {
        Consent consent({ask}, host);
        box.key(consent, SDLK_RETURN, false);
        box.mouse_down(consent, 640, 600);
        require(consent.visible() && host.calls.empty(), "nothing counts before the box was on screen");
        const auto& panel = box.panel(text, consent, 1280, 720, std::nullopt);
        save(panel.image.image, "consent");
        require(panel.y >= 0 && panel.y + int(panel.image.image.height) <= 720, "it fits a small window");
        box.key(consent, SDLK_RETURN, true);
        require(consent.visible(), "a held key does not answer");
        box.key(consent, SDLK_RETURN, false);
        require(!consent.visible() && host.calls.empty(), "Enter refuses: that is where the focus starts");
    }
    box = {};
    {
        Consent consent({ask}, host);
        click(consent, "optional1");
        click(consent, "optional2");
        click(consent, "optional2");
        save(box.panel(text, consent, 1280, 720, std::nullopt).image.image, "consent-ticked");
        require(consent.visible() && host.calls.empty(), "ticks alone grant nothing");
        click(consent, "allow");
        require(!consent.visible() && std::ranges::count(host.calls, "ro-agent act.storage.deposit on") == 1 &&
                    std::ranges::count(host.calls, "ro-agent act.char.create off") == 1 && std::ranges::count(host.calls, "ro-agent read.self on") == 1 &&
                    host.calls.back() == "start ro-agent",
                "allowed with the ticked one");
    }
    host.calls.clear();
    box = {};
    {
        Consent consent({ask}, host);
        (void)box.panel(text, consent, 1280, 720, std::nullopt);
        box.key(consent, SDLK_ESCAPE, false);
        require(!consent.visible() && host.calls.empty(), "Escape refuses");
    }
    {
        auto second = ask;
        second.id = "other";
        Consent consent({ask, second}, host);
        const auto at = middle(consent, "allow");
        box.mouse_down(consent, at.x, at.y);
        host.calls.clear();
        box.mouse_down(consent, at.x, at.y); // the second click of a double click
        require(consent.visible() && consent.ask().id == "other" && host.calls.empty(), "a double click does not allow the next plugin unseen");
        for (int i = 0; i < 5; ++i) {
            (void)box.panel(text, consent, 1280, 720, std::nullopt);
            box.key(consent, SDLK_TAB, false); // refuse -> the four ticks -> allow
        }
        box.key(consent, SDLK_SPACE, false);
        require(!consent.visible() && host.calls.back() == "start other", "by keyboard");
    }
}

// --- make_plugin_host() -------------------------------------------------------------

struct FakeCore final : Host {
    HostSetup setup;
    HostSettings settings;
    FakePluginHost inner;
    bool up = false;
    explicit FakeCore(HostSetup s) : setup(std::move(s)), settings(setup.store->load()) {
        for (const auto& manifest : setup.manifests) {
            PluginRow row;
            row.id = manifest.id, row.name = manifest.name, row.state = "Disabled";
            row.permissions.assign(settings.granted[manifest.id].begin(), settings.granted[manifest.id].end());
            inner.rows.push_back(row);
        }
    }
    void pump(client::game_api::GamePort&, double) override {}
    void player_acted(client::game_api::Input) override {}
    void emergency_stop() override { inner.emergency_stop(); }
    void shutdown() override {}
    std::vector<PluginRow> plugins() const override { return inner.rows; }
    void start(const std::string& id) override { inner.start(id); }
    void stop(const std::string& id) override { inner.stop(id); }
    void pause(const std::string& id) override { inner.pause(id); }
    void confirm_active(const std::string& id, bool ok) override { inner.confirm_active(id, ok); }
    void set_permission(const std::string& id, const std::string& name, bool on) override {
        inner.set_permission(id, name, on);
        if (on) settings.granted[id].insert(name);
        else settings.granted[id].erase(name);
        setup.store->save(settings);
    }
    client::game_api::Limits limits() const override { return settings.limits; }
    void set_limits(const client::game_api::Limits& limits) override { settings.limits = limits, inner.calls.push_back("new budget"); }
    void replace_limits(const client::game_api::Limits& limits) override { settings.limits = limits, inner.calls.push_back("limits"); }
    std::vector<client::game_api::Panel> panels() const override { return {}; }
    void panel_control(const std::string&, const std::string&, const std::string&, std::uint64_t, const std::string&) override {}
    Json overlay() const override { return {}; }
    bool local_command(const std::string&) override { return false; }
    bool key_pressed(const std::string&, bool) override { return false; }
    void forget_game() override {}
    void offer_attach(const std::string& id) override { inner.offer_attach(id); }
    void start_own(const std::string& id) override { inner.start_own(id); }
    std::uint16_t port() const override { return 0; }
    bool connected(const std::string&) const override { return up; }
};

struct FakeGame final : client::game_api::GamePort {
    using Section = client::game_api::Section;
    bool in_game = false;
    std::vector<std::string> sections() const override { return {}; }
    std::vector<std::string> actions() const override { return {}; }
    std::vector<std::string> queries() const override { return {}; }
    std::uint64_t session_serial() const override { return 1; }
    std::uint64_t map_serial() const override { return 1; }
    std::optional<Section> section(const std::string& name) override {
        if (!in_game) return std::nullopt;
        Section out;
        if (name == "session") out.value.set("map", "prontera");
        else out.value.set("name", "測試").set("jobName", "獵人").set("baseLevel", 60);
        return out;
    }
    std::vector<client::game_api::GameEvent> take_events() override { return {}; }
    client::game_api::Started check(const client::game_api::Action&) override { return {}; }
    client::game_api::Started start(const client::game_api::Action&) override { return {}; }
    client::game_api::Polled poll(const client::game_api::Action&) override { return {}; }
    bool cancel(const client::game_api::Action&) override { return true; }
    void stop_automation(bool) override {}
    client::game_api::Price price_of(const client::game_api::Action&) override { return {}; }
    std::int64_t zeny() const override { return 0; }
    Json query(const std::string&, const Json&, std::string&) override { return {}; }
    Json login_call(const std::string&, const Json&, std::string&) override { return {}; }
};

void whole(const fs::path& root) {
    const auto write_plugin = [&](const std::string& id) {
        const auto folder = root / "plugins" / id;
        fs::create_directories(folder);
        std::ofstream(folder / "a.exe") << "x";
        std::ofstream(folder / "plugin.json") << R"({"id":")" << id << R"(","name":"N","version":"1.0.0","client_api":{"major":1},
            "executable":{"windows":"a.exe","linux":"a.exe","macos":"a.exe"},"permissions":["read.self","act.move"],"optional_permissions":["act.item"]})";
    };
    HostPlaces places{root / "plugins", root / "data", root / "data" / "p.plugins.json"};
    FakeCore* core = nullptr;
    int built = 0;
    const CoreFactory factory = [&](HostSetup setup) {
        ++built;
        auto out = std::make_unique<FakeCore>(std::move(setup));
        core = out.get();
        return out;
    };
    client::Options options;
    options.online = true;
    require(!make_plugin_host(options, places, factory) && built == 0 && !fs::exists(places.root), "no plugins, no flags: no host, no files");
    write_plugin("one");
    options.no_plugins = true;
    require(!make_plugin_host(options, places, factory) && built == 0, "--no-plugins");
    options.no_plugins = false;
    options.given.insert("--ui-test");
    require(!make_plugin_host(options, places, factory) && built == 0, "a test mode");
    options.given.clear();

    {
        auto host = make_plugin_host(options, places, factory);
        require(host && core->setup.start_ids.empty() && core->setup.attach_id.empty() && !login_consent(host.get())->visible(),
                "installed but not asked for: listed, not started, nobody is asked");
        require(host->plugins().size() == 1, "listed");
    }
    write_plugin("two");
    fs::create_directories(root / "plugins" / "bad");
    std::ofstream(root / "plugins" / "bad" / "plugin.json") << "{}";
    const auto wait_file = root / "wait.json";
    options.plugins = {"two", "nobody", "one"}, options.plugin_attach = path_utf8(wait_file), options.plugin_allow_active = {"two"};
    {
        auto host = make_plugin_host(options, places, factory);
        require(core->setup.attach_id == "two" && core->setup.start_ids == std::vector<std::string>{"one"} && core->setup.allow_active.contains("two"),
                "the first one named waits for the outside program, the other is started");
        const auto rows = host->plugins();
        require(rows.size() == 3 && rows.back().state == "Invalid" && !rows.back().last_error.empty(), "the bad one is listed with its reason");
        const auto& reserved = core->setup.reserved_commands;
        require(std::ranges::find(reserved, "plugin") != reserved.end() && std::ranges::find(reserved, "guild") != reserved.end() &&
                    std::ranges::find(reserved, "agent") == reserved.end(),
                "the client's own commands are reserved");
        auto& consent = *login_consent(host.get());
        require(consent.visible() && consent.ask().id == "two" && !fs::exists(wait_file), "asked for the player's consent first");
        consent.refuse();
        std::ifstream in(wait_file);
        const auto told = Json::parse(std::string(std::istreambuf_iterator<char>(in), {}));
        require(told && (*told)["refused"].as_bool() && core->inner.calls.empty(), "the waiting program is told of the refusal");
        require(consent.ask().id == "one", "then the next");
        consent.allow();
        require(core->inner.calls.back() == "start one" && !consent.visible(), "allowed");
    }
    require(!fs::exists(wait_file), "the file goes with the client");
    {
        auto host = make_plugin_host(options, places, factory);
        auto& consent = *login_consent(host.get());
        require(consent.visible() && consent.ask().id == "two", "the saved grant is not asked for again, the refused one is");
        consent.refuse();
        require(!consent.visible(), "one was saved");

        core->inner.rows[0].state = "Quiescing"; // one
        core->inner.calls.clear();
        host->stop("one");
        host->start("one");
        FakeGame game;
        host->pump(game, 0);
        require(core->inner.calls == Calls{"stop one"}, "a restart waits until the plugin is gone");
        core->inner.rows[0].state = "Stopped";
        host->pump(game, 100);
        host->pump(game, 200);
        require(core->inner.calls == Calls{"stop one", "start one"}, "and then starts it once");
        core->inner.rows[0].state = "Quiescing";
        host->start("one");
        host->emergency_stop();
        core->inner.rows[0].state = "Stopped";
        host->pump(game, 300);
        require(core->inner.calls.back() == "emergency", "the emergency stop forgets a waiting start");

        auto* attach = dynamic_cast<AttachHost*>(host.get());
        require(attach != nullptr, "can wait for a program at run time");
        if (attach) attach->offer_attach("one");
        require(core->inner.calls.back() == "attach one", "passed to the core");
        game.in_game = true, core->up = true;
        host->pump(game, 5000);
        bool seen = false;
        for (const auto& entry : fs::directory_iterator(places.root / "runtime" / "instances")) {
            std::ifstream in(entry.path());
            const auto info = Json::parse(std::string(std::istreambuf_iterator<char>(in), {}));
            seen |= info && (*info)["characterName"].as_string() == "測試" && (*info)["map"].as_string() == "prontera" && (*info)["attached"].as_bool() &&
                    (*info)["level"].as_number() == 60 && !(*info)["server"].as_string().empty();
        }
        require(seen, "the instance file names the character");
    }
    const auto request = places.root / "runtime" / "instances" / (std::to_string(own_pid()) + ".attach");
    const auto ask_for = [&](const std::string& id) { std::ofstream(request) << R"({"plugin":")" << id << R"("})"; };
    const auto told = [&] {
        std::ifstream in(places.root / "runtime" / "instances" / (std::to_string(own_pid()) + ".json"));
        return Json::parse(std::string(std::istreambuf_iterator<char>(in), {})).value_or(Json());
    };
    { // Started by the program outside: "start" in the game must not bring a second copy that keeps it out.
        auto host = make_plugin_host(options, places, factory);
        while (login_consent(host.get())->visible()) login_consent(host.get())->refuse();
        auto& two = *std::ranges::find(core->inner.rows, "two", &PluginRow::id);
        auto& attach = dynamic_cast<AttachHost&>(*host);
        FakeGame game;
        core->inner.calls.clear();
        for (const auto* state : {"Disabled", "Stopped", "Faulted"}) {
            two.state = state;
            attach.start_own("two");
            require(core->inner.calls.back() == "attach two", std::string("start waits for the program outside again: ") + state);
        }
        attach.start_own("one");
        require(core->inner.calls.back() == "start one", "another plugin is launched here as before");
        two.state = "Stopped", core->inner.calls.clear();
        ask_for("two");
        host->pump(game, 2000);
        require(core->inner.calls == Calls{"attach two"} && !fs::exists(request), "a window opened again is let in after a stop");
        two.state = "Active", core->up = true, core->inner.calls.clear();
        ask_for("two");
        host->pump(game, 4000);
        require(core->inner.calls.empty() && !fs::exists(request), "one that is connected from outside is not sent away");
    }
    options.plugins.clear(), options.plugin_attach.clear();
    { // Started by hand, with the copy that the client itself launched.
        auto host = make_plugin_host(options, places, factory);
        auto& two = *std::ranges::find(core->inner.rows, "two", &PluginRow::id);
        auto& attach = dynamic_cast<AttachHost&>(*host);
        FakeGame game;
        core->inner.calls.clear();
        ask_for("two");
        host->pump(game, 0);
        require(core->inner.calls.empty() && !fs::exists(request), "nobody comes in where the player let nothing run");
        attach.start_own("two");
        two.state = "Active";
        host->pump(game, 2000);
        require(told()["ownPlugins"].as_array().size() == 1 && !told()["attached"].as_bool(), "the file says that a copy of ours runs");
        core->inner.calls.clear();
        ask_for("two");
        host->pump(game, 4000);
        require(core->inner.calls == Calls{"stop two"}, "our copy is sent away first");
        two.state = "Quiescing";
        host->pump(game, 4100);
        host->start("two");
        require(core->inner.calls == Calls{"stop two"}, "nobody is let in, and nothing started, before it is gone");
        two.state = "Stopped";
        host->pump(game, 4200);
        host->pump(game, 4300);
        require(core->inner.calls == Calls{"stop two", "attach two"}, "then the place is given, once");
        two.state = "Stopped";
        attach.start_own("two");
        two.state = "Active", core->up = false;
        attach.offer_attach("two"); // the core refuses it
        host->pump(game, 5200);
        require(told()["ownPlugins"].as_array().size() == 1, "asked to wait while our copy runs, it is still ours");
        core->inner.calls.clear();
        two.state = "Active", core->up = false;
        host->stop("two");
        two.state = "Stopped";
        attach.start_own("two");
        two.state = "Active", core->inner.calls.clear();
        ask_for("two");
        host->pump(game, 6000);
        host->stop("two"); // the player's stop
        two.state = "Stopped";
        host->pump(game, 6100);
        require(core->inner.calls.back() == "stop two", "the player's stop is stronger than the request");
    }
    require(!fs::exists(request), "no request stays behind");
    options.plugins = {"two", "nobody", "one"}, options.plugin_attach = path_utf8(wait_file);
    const auto instance = places.root / "runtime" / "instances" / (std::to_string(own_pid()) + ".json");
    require(!fs::exists(instance), "and goes with the client");

    // --plugin-policy: from the settings file of whoever started the client, and from there alone.
    const auto policy_file = root / path_from("規則.json");
    const auto write_policy = [&](const std::string& permissions, const std::string& total) {
        std::ofstream(policy_file) << R"({"version":1,"plugin":"two","source":"設定.yaml","permissions":[)" << permissions
                                   << R"(],"limits":{"maxPerPurchase":null,"maxTotal":)" << total << R"(,"minZenyLeft":0},"allowActive":true})";
    };
    const auto kept = [&] {
        std::ifstream in(places.settings, std::ios::binary);
        return std::string(std::istreambuf_iterator<char>(in), {});
    };
    options.plugins = {"two"}, options.plugin_allow_active.clear(), options.plugin_policy = path_utf8(policy_file);
    const auto saved = kept();
    {
        std::ofstream(policy_file) << "{";
        auto host = make_plugin_host(options, places, factory);
        require(host->settings_source().empty() && login_consent(host.get())->visible() && !core->setup.allow_active.contains("two"),
                "a damaged one at the start allows nothing: the player is asked");
    }
    write_policy(R"("read.self","act.move","act.item")", "null");
    {
        auto host = make_plugin_host(options, places, factory);
        require(!login_consent(host.get())->visible() && core->setup.allow_active.contains("two") && host->settings_source() == "設定.yaml" &&
                    core->setup.settings_source == "設定.yaml" && host->limits().max_total == client::game_api::unlimited_zeny,
                "nobody is asked, and the limits are the file's");
        FakeGame game;
        double now = 0;
        const auto later = [&] {
            core->inner.calls.clear();
            host->pump(game, now += 1100);
            return core->inner.calls;
        };
        require(later().empty(), "the same file changes nothing");
        write_policy(R"("read.self","act.move")", "null");
        require(later() == Calls{"two act.item off"}, "one permission less, and the budget is not begun anew");
        write_policy(R"("read.self","act.move","act.item")", "500");
        require(later() == Calls{"two act.item on", "limits"} && host->limits().max_total == 500, "given back, with another limit");
        std::ofstream(policy_file) << R"({"version":1)";
        require(later().empty() && host->limits().max_total == 500, "a mistake in it leaves the old one in force");
        fs::remove(policy_file);
        require(later().empty() && later().empty() && later().empty() && host->limits().max_total == 500 && !host->settings_source().empty(), "so does its loss");
        write_policy(R"("read.self","act.move","act.item")", "700");
        require(later() == Calls{"limits"}, "and it is followed again");
    }
    write_policy(R"("read.self")", "null");
    options.plugins = {"one", "two"};
    {
        auto host = make_plugin_host(options, places, factory);
        require(!login_consent(host.get())->visible() && core->setup.attach_id == "two" && core->setup.start_ids.empty() && host->plugins().size() == 1 &&
                    host->plugins()[0].id == "two",
                "what the file lacks is not asked for either, and it is for one plugin");
    }
    require(kept() == saved, "the client's own file is not touched");
    options.plugin_policy.clear();

    options.prefs_file = path_utf8(root / "x" / "main.ini");
    require(host_places(options).settings == root / "x" / "main.plugins.json", "the settings lie beside the preferences, in a file of their own");
    options.no_prefs = true;
    require(host_places(options).settings.empty() && host_places(options).root.empty(), "--no-prefs: no files");
}

} // namespace

int main(int argc, char** argv) {
    if (argc > 1) gallery = path_from(argv[1]);
    const auto root = fs::absolute("plugin_ui_test_files");
    fs::remove_all(root);
    try {
        keys();
        whole(root);
        const auto font = TextRenderer::find_system_font();
        if (!font) {
            std::cout << "plugin_ui_test: no system font, the windows were not tested\n";
        } else {
            const TextRenderer text(*font);
            manager(text);
            panels(text);
            commands(text);
            panel_only(text);
            consent_box(text);
        }
    } catch (const std::exception& error) {
        require(false, std::string("exception: ") + error.what());
    }
    std::error_code ignored;
    fs::remove_all(root, ignored);
    if (failures) return 1;
    std::cout << "plugin_ui_test: all passed\n";
    return 0;
}
