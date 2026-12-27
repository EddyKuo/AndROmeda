// control: JSON, the event record's wait rules and the loopback server
// (token, mode, limits, wait/cancel) without a game window (docs/2-dev/21-client/215-mcp-checklist.md MCP-01..08).
#include "control/control_events.hpp"
#include "control/control_json.hpp"
#include "control/control_server.hpp"

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>
#endif

#include <chrono>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <thread>

using namespace client::control;

static int failures = 0;
#define CHECK(cond)                                                                 \
    do {                                                                            \
        if (!(cond)) {                                                              \
            std::cerr << __FILE__ << ':' << __LINE__ << ": CHECK(" #cond ") failed\n"; \
            ++failures;                                                             \
        } else if (std::getenv("CONTROL_TEST_TRACE")) {                             \
            std::cerr << "ok " << __LINE__ << '\n';                                  \
        }                                                                           \
    } while (0)

static void json_tests() {
    const auto j = Json::parse(R"({"a":[1,2.5,-3e2],"b":"x\"yé😀","c":true,"d":null})");
    CHECK(j.has_value());
    CHECK((*j)["a"].as_array().size() == 3);
    CHECK((*j)["a"].as_array()[2].as_number() == -300);
    CHECK((*j)["b"].as_string() == "x\"y\xc3\xa9\xf0\x9f\x98\x80");
    CHECK((*j)["c"].as_bool());
    CHECK((*j)["d"].is_null());
    CHECK((*j)["missing"].is_null());
    // Round trip keeps the values.
    const auto again = Json::parse(j->dump());
    CHECK(again && again->dump() == j->dump());
    CHECK(Json(42).dump() == "42");
    CHECK(Json("a\nb").dump() == "\"a\\nb\"");
    // Errors.
    std::string why;
    CHECK(!Json::parse("{\"a\":}", &why) && !why.empty());
    CHECK(!Json::parse("[1,2", &why));
    CHECK(!Json::parse("{} x", &why));
    std::string deep(40, '[');
    CHECK(!Json::parse(deep + std::string(40, ']')));
    // Copy on write: a copy does not change with the original.
    Json a;
    a.set("x", 1);
    Json b = a;
    a.set("x", 2);
    CHECK(b["x"].as_number() == 1 && a["x"].as_number() == 2);
    const std::uint8_t bytes[] = {'M', 'a', 'n', 'y'};
    CHECK(base64(bytes, 4) == "TWFueQ==");
    CHECK(base64(bytes, 3) == "TWFu");
}

static void event_tests() {
    EventLog log(4);
    const auto cursor = log.last_seq();
    CHECK(cursor == 0);
    log.add("skill_use", Json(Json::Object{{"skill", 14}}), 1, 1);
    log.add("skill_result", Json(Json::Object{{"skill", 14}, {"ok", true}}), 2, 1);
    Filter f;
    f.types = {"skill_result"};
    f.where = {{"skill", Json(14)}};
    auto r = log.wait(cursor, f, 0);
    CHECK(r.status == WaitResult::Status::found && r.event && r.event->seq == 2);
    // A later cursor does not see it again.
    r = log.wait(r.cursor, f, 10);
    CHECK(r.status == WaitResult::Status::timeout);
    // where mismatch
    f.where = {{"skill", Json(19)}};
    CHECK(log.wait(cursor, f, 0).status == WaitResult::Status::timeout);
    // A map change ends a wait for something else.
    f.where.clear();
    const auto before_map = log.last_seq();
    log.add("map", Json(Json::Object{{"map", "prt_fild01"}}), 3, 2);
    CHECK(log.wait(before_map, f, 0).status == WaitResult::Status::map_changed);
    Filter map_filter;
    map_filter.types = {"map"};
    CHECK(log.wait(before_map, map_filter, 0).status == WaitResult::Status::found);
    // Overflow: events after an old cursor were dropped.
    for (int i = 0; i < 6; ++i) log.add("sound", Json(Json::Object{{"i", i}}), 4, 3);
    CHECK(log.dropped() > 0);
    CHECK(log.wait(1, f, 0).status == WaitResult::Status::evicted);
    // since() with a filter.
    Filter sounds;
    sounds.types = {"sound"};
    CHECK(log.since(0, sounds, 2).size() == 2);
    // An event from another thread wakes the wait.
    const auto now = log.last_seq();
    std::thread later([&] {
        std::this_thread::sleep_for(std::chrono::milliseconds(50));
        log.add("skill_result", Json(Json::Object{{"skill", 7}}), 5, 4);
    });
    Filter seven;
    seven.where = {{"skill", Json(7)}};
    r = log.wait(now, seven, 2000);
    later.join();
    CHECK(r.status == WaitResult::Status::found);
    // close() wakes a waiter.
    std::thread closer([&] {
        std::this_thread::sleep_for(std::chrono::milliseconds(50));
        log.close();
    });
    seven.where = {{"skill", Json(999)}};
    CHECK(log.wait(log.last_seq(), seven, 2000).status == WaitResult::Status::closed);
    closer.join();
}

