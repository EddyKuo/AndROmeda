// The plugin host's side of ClientApp (ro_client/src/app/client_game_api.hpp, plugin_session.hpp): the packets
// that actions really send, and whose input ends them. A ClientApp without a window or GL context, an Online
// with a loopback link that this test reads, and a host that does what the test says. No game server.
#ifdef _WIN32
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN // rpcndr.h has a macro named small
#include <winsock2.h>
#include <ws2tcpip.h>
using Socket = SOCKET;
#else
#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <unistd.h>
using Socket = int;
#endif

#include "app/client_app.hpp"
#include "app/client_game_api.hpp"
#include "app/client_options.hpp"
#include "app/plugin_session.hpp"

#include <algorithm>
#include <chrono>
#include <cstring>
#include <functional>
#include <iostream>
#include <memory>
#include <string>
#include <thread>
#include <vector>

namespace {

namespace protocol = ro::protocol;
using namespace client::game_api;
using protocol::Bytes;

int failures = 0;
void check(bool ok, const std::string& what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}

constexpr std::uint32_t self = 2000000, poring = 110000001, npc = 110000050;

Bytes packet(std::uint16_t id, std::size_t size) {
    Bytes out(size, 0);
    out[0] = std::uint8_t(id), out[1] = std::uint8_t(id >> 8);
    return out;
}
Bytes& put(Bytes& out, std::size_t at, std::uint32_t value, int bytes) {
    for (int i = 0; i < bytes; ++i) out[at + std::size_t(i)] = std::uint8_t(value >> (8 * i));
    return out;
}
void put_text(Bytes& out, std::size_t at, const std::string& value) { std::memcpy(out.data() + at, value.data(), value.size()); }

// ZC_NOTIFY_STANDENTRY, the offsets of ro_core/tests/protocol_test.cpp.
Bytes unit(std::uint8_t kind, std::uint32_t id, std::uint16_t job, unsigned x, unsigned y, const std::string& name) {
    auto out = packet(protocol::zc_unit_idle, 108);
    put(out, 2, 108, 2);
    out[4] = kind;
    put(out, 5, id, 4), put(out, 13, 200, 2), put(out, 23, job, 2);
    out[63] = std::uint8_t(x >> 2);
    out[64] = std::uint8_t((x << 6) | ((y >> 4) & 0x3f));
    out[65] = std::uint8_t(y << 4);
    put(out, 69, 1, 2), put(out, 73, std::uint32_t(-1), 4), put(out, 77, std::uint32_t(-1), 4);
    put_text(out, 84, name);
    return out;
}

// The other end of the map connection: what the client has sent.
class Server {
public:
    Server() {
#ifdef _WIN32
        WSADATA data;
        (void)WSAStartup(MAKEWORD(2, 2), &data);
#endif
        socket_ = ::socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        ok_ = ::bind(socket_, reinterpret_cast<sockaddr*>(&address), sizeof address) == 0 && ::listen(socket_, 4) == 0;
#ifdef _WIN32
        int size = sizeof address;
#else
        socklen_t size = sizeof address;
#endif
        ::getsockname(socket_, reinterpret_cast<sockaddr*>(&address), &size);
        port_ = ntohs(address.sin_port);
    }
    [[nodiscard]] bool ok() const { return ok_; }
    [[nodiscard]] std::unique_ptr<ro::net::Connection> connect() {
        auto out = std::make_unique<ro::net::Connection>("127.0.0.1", port_, lengths_, "test");
        peer_ = ::accept(socket_, nullptr, nullptr);
        return out;
    }
    // Everything since the last call.
    Bytes sent() {
        Bytes out;
        for (;;) {
            fd_set set;
            FD_ZERO(&set);
            FD_SET(peer_, &set);
            timeval wait{0, 50000};
            if (::select(int(peer_) + 1, &set, nullptr, nullptr, &wait) <= 0) return out;
            char buffer[4096];
            const auto n = ::recv(peer_, buffer, sizeof buffer, 0);
            if (n <= 0) return out;
            out.insert(out.end(), buffer, buffer + n);
        }
    }

private:
    Socket socket_{}, peer_{};
    bool ok_ = false;
    std::uint16_t port_ = 0;
    protocol::PacketLengths lengths_;
};

Bytes operator+(Bytes a, const Bytes& b) {
    a.insert(a.end(), b.begin(), b.end());
    return a;
}

ro::GatMap flat(unsigned width, unsigned height) {
    std::vector<std::byte> out(14 + std::size_t(width) * height * 20);
    std::memcpy(out.data(), "GRAT\1\2", 6);
    std::memcpy(out.data() + 6, &width, 4);
    std::memcpy(out.data() + 10, &height, 4);
    return ro::GatMap(out);
}

// What the test's host has seen; it outlives the host.
struct Seen {
    std::vector<std::string> log;
    std::string state = "Active";
    bool controls = true;
    std::function<void(GamePort&)> work; // done once in the next pump
};

class FakeHost final : public PluginHost {
public:
    explicit FakeHost(Seen& seen) : seen_(seen) {}
    void pump(GamePort& game, double) override {
        if (auto work = std::exchange(seen_.work, {})) work(game);
    }
    void player_acted(Input what) override {
        seen_.log.push_back("acted " + std::to_string(int(what)));
        seen_.controls = false;
    }
    void emergency_stop() override {}
    void shutdown() override { seen_.log.push_back("shutdown"); }
    std::vector<PluginRow> plugins() const override {
        PluginRow row;
        row.id = "bot", row.state = seen_.state, row.controls = seen_.controls;
        return {row};
    }
    void start(const std::string&) override {}
    void stop(const std::string&) override {}
    void pause(const std::string&) override {}
    void confirm_active(const std::string&, bool) override {}
    void set_permission(const std::string&, const std::string&, bool) override {}
    Limits limits() const override { return {}; }
    void set_limits(const Limits&) override {}
    std::vector<Panel> panels() const override { return {}; }
    void panel_control(const std::string&, const std::string&, const std::string&, std::uint64_t, const std::string&) override {}
    Json overlay() const override { return {}; }
    bool local_command(const std::string&) override { return false; }
    bool key_pressed(const std::string&, bool) override { return false; }

private:
    Seen& seen_;
};

Action action(const std::string& kind, Json args = Json(Json::Object{})) {
    static int tickets = 0;
    return {"t" + std::to_string(++tickets), kind, std::move(args)};
}
Json cell(int x, int y) { return Json(Json::Object{{"x", x}, {"y", y}}); }

// A ClientApp as run() makes it, without what is drawn.
struct Client {
    client::Options options;
    ro::Vfs files;
    LoginScreenOptions login_options;
    std::optional<ro::AppearanceDb> db;
    std::optional<ro::net::Account> account;
    bool save_id = false;
    protocol::PacketLengths lengths;
    std::optional<ro::net::Ticket> ticket;
    std::string map_name = "prontera";
    std::optional<ro::ResolvedAppearance> doll;
    std::optional<TextRenderer> text;
    std::optional<protocol::LoginAccepted> resume;
    std::unique_ptr<client::ClientApp> app;
    Server& server;

