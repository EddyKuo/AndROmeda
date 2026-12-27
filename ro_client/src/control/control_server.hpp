// control: the test-only control socket (docs/2-dev/21-client/215-mcp-checklist.md MCP-08). Off unless
// --control FILE is given. Listens on 127.0.0.1 (an ephemeral port), writes
// {"port", "token", "pid"} to FILE, and takes one connection at a time:
// the first line must be the token, then one JSON request per line, one
// JSON answer per line. rustnarok-client src/control.rs does the same on
// Windows (loopback TCP, first line the token); Unix sockets are left for
// later.
//
// Requests that read or change the game go to the game thread through a
// bounded queue (take() once a frame); wait_event runs on this thread on
// the EventLog and can be cancelled by a {"cmd":"cancel"} line or by
// closing the connection.
#pragma once

#include "control/control_events.hpp"
#include "control/control_json.hpp"

#include <atomic>
#include <cstdint>
#include <deque>
#include <future>
#include <memory>
#include <mutex>
#include <optional>
#include <set>
#include <string>
#include <thread>
#include <vector>

namespace client::control {

// Limits (docs/2-dev/21-client/215-mcp-checklist.md MCP-08: request, image and queue sizes, wait time).
struct Limits {
    std::size_t max_line = 64 * 1024;     // bytes in one request line
    std::size_t max_queue = 16;           // requests waiting for the game thread
    double max_wait_ms = 60000;           // wait_event timeout cap
    double game_thread_ms = 10000;        // a game-thread request not answered in this time fails
    std::size_t max_image_pixels = 4096 * 4096;
};

// A request the game thread answers. Exactly one of answer() / fail() once.
struct Pending {
    Json request;
    std::uint64_t connection = 0; // Server::connection() it came over
    std::promise<Json> reply;
    void answer(Json result);
    void fail(const std::string& code, const std::string& message);
};

class Server {
public:
    // mode "input" allows every command; "observe" refuses input.
    Server(EventLog& log, std::string mode, Limits limits = {});
    ~Server();
    Server(const Server&) = delete;
    Server& operator=(const Server&) = delete;

    // Opens the socket and writes the connection file. False (with *error) on failure.
    bool start(const std::string& connection_file, std::string* error);
    void stop();
    // The game thread's share: the oldest queued request, if any.
    std::unique_ptr<Pending> take();
    [[nodiscard]] std::uint16_t port() const { return port_; }
    [[nodiscard]] const std::string& token() const { return token_; }
    [[nodiscard]] const std::string& mode() const { return mode_; }

    // The connection there is now, another number for each; 0 when nobody is connected.
    [[nodiscard]] std::uint64_t connection() const { return connection_; }

    // The commands a mode may use (also what the MCP adapter lists).
    static std::set<std::string> commands(const std::string& mode);

private:
    void serve();
    void handle(std::intptr_t sock);
    Json dispatch(const Json& request, std::intptr_t sock, bool& keep);
    Json on_game_thread(const Json& request);
    Json wait_event(const Json& request, std::intptr_t sock, bool& keep);

    EventLog& log_;
    std::string mode_;
    Limits limits_;
    std::intptr_t listener_ = -1;
    std::uint16_t port_ = 0;
    std::string token_;
    std::atomic<bool> stopping_{false};
    std::atomic<std::uint64_t> connection_{0};
    std::uint64_t connections_ = 0; // so far (server thread)
    std::thread thread_;
    std::mutex queue_mutex_;
    std::deque<std::unique_ptr<Pending>> queue_;
    std::string pending_line_; // a line read during a wait (not a cancel)
};

// Answers screenshot requests from the frame just drawn (glReadPixels of
// the back buffer, before the swap): crop / scale / native in logical
// pixels as docs/2-dev/21-client/214-mcp-control.md says (client_control.cpp).
void answer_screenshots(std::vector<std::unique_ptr<Pending>>& shots, int width, int height, int pixel_w, int pixel_h,
                        std::uint64_t frame_seq, std::uint64_t event_seq);

// Error answer {"ok": false, "error": {"code", "message"}}.
Json error_reply(const Json& id, const std::string& code, const std::string& message);

} // namespace client::control
