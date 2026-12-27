// plugins: the loopback server with real sockets, alone and under the whole host (266 §1, §6).
#include "plugin_fakes.hpp"

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>
using socket_t = SOCKET;
static void close_socket(socket_t s) { closesocket(s); }
#else
#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <unistd.h>
using socket_t = int;
static void close_socket(socket_t s) { close(s); }
#endif

#include <atomic>
#include <chrono>
#include <iostream>
#include <thread>

using namespace fakes;
using Clock = std::chrono::steady_clock;

namespace {

double ms_since(Clock::time_point t) { return std::chrono::duration<double, std::milli>(Clock::now() - t).count(); }

struct Client {
    socket_t s;
    std::string buffer;
    std::uint64_t id = 0;
    explicit Client(std::uint16_t port, int receive_buffer = 0) {
        s = socket(AF_INET, SOCK_STREAM, 0);
        if (receive_buffer) setsockopt(s, SOL_SOCKET, SO_RCVBUF, reinterpret_cast<const char*>(&receive_buffer), sizeof receive_buffer);
        sockaddr_in a{};
        a.sin_family = AF_INET;
        a.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        a.sin_port = htons(port);
        CHECK(connect(s, reinterpret_cast<sockaddr*>(&a), sizeof a) == 0);
    }
    ~Client() { close_socket(s); }
    Client(const Client&) = delete;
    void raw(const std::string& text) {
        for (std::size_t at = 0; at < text.size();) {
            const int n = int(send(s, text.data() + at, int(text.size() - at), 0));
            if (n <= 0) return;
            at += std::size_t(n);
        }
    }
    std::uint64_t post(const std::string& cmd, const std::string& params = "{}") {
        raw("{\"id\":" + std::to_string(++id) + ",\"cmd\":\"" + cmd + "\",\"params\":" + params + "}\n");
        return id;
    }
    // One line, or "" when the connection has ended ("closed") or nothing came in time ("silent").
    std::string line(const std::function<void()>& meanwhile = {}, double wait_ms = 3000) {
        const auto start = Clock::now();
        while (true) {
            if (const auto nl = buffer.find('\n'); nl != std::string::npos) {
                auto out = buffer.substr(0, nl);
                buffer.erase(0, nl + 1);
                return out;
            }
            if (meanwhile) meanwhile();
            fd_set set;
            FD_ZERO(&set);
            FD_SET(s, &set);
            timeval tv{0, 2000};
            if (select(int(s) + 1, &set, nullptr, nullptr, &tv) > 0) {
                static char chunk[1 << 18];
                const int n = int(recv(s, chunk, int(sizeof chunk), 0));
                if (n <= 0) return "closed";
                buffer.append(chunk, std::size_t(n));
            } else if (ms_since(start) > wait_ms) {
                return "silent";
            }
        }
    }
};

std::vector<Transport::Request> take(Transport& t, std::size_t count) {
    std::vector<Transport::Request> out;
    const auto start = Clock::now();
    while (out.size() < count && ms_since(start) < 3000) {
        for (auto& r : t.take()) out.push_back(std::move(r));
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
    return out;
}
std::string ended(Transport& t) {
    const auto start = Clock::now();
    while (ms_since(start) < 3000) {
        const auto closed = t.take_closed();
        if (!closed.empty()) return closed[0].why;
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
    return "";
}

void lines_and_limits() {
    auto t = make_ipc_server();
    std::string error;
    CHECK(t->start(error) && t->port() != 0 && t->start(error));
    {
        Client c(t->port());
        c.raw("{\"id\":1,\"cmd\":\"a\"");
        std::this_thread::sleep_for(std::chrono::milliseconds(20));
        CHECK(t->take().empty()); // half a line is no request
        c.raw(",\"x\":\"\xE4\xB8");
        c.raw("\xAD\"}\n\n{\"id\":2,\"cmd\":\"b\"}\r\n{\"id\":3,");
        const auto got = take(*t, 2);
        CHECK(got.size() == 2 && got[0].cmd == "a" && got[0].body["x"].as_string() == "\xE4\xB8\xAD" && got[1].id == 2 && got[0].age_ms >= 0);
        t->reply(got[0].conn, 2, R"({"id":2})", false);
        t->reply(got[0].conn, 1, R"({"id":1})", false);
        CHECK(c.line() == R"({"id":2})" && c.line() == R"({"id":1})");
    }
    CHECK(ended(*t) == "closed by the plugin");
    const std::string pad(65536, 'x');
    for (const std::string& bad : std::vector<std::string>{"\xEF\xBB\xBF{\"id\":1,\"cmd\":\"a\"}\n", "{\"id\":1,\"id\":2,\"cmd\":\"a\"}\n", "{\"id\":1,\"cmd\":\"\xFF\"}\n", "[1]\n", "hello\n",
                                                           "{\"cmd\":\"a\"}\n", "{\"id\":0,\"cmd\":\"a\"}\n", "{\"id\":1.5,\"cmd\":\"a\"}\n", "{\"id\":\"1\",\"cmd\":\"a\"}\n",
                                                           "{\"id\":9007199254740993,\"cmd\":\"a\"}\n", "{\"id\":1,\"cmd\":\"" + pad + "\"}\n", pad + "xx",
                                                           std::string(100000, '[') + "\n"}) {
        Client c(t->port());
        c.raw(bad);
        CHECK(c.line() == "closed" && !ended(*t).empty());
        CHECK(t->take().empty());
    }
    {
        Client c(t->port());
        const std::string head = "{\"id\":1,\"cmd\":\"a\",\"x\":\"";
        c.raw(head + std::string(65536 - head.size() - 2, 'x') + "\"}\n"); // exactly the limit
        CHECK(take(*t, 1).size() == 1);
        c.raw("{\"id\":1,\"cmd\":\"a\"}\n"); // the id again
        CHECK(c.line() == "closed");
        ended(*t);
    }
    {
        Client c(t->port());
        for (int i = 0; i < 20; ++i) c.post("query.route");
        const auto beat = c.post("control.heartbeat");
        const auto got = take(*t, 17);
        CHECK(got.size() == 17 && got.back().id == beat); // 16 and the one that may never wait
        for (int i = 17; i <= 20; ++i) {
            const auto refused = J(c.line());
            CHECK(refused["id"].as_number() == i && refused["error"]["code"].as_string() == "RateLimited" && refused["error"]["retryAfterMs"].is_number());
        }
        t->reply(got[0].conn, 1, R"({"id":1})", false);
        c.line();
        c.post("query.route");
        CHECK(take(*t, 1).size() == 1);
        t->reply(got[0].conn, 2, R"({"id":2,"last":true})", false);
        t->close(got[0].conn);
        CHECK(c.line() == R"({"id":2,"last":true})" && c.line() == "closed"); // the last answer still arrives
    }
    t->stop();
    CHECK(t->port() == 0);
}

void strangers_and_slow_readers() {
    TransportLimits limits;
    limits.hello_ms = 200;
    limits.stall_ms = 300;
    limits.max_strangers = 2;
    auto t = make_ipc_server(limits);
    std::string error;
    CHECK(t->start(error));
    {
        Client a(t->port()), b(t->port());
        std::this_thread::sleep_for(std::chrono::milliseconds(50));
        Client c(t->port());
        CHECK(c.line() == "closed"); // no more than two unknown ones at a time
        a.raw("{\"id\":1,");
        CHECK(a.line() == "closed"); // and not for ever
        CHECK(ended(*t) == "no plugin.hello");
    }
    ended(*t);
    {
        Client early(t->port()); // it said hello while the game was loading a map and nobody looked
        early.post("plugin.hello");
        std::this_thread::sleep_for(std::chrono::milliseconds(400));
        const auto asked = take(*t, 1);
        CHECK(asked.size() == 1);
        if (!asked.empty()) {
            t->accept(asked[0].conn);
            t->reply(asked[0].conn, 1, R"({"id":1})", false);
        }
        CHECK(early.line() == R"({"id":1})");
    }
    ended(*t);
    std::this_thread::sleep_for(std::chrono::milliseconds(60));
    Client slow(t->port(), 4096), quick(t->port());
    slow.post("a");
    quick.post("b");
    const auto got = take(*t, 2);
    CHECK(got.size() == 2);
    if (got.size() != 2) return;
    const auto slow_id = got[0].cmd == "a" ? got[0].conn : got[1].conn, quick_id = got[0].cmd == "a" ? got[1].conn : got[0].conn;
    t->accept(slow_id);
    t->accept(quick_id);
    const auto start = Clock::now();
    const std::string big = "\"" + std::string(1 << 20, 'x') + "\"";
    for (int i = 0; i < 12; ++i) t->reply(slow_id, 1, big, true);
    CHECK(ms_since(start) < 200); // the game's thread never waits for a reader
    t->withdraw(slow_id, "StaleEpoch", "x");
    t->reply(quick_id, 1, R"({"id":1})", false);
    CHECK(quick.line() == R"({"id":1})" && ms_since(start) < 1000);
    CHECK(ended(*t) == "does not read its replies");
    t->stop();
}

void withdrawn() {
    TransportLimits limits;
    auto t = make_ipc_server(limits);
    std::string error;
    CHECK(t->start(error));
    Client c(t->port(), 4096);
    c.post("a");
    c.post("b");
    c.post("c");
    const auto got = take(*t, 3);
    const auto conn = got.at(0).conn;
    t->accept(conn);
    // The first one is on its way when the permission goes; the ones behind it are not.
    t->reply(conn, 1, "\"" + std::string(12 << 20, 'x') + "\"", true);
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
    t->reply(conn, 2, R"({"id":2,"secret":1})", true);
    t->reply(conn, 3, R"({"id":3,"plain":1})", false);
    t->withdraw(conn, "StaleEpoch", "permissions changed");
    CHECK(c.line().size() == (12 << 20) + 2);
    const auto second = J(c.line());
    CHECK(second["error"]["code"].as_string() == "StaleEpoch" && second["id"].as_number() == 2 && c.line() == R"({"id":3,"plain":1})");
    t->stop();
}

// The host as the client builds it: its own server, frames of 2 ms, real time.
struct Whole {
    Game game;
    Launch launcher;
    Store store;
    std::unique_ptr<Host> host;
    Clock::time_point start = Clock::now();
    explicit Whole(int plugins = 1) {
        HostSetup setup;
        for (int i = 0; i < plugins; ++i) {
            const auto id = "bot" + std::to_string(i);
            setup.manifests.push_back(manifest(id));
            setup.start_ids.push_back(id);
            setup.allow_active.insert(id);
            store.kept.granted[id] = {everything().begin(), everything().end()};
        }
        setup.launcher = &launcher;
        setup.store = &store;
        setup.tuning.grace_ms = 300;
        host = make_host(setup);
        pump();
    }
    void pump() { host->pump(game, 1000 + ms_since(start)); }
    Json ask(Client& c, const std::string& cmd, const std::string& params = "{}") { return wait_for(c, c.post(cmd, params)); }
    std::map<std::uint64_t, Json> early;
    Json wait_for(Client& c, std::uint64_t id) {
        while (true) {
            if (const auto it = early.find(id); it != early.end()) return it->second;
            const auto text = c.line([this] { pump(); });
            if (text == "closed" || text == "silent") return text;
            CHECK(text.size() <= 1048576);
            const auto reply = J(text);
            if (std::uint64_t(reply["id"].as_number()) == id) return reply;
            early[std::uint64_t(reply["id"].as_number())] = reply;
        }
    }
    Json hello(Client& c, int plugin, const std::string& token) {
        c.raw("{\"id\":" + std::to_string(++c.id) + ",\"cmd\":\"plugin.hello\",\"protocolVersion\":1,\"pluginId\":\"bot" + std::to_string(plugin) + "\",\"token\":\"" + token + "\"}\n");
        return wait_for(c, c.id);
    }
};

void whole_host() {
    Whole w(2);
    CHECK(w.host->port() != 0 && w.launcher.infos.size() == 2 && w.launcher.infos[0].port == w.host->port());
    {
        Client bad(w.host->port());
        CHECK(w.hello(bad, 0, std::string(64, '0'))["error"]["code"].as_string() == "AuthFailed" && bad.line([&] { w.pump(); }) == "closed");
        Client early(w.host->port());
        CHECK(w.ask(early, "api.snapshot")["error"]["code"].as_string() == "AuthFailed" && early.line([&] { w.pump(); }) == "closed");
    }
    w.early.clear();
    std::map<std::string, std::string> many;
    for (int i = 0; i < 2000; ++i) many[std::to_string(i)] = R"({"index":)" + std::to_string(i) + R"(,"name":")" + std::string(60, 'n') + "\"}";
    w.game.keyed("bag", many); // over 64 KiB, under 1 MiB
    Client c(w.host->port());
    CHECK(w.hello(c, 0, w.launcher.infos[0].token)["ok"].as_bool());
    auto r = w.ask(c, "api.snapshot", R"({"sections":["bag"]})");
    CHECK(r.dump().size() > 150000 && r["result"]["sections"]["bag"]["data"].as_object().size() == 2000 && !r["result"].has("nextCursor"));
    for (auto& [k, v] : many) v = R"({"name":")" + std::string(1200, 'n') + "\"}";
    w.game.keyed("bag", many); // 2.4 MB
    r = w.ask(c, "api.snapshot", R"({"sections":["bag"]})");
    std::set<std::string> seen;
    for (int page = 0; page < 10; ++page) {
        for (const auto& [k, v] : r["result"]["sections"]["bag"]["data"].as_object()) seen.insert(k);
        if (!r["result"]["nextCursor"].is_string()) break;
        r = w.ask(c, "api.page", "{\"snapshotId\":" + r["result"]["snapshotId"].dump() + ",\"cursor\":" + r["result"]["nextCursor"].dump() + "}");
    }
    CHECK(seen.size() == 2000);
    w.game.keyed("bag", {});

    // A long poll does not hold up the heartbeat, the release or the other plugin.
    CHECK(w.ask(c, "profile.commit", R"({"expectedProfileEpoch":0,"candidateId":"a","mode":"active"})")["result"]["status"].as_string() == "committed");
    const auto control = w.ask(c, "control.acquire")["result"]["controlEpoch"].dump();
    r = w.ask(c, "api.snapshot", R"({"sections":["self"]})");
    r = w.ask(c, "api.poll_tick", "{\"streamId\":" + r["result"]["streamId"].dump() + ",\"afterEventSeq\":" + r["result"]["eventSeq"].dump() + "}");
    const auto began = Clock::now();
    const auto parked = c.post("api.poll_tick", "{\"waitMs\":100,\"streamId\":" + r["result"]["streamId"].dump() + ",\"afterEventSeq\":" + r["result"]["eventSeq"].dump() + "}");
    CHECK(w.ask(c, "control.heartbeat", "{\"controlEpoch\":" + control + "}")["ok"].as_bool() && ms_since(began) < 90 && !w.early.contains(parked));
    Client d(w.host->port());
    CHECK(w.hello(d, 1, w.launcher.infos[1].token)["result"]["generation"].as_number() == 2);
    CHECK(w.wait_for(c, parked)["ok"].as_bool() && ms_since(began) >= 95);

    // Killed without a word: control is gone at once.
    CHECK(w.host->plugins()[0].controls);
    { const auto gone = std::exchange(c.s, socket(AF_INET, SOCK_STREAM, 0)); close_socket(gone); }
    const auto cut = Clock::now();
    while (w.host->plugins()[0].controls && ms_since(cut) < 900) w.pump();
    CHECK(!w.host->plugins()[0].controls && ms_since(cut) < 500 && w.game.automation_stops > 0);
    w.launcher.programs[0]->alive = false;
    w.launcher.programs[0]->code = 1;
    w.pump();
    while (w.launcher.infos.size() < 3 && ms_since(cut) < 3000) w.pump();
    Client again(w.host->port());
    w.early.clear();
    CHECK(w.hello(again, 0, w.launcher.infos.at(2).token)["result"]["mode"].as_string() == "observe");

    // Leaving: told once, then ended.
    std::thread reader([&] {
        const auto line = again.line({}, 2000);
        CHECK(line == R"({"cmd":"plugin.shutdown","params":{"graceMs":300}})");
        w.launcher.programs[2]->alive = false;
    });
    const auto leaving = Clock::now();
    w.host->shutdown();
    reader.join();
    CHECK(ms_since(leaving) < 1500 && w.launcher.programs[1]->killed && !w.launcher.programs[2]->killed && w.host->port() == 0);
}

// --echo: answers every line at once until stdin ends. What is left of a round trip when no frame has to be waited
// for (ro_agent/tests/manual/measure.py).
int echo() {
    auto t = make_ipc_server();
    std::string error;
    if (!t->start(error)) return 1;
    std::cout << t->port() << std::endl;
    std::atomic<bool> over{false};
    std::thread input([&] {
        while (std::cin.get() != EOF) {}
        over = true;
    });
    while (!over) {
        for (const auto& r : t->take()) {
            t->accept(r.conn);
            t->reply(r.conn, r.id, "{\"id\":" + std::to_string(r.id) + ",\"ok\":true,\"result\":{}}", false);
        }
        std::this_thread::yield();
    }
    input.join();
    return 0;
}

} // namespace

int main(int argc, char** argv) {
#ifdef _WIN32
    WSADATA wsa;
    WSAStartup(MAKEWORD(2, 2), &wsa);
#endif
    if (argc > 1 && std::string(argv[1]) == "--echo") return echo();
    lines_and_limits();
    strangers_and_slow_readers();
    withdrawn();
    whole_host();
    if (!failures) std::cout << "plugin ipc ok\n";
    return failures ? 1 : 0;
}