    explicit Client(Server& s) : server(s) {
        options.mute = true;
        app = std::make_unique<client::ClientApp>(client::ClientStartup{options, files, nullptr, login_options, db, account, save_id, lengths,
                                                                        ticket, map_name, doll, text, nullptr, resume});
        app->world.name = "prontera";
        app->world.map.reset(new ro::MapScene{.scene = {}, .ground = {}, .altitude = flat(100, 100)});
        connect();
    }
    void connect() {
        ro::net::Ticket t;
        t.login.account_id = self;
        t.character.char_id = 150000, t.character.name = "Tester", t.character.job = 7;
        t.character.base_level = 50, t.character.hp = 900, t.character.max_hp = 1000;
        t.zone.map = "prontera.gat";
        app->online.reset();
        app->online.emplace(options, t, server.connect());
    }
    void receive(const Bytes& bytes) {
        const auto id = std::uint16_t(bytes[0] | bytes[1] << 8);
        check(client::Online::dispatcher().dispatch(id, *app->online, bytes, app->world, app->hero, [](const std::string&) {}),
              "no handler for packet " + std::to_string(id));
    }
    void enter(unsigned x, unsigned y) {
        auto out = packet(protocol::zc_npcack_mapmove, 22);
        put_text(out, 2, "prontera.gat");
        put(out, 18, x, 2), put(out, 20, y, 2);
        receive(out);
        std::this_thread::sleep_for(std::chrono::milliseconds(1050)); // Online::ready()
        (void)server.sent();
    }