#ifdef _WIN32
struct Client {
    SOCKET s = INVALID_SOCKET;
    std::string buffer;
    bool connect_to(std::uint16_t port) {
        s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        sockaddr_in addr{};
        addr.sin_family = AF_INET;
        addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        addr.sin_port = htons(port);
        return connect(s, reinterpret_cast<sockaddr*>(&addr), sizeof addr) == 0;
    }
    void send_line(const std::string& line) {
        const std::string text = line + "\n";
        send(s, text.data(), int(text.size()), 0);
    }
    Json read_reply() {
        while (buffer.find('\n') == std::string::npos) {
            char chunk[4096];
            const int got = recv(s, chunk, int(sizeof chunk), 0);
            if (got <= 0) return Json();
            buffer.append(chunk, std::size_t(got));
        }
        const auto nl = buffer.find('\n');
        const auto line = buffer.substr(0, nl);
        buffer.erase(0, nl + 1);
        return Json::parse(line).value_or(Json());
    }
    ~Client() {
        if (s != INVALID_SOCKET) closesocket(s);
    }
};

static void server_tests() {
    EventLog log;
    // The command line is UTF-8, and so is the path taken from it.
    const auto path = std::filesystem::temp_directory_path() / u8"ro_control_test 控制 檔.json";
    const auto utf8 = path.u8string();
    const std::string file(utf8.begin(), utf8.end());
    Server server(log, "observe");
    std::string error;
    CHECK(server.start(file, &error));
    if (!error.empty()) std::cerr << error << '\n';
    std::ifstream in(path);
    std::string first;
    std::getline(in, first);
    const auto info = Json::parse(first);
    CHECK(info && (*info)["token"].as_string() == server.token() && (*info)["port"].as_number() == server.port());
    // A game thread answering queued requests.
    std::atomic<bool> run{true};
    std::thread game([&] {
        while (run) {
            if (auto p = server.take()) {
                if (p->request["cmd"].as_string() == "state") p->answer(Json(Json::Object{{"map", "prontera"}}));
                else p->fail("unknown", "x");
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(5));
        }
    });
    {
        Client bad;
        CHECK(bad.connect_to(server.port()));
        bad.send_line("wrong-token");
        const auto reply = bad.read_reply();
        CHECK(!reply["ok"].as_bool() && reply["error"]["code"].as_string() == "bad_token");
    }
    {
        Client c;
        CHECK(c.connect_to(server.port()));
        c.send_line(server.token());
        CHECK(c.read_reply()["mode"].as_string() == "observe");
        c.send_line(R"({"cmd":"state","id":1})");
        auto reply = c.read_reply();
        CHECK(reply["ok"].as_bool() && reply["result"]["map"].as_string() == "prontera" && reply["id"].as_number() == 1);
        CHECK(Server::commands("observe").contains("resources") && Server::commands("input").contains("resources"));
        // observe refuses input.
        c.send_line(R"({"cmd":"input","kind":"click","x":1,"y":1})");
        CHECK(c.read_reply()["error"]["code"].as_string() == "not_allowed");
        c.send_line(R"({"cmd":"settings","hd_textures":true})"); // changes the client like input
        CHECK(c.read_reply()["error"]["code"].as_string() == "not_allowed");
        c.send_line("not json");
        CHECK(c.read_reply()["error"]["code"].as_string() == "bad_json");
        // wait_event: found after a cursor taken before the event.
        const auto cursor = log.last_seq();
        std::thread later([&] {
            std::this_thread::sleep_for(std::chrono::milliseconds(150));
            log.add("effect", Json(Json::Object{{"id", 18}}), 0, 0);
        });
        c.send_line(R"({"cmd":"wait_event","type":"effect","after_seq":)" + std::to_string(cursor) + R"(,"timeout_ms":3000})");
        reply = c.read_reply();
        later.join();
        CHECK(reply["result"]["status"].as_string() == "found" && reply["result"]["event"]["data"]["id"].as_number() == 18);
        // Timeout.
        c.send_line(R"({"cmd":"wait_event","type":"nothing","timeout_ms":150})");
        CHECK(c.read_reply()["result"]["status"].as_string() == "timeout");
        // Cancel during a long wait.
        c.send_line(R"({"cmd":"wait_event","type":"nothing","timeout_ms":30000})");
        std::this_thread::sleep_for(std::chrono::milliseconds(300));
        const auto t0 = std::chrono::steady_clock::now();
        c.send_line(R"({"cmd":"cancel"})");
        CHECK(c.read_reply()["result"]["status"].as_string() == "cancelled");
        CHECK(std::chrono::steady_clock::now() - t0 < std::chrono::seconds(2));
        // events
        c.send_line(R"({"cmd":"events","after_seq":0,"type":"effect"})");
        CHECK(c.read_reply()["result"]["events"].as_array().size() == 1);
        // A line over the limit closes the connection.
        c.send_line(std::string(70 * 1024, 'x'));
        CHECK(c.read_reply()["error"]["code"].as_string() == "too_long");
        const auto last = server.connection();
        for (int i = 0; i < 100 && server.connection() == last && last != 0; ++i) {
            std::this_thread::sleep_for(std::chrono::milliseconds(20));
        }
        CHECK(server.connection() == 0);
    }
    run = false;
    game.join();
    server.stop();
    in.close();
    std::error_code ignored;
    std::filesystem::remove(path, ignored);
}
#endif

int main() {
    json_tests();
    event_tests();
#ifdef _WIN32
    server_tests();
#endif
    if (failures) {
        std::cerr << failures << " check(s) failed\n";
        return 1;
    }
    std::cout << "control_test: ok\n";
    return 0;
}