    // One frame in ClientApp::frame()'s order; hand: what the player does in it.
    void frame(const std::function<void()>& hand = {}) {
        auto& api = *app->game_api;
        api.pump();
        api.before_input();
        if (hand) hand();
        api.after_input();
    }
};

struct Bench {
    Server server;
    Seen seen;
    client::PluginSession session{std::make_unique<FakeHost>(seen)};
    Client client{server};
    client::ClientApp& app = *client.app;
    Bench() { app.game_api = std::make_shared<client::GameApi>(app, session); }

    // Started by the host in one frame; what went out by its end.
    Bytes act(const Action& a, Verdict wanted, const std::string& what) {
        (void)server.sent();
        seen.work = [&](GamePort& game) {
            const auto started = game.start(a);
            check(started.verdict == wanted, what + ": verdict " + std::to_string(int(started.verdict)) + " " + started.reason);
        };
        client.frame();
        return server.sent();
    }
    Polled poll(const Action& a) {
        Polled out;
        seen.work = [&](GamePort& game) { out = game.poll(a); };
        client.frame();
        return out;
    }
    std::string key(std::uint32_t id) {
        const auto* found = session.game().reader().unit_key(id);
        return found ? *found : std::string{};
    }
};

void packets(Bench& b) {
    auto& c = b.client;
    c.frame();
    check(b.session.game().section("session")->value["scene"].as_string() == "map", "the game is the scene");
    check(b.act(action("move_to", cell(55, 50)), Verdict::dispatched, "walk") == protocol::encode_request_move({55, 50}), "walk packet");
    check(b.act(action("move_to", cell(500, 50)), Verdict::refused, "off the map").empty(), "a refusal sends nothing");

    c.receive(unit(5, poring, 1002, 52, 50, "Poring"));
    c.receive(unit(6, npc, 53, 49, 50, "Kafra"));
    c.frame();
    const auto monster = b.key(poring), kafra = b.key(npc);
    const auto fight = action("attack", Json(Json::Object{{"target", monster}}));
    check(b.act(fight, Verdict::dispatched, "attack") == protocol::encode_attack(poring), "attack packet");
    const auto stop = b.act(action("stop_attack"), Verdict::done, "stop attacking");
    check(stop == protocol::encode_stop_attack(), "stop packet");
    check(b.act(action("attack", Json(Json::Object{{"target", kafra}})), Verdict::refused, "attack an NPC").empty(), "an NPC is no target");
    check(b.act(action("dialog_talk", Json(Json::Object{{"target", kafra}})), Verdict::dispatched, "talk") ==
              protocol::encode_contact_npc(npc), "talk packet");
    check(b.seen.log.empty(), "nothing of a plugin's own counts as the player");
}

void dialog(Bench& b) {
    auto& c = b.client;
    protocol::NpcDialog say;
    const auto show = [&](protocol::NpcDialog::Kind kind) {
        say.kind = kind, say.npc = npc;
        b.app.npc_window.apply(say);
        b.app.game_api->note_dialog(say);
        c.frame();
    };
    say.message = "Hello";
    show(protocol::NpcDialog::Kind::say);
    say.options = {"Save", "", "Leave"};
    show(protocol::NpcDialog::Kind::menu);
    const auto value = b.session.game().section("dialog")->value;
    check(value["kind"].as_string() == "menu", "a menu");
    const auto choose = [&](int step, const char* words) {
        return action("dialog_choose", Json(Json::Object{{"step", step}, {"option", 0}, {"text", words}}));
    };
    const int step = int(value["step"].as_number());
    check(b.act(choose(step + 1, "Save"), Verdict::refused, "another step").empty(), "an old page is not answered");
    check(b.act(choose(step, "Leave"), Verdict::refused, "other words").empty(), "nor an option that moved");
    check(b.act(choose(step, "Save"), Verdict::dispatched, "choose") == protocol::encode_choose_menu(npc, 1), "choice packet");
    b.app.npc_window.reset();
}

void takeover(Bench& b) {
    auto& c = b.client;
    const auto monster = b.key(poring);
    const auto fight = action("attack", Json(Json::Object{{"target", monster}}));
    (void)b.act(fight, Verdict::dispatched, "attack again");
    check(b.app.online->target() == poring, "at it");
    c.frame([&] { c.receive(unit(5, poring + 1, 1002, 54, 50, "Poring")); });
    check(b.seen.log.empty(), "a server push is not the player");
    c.frame([&] { b.app.online->request_move({40, 40}, b.app.hero); });
    check(b.seen.log == std::vector<std::string>{"acted 0"}, "the player walks: told in the same frame");
    check(b.server.sent() == protocol::encode_stop_attack() + protocol::encode_request_move({40, 40}), "and only the player's walk goes on");
    check(!b.app.online->target() && !b.app.game_api->plugin_controls(), "the fight is over");
    check(!b.app.online->sent_ids, "the packet tap is out again");

    b.seen.log.clear(), b.seen.controls = true;
    c.frame([&] { b.app.aiming.emplace(); b.app.aiming->skill = 5; });
    check(b.seen.log == std::vector<std::string>{"acted 2"}, "aiming a skill, before anything is sent");
    b.app.aiming.reset();

    b.seen.log.clear(), b.seen.controls = false, b.seen.state = "Stopped";
    c.frame(); // the host's rows are read after its pump
    c.frame([&] {
        check(!b.app.online->sent_ids, "no plugin: the client is not watched");
        b.app.online->request_move({41, 40}, b.app.hero);
    });
    check(b.seen.log.empty() && !b.app.online->feed, "no plugin: nobody is told, the reader's tap is out");
    b.seen.controls = true, b.seen.state = "Active";
    c.frame(), c.frame();
}

// What the server holds open for a plugin is closed with the packet that it takes for a cancel (rathena
// clif_parse_ItemIdentify, _SelectArrow, _refineui_close, _barter_close), also when no plugin is there any more.
void left_open(Bench& b) {
    auto& c = b.client;
    auto& online = *b.app.online;
    const auto item_list = [](std::uint16_t id, std::uint32_t entry, int bytes) {
        auto out = packet(id, 4 + std::size_t(bytes));
        put(out, 2, std::uint32_t(out.size()), 2), put(out, 4, entry, bytes);
        return out;
    };
    struct Window {
        const char* name;
        std::function<void()> open;
        Bytes close;
    };
    const auto cancel = [](std::uint16_t id, std::size_t size) {
        auto out = packet(id, size);
        std::fill(out.begin() + 2, out.end(), std::uint8_t(0xff));
        return out;
    };
    const Window windows[] = {
        {"identifying", [&] { (void)online.window_data.handle(item_list(0x0177, 12, 2)); }, cancel(0x0178, 4)},
        {"making arrows", [&] { (void)online.equip_misc.handle(item_list(0x01ad, 990, 4), 0); }, cancel(0x01ae, 6)},
        {"refining", [&] { (void)online.mail_refine.handle(packet(0x0aa0, 2)); }, cancel(0x0aa4, 2)},
        {"the barter shop", [&] { (void)online.shops_inv.handle(item_list(0x0b78, 984, 31)); }, cancel(0x0b12, 2)},
    };
    const auto stop = [&] {
        b.seen.work = [](GamePort& game) { game.stop_automation(true); };
        c.frame();
        return b.server.sent();
    };
    const auto talk = [&] { (void)b.act(action("dialog_talk", Json(Json::Object{{"target", b.key(npc)}})), Verdict::dispatched, "talk"); };
    for (const auto& w : windows) {
        const std::string name = w.name;
        talk();
        w.open();
        c.frame();
        check(b.server.sent().empty(), name + ": left alone while the plugin goes on");
        check(stop() == w.close, name + ": closed at the stop");
        check(stop().empty(), name + ": once");

        talk();
        check(stop().empty(), name + ": nothing to close yet");
        b.seen.controls = false, b.seen.state = "Faulted"; // the program is gone
        c.frame();
        w.open();
        c.frame();
        check(b.server.sent() == w.close, name + ": it comes behind the stop, and no plugin is left");
        c.frame([&] { b.app.online->request_move({41, 40}, b.app.hero); });
        c.frame();
        check(!b.app.online->feed, name + ": the player goes on, and nothing is watched any more");
        w.open();
        c.frame();
        (void)b.server.sent();
        b.seen.controls = true, b.seen.state = "Active";
        c.frame(), c.frame();
        check(stop().empty(), name + ": theirs");
        // By hand.
        online.window_data.drop_pick(), online.equip_misc.drop_make(), online.mail_refine.refine_drop(), online.shops_inv.drop_store();
        c.frame();
    }
    b.seen.log.clear();
}

// A chat line left open is not the player's hand for ever.
void open_chat(Bench& b) {
    auto& chat = b.app.chat;
    chat.typing = true;
    chat.set_input("half a sentence");
    const auto walk = [&](Verdict wanted, const std::string& what) { return b.act(action("move_to", cell(55, 50)), wanted, what); };
    b.app.typed_ms = double(SDL_GetTicks());
    check(walk(Verdict::refused, "the player is typing").empty(), "no walk while the player types");
    b.app.typed_ms = double(SDL_GetTicks()) - 59000;
    check(walk(Verdict::refused, "typed a moment ago").empty(), "still theirs");
    b.app.typed_ms = double(SDL_GetTicks()) - 61000;
    check(walk(Verdict::dispatched, "no key for a minute") == protocol::encode_request_move({55, 50}), "the character walks again");
    check(chat.typing && chat.input() == "half a sentence", "what was typed is still there, and not sent");
    chat.cancel_input();
}

void sessions(Bench& b) {
    auto& c = b.client;
    auto& game = b.session.game();
    const auto session = game.session_serial(), map = game.map_serial();
    const auto walk = action("move_to", cell(60, 50));
    (void)b.act(walk, Verdict::dispatched, "a walk the reconnect cuts off");
    // As update_session() does it.
    b.app.game_api->leave();
    c.connect();
    check(!b.app.online->feed, "a new Online starts without the tap");
    c.frame();
    check(game.session_serial() > session && game.map_serial() > map, "a new session and map");
    check(b.poll(walk).progress != Progress::confirmed, "nothing old is confirmed in the new session");
    check(b.act(action("move_to", cell(50, 50)), Verdict::refused, "before the map").empty(), "nothing goes out before the map is entered");
}

struct Screens final : LoginDriver {
    std::string called;
    Json login_call(const std::string& method, const Json&, std::string&) override {
        called = method;
        return Json(Json::Object{});
    }
};

void login() {
    Seen seen;
    {
        client::PluginSession session{std::make_unique<FakeHost>(seen)};
        std::string error;
        (void)session.game().login_call("session.login", Json(Json::Object{}), error);
        check(error.starts_with("Unsupported"), "no login screens yet");
        LoginView view;
        view.stage = LoginView::Stage::chars, view.max_slots = 9;
        Screens screens;
        std::optional<Section> shown, scene;
        Started walked;
        seen.work = [&](GamePort& game) {
            shown = game.section("login"), scene = game.section("session");
            walked = game.start(action("move_to", cell(1, 1)));
            std::string none;
            (void)game.login_call("char.select", Json(Json::Object{{"slot", 0}}), none);
        };
        session.login_frame(view, screens, 1000);
        check(shown && shown->value["stage"].as_string() == "chars", "the login section");
        check(scene && scene->value["scene"].as_string() == "login", "the scene");
        check(screens.called == "char.select", "the step reaches the screens");
        check(walked.verdict == Verdict::refused, "no action without a game");
        session.game().leave();
        (void)session.game().login_call("session.login", Json(Json::Object{}), error = {});
        check(error.starts_with("Unsupported"), "the screens are gone");
        check(seen.log.empty(), "still running");
    }
    check(seen.log == std::vector<std::string>{"shutdown"}, "goodbye at the end");
}

} // namespace

int main() {
    {
        Bench b;
        if (!b.server.ok()) {
            std::cerr << "no loopback socket\n";
            return 1;
        }
        b.app.online->server_clock.sent(0);
        b.client.enter(50, 50);
        check(b.app.online->server_clock.answered() == 1, "a request for the time that the server drops at a map change");
        packets(b);
        dialog(b);
        left_open(b);
        open_chat(b);
        takeover(b);
        sessions(b);
        b.app.game_api.reset();
        check(!b.app.online->feed && !b.app.online->unit_keys, "the reader lets go of the Online");
    }
    login();
    if (failures) return 1;
    std::cout << "client game api: all checks passed\n";
    return 0;
}
