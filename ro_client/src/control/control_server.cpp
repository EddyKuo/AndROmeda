#include "control/control_server.hpp"

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>
#include <process.h>
#pragma comment(lib, "ws2_32.lib")
using socket_t = SOCKET;
static int close_socket(socket_t s) { return closesocket(s); }
static int current_pid() { return _getpid(); }
#else
#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <unistd.h>
using socket_t = int;
static int close_socket(socket_t s) { return close(s); }
static int current_pid() { return int(getpid()); }
#define INVALID_SOCKET (-1)
#endif

#include <algorithm>
#include <chrono>
#include <cmath>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <random>

namespace client::control {

namespace {

enum class Read { line, timeout, closed, too_long };

// Waits up to timeout_ms for the socket to be readable.
bool readable(socket_t s, double timeout_ms) {
    fd_set set;
    FD_ZERO(&set);
    FD_SET(s, &set);
    timeval tv{};
    tv.tv_sec = long(timeout_ms / 1000);
    tv.tv_usec = long(std::fmod(timeout_ms, 1000.0) * 1000);
    return select(int(s) + 1, &set, nullptr, nullptr, &tv) > 0;
}

// One line from the socket (without the newline); `buffer` keeps the rest.
Read read_line(socket_t s, std::string& buffer, std::string& line, std::size_t max_line, double timeout_ms) {
    const auto deadline = std::chrono::steady_clock::now() + std::chrono::duration<double, std::milli>(timeout_ms);
    while (true) {
        if (const auto nl = buffer.find('\n'); nl != std::string::npos) {
            line = buffer.substr(0, nl);
            if (!line.empty() && line.back() == '\r') line.pop_back();
            buffer.erase(0, nl + 1);
            return Read::line;
        }
        if (buffer.size() > max_line) return Read::too_long;
        const double left =
            std::chrono::duration<double, std::milli>(deadline - std::chrono::steady_clock::now()).count();
        if (left <= 0) return Read::timeout;
        if (!readable(s, std::min(left, 200.0))) continue;
        char chunk[4096];
        const int got = recv(s, chunk, int(sizeof chunk), 0);
        if (got <= 0) return Read::closed;
        buffer.append(chunk, std::size_t(got));
    }
}

bool send_all(socket_t s, const std::string& text) {
    std::size_t sent = 0;
    while (sent < text.size()) {
        const int n = send(s, text.data() + sent, int(text.size() - sent), 0);
        if (n <= 0) return false;
        sent += std::size_t(n);
    }
    return true;
}

std::string random_token() {
    std::random_device device;
    std::string token;
    static constexpr char hex[] = "0123456789abcdef";
    for (int i = 0; i < 32; ++i) token += hex[device() % 16];
    return token;
}

} // namespace

void Pending::answer(Json result) {
    Json reply;
    reply.set("ok", true).set("result", std::move(result));
    this->reply.set_value(std::move(reply));
}

void Pending::fail(const std::string& code, const std::string& message) {
    reply.set_value(error_reply(Json(), code, message));
}

Json error_reply(const Json& id, const std::string& code, const std::string& message) {
    Json error;
    error.set("code", code).set("message", message);
    Json reply;
    reply.set("ok", false).set("error", error);
    if (!id.is_null()) reply.set("id", id);
    return reply;
}

std::set<std::string> Server::commands(const std::string& mode) {
    std::set<std::string> out{"ping", "state", "screenshot", "wait_event", "events", "cancel", "resources"};
    if (mode == "input") out.insert({"input", "settings"}); // settings: hd_textures (hd_pack.hpp)
    return out;
}

Server::Server(EventLog& log, std::string mode, Limits limits) : log_(log), mode_(std::move(mode)), limits_(limits) {}

Server::~Server() { stop(); }

bool Server::start(const std::string& connection_file, std::string* error) {
#ifdef _WIN32
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) {
        if (error) *error = "WSAStartup failed";
        return false;
    }
#endif
    const socket_t s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (s == INVALID_SOCKET) {
        if (error) *error = "socket() failed";
        return false;
    }
    sockaddr_in addr{};
    addr.sin_family = AF_INET;
    addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK); // loopback only
    addr.sin_port = 0;                             // an ephemeral port
    if (bind(s, reinterpret_cast<sockaddr*>(&addr), sizeof addr) != 0 || listen(s, 1) != 0) {
        close_socket(s);
        if (error) *error = "bind/listen on 127.0.0.1 failed";
        return false;
    }
    socklen_t len = sizeof addr;
    getsockname(s, reinterpret_cast<sockaddr*>(&addr), &len);
    port_ = ntohs(addr.sin_port);
    token_ = random_token();
    listener_ = std::intptr_t(s);
    Json info;
    info.set("port", unsigned(port_)).set("token", token_).set("pid", current_pid()).set("mode", mode_);
    std::ofstream out(std::filesystem::path(reinterpret_cast<const char8_t*>(connection_file.c_str())), std::ios::trunc);
    out << info.dump() << '\n';
    if (!out) {
        if (error) *error = "cannot write " + connection_file;
        stop();
        return false;
    }
    thread_ = std::thread([this] { serve(); });
    return true;
}

void Server::stop() {
    stopping_ = true;
    log_.close();
    if (thread_.joinable()) thread_.join();
    if (listener_ != -1) {
        close_socket(socket_t(listener_));
        listener_ = -1;
#ifdef _WIN32
        WSACleanup();
#endif
    }
    std::lock_guard lock(queue_mutex_);
    for (auto& pending : queue_) pending->fail("closed", "the client is quitting");
    queue_.clear();
}

std::unique_ptr<Pending> Server::take() {
    std::lock_guard lock(queue_mutex_);
    if (queue_.empty()) return nullptr;
    auto out = std::move(queue_.front());
    queue_.pop_front();
    return out;
}

void Server::serve() {
    const socket_t listener = socket_t(listener_);
    while (!stopping_) {
        if (!readable(listener, 200)) continue;
        const socket_t client = accept(listener, nullptr, nullptr);
        if (client == INVALID_SOCKET) continue;
        handle(std::intptr_t(client));
        close_socket(client);
    }
}

void Server::handle(std::intptr_t sock_value) {
    const socket_t sock = socket_t(sock_value);
    std::string buffer, line;
    // The first line is the token (rustnarok-client control.rs: the same check).
    if (read_line(sock, buffer, line, limits_.max_line, 5000) != Read::line || line != token_) {
        send_all(sock, error_reply(Json(), "bad_token", "the first line must be the token from the connection file").dump() + "\n");
        return;
    }
    // Known before the first answer, gone however this ends.
    connection_ = ++connections_;
    const struct Leave {
        std::atomic<std::uint64_t>& connection;
        ~Leave() { connection = 0; }
    } leave{connection_};
    send_all(sock, Json(Json::Object{{"ok", true}, {"mode", mode_}}).dump() + "\n");
    pending_line_.clear();
    while (!stopping_) {
        if (!pending_line_.empty()) {
            line = std::move(pending_line_);
            pending_line_.clear();
        } else {
            const auto got = read_line(sock, buffer, line, limits_.max_line, 500);
            if (got == Read::timeout) continue;
            if (got == Read::too_long) {
                send_all(sock, error_reply(Json(), "too_long", "request line over " + std::to_string(limits_.max_line) + " bytes").dump() + "\n");
                return;
            }
            if (got != Read::line) return;
        }
        if (line.empty()) continue;
        std::string why;
        const auto request = Json::parse(line, &why);
        Json reply;
        bool keep = true;
        if (!request || !request->is_object()) {
            reply = error_reply(Json(), "bad_json", why.empty() ? "a request is a JSON object" : why);
        } else {
            reply = dispatch(*request, sock_value, keep);
            if ((*request).has("id")) reply.set("id", (*request)["id"]);
        }
        if (!send_all(sock, reply.dump() + "\n") || !keep) return;
        // A line read during a wait stays in pending_line_; anything else in
        // the socket buffer is read next.
        (void)buffer;
    }
}

Json Server::dispatch(const Json& request, std::intptr_t sock, bool& keep) {
    const auto& cmd = request["cmd"].as_string();
    const auto allowed = commands(mode_);
    if (!allowed.contains(cmd)) {
        return error_reply(Json(), cmd.empty() ? "no_cmd" : "not_allowed",
                           cmd.empty() ? "missing \"cmd\"" : "\"" + cmd + "\" is not available in mode " + mode_);
    }
    if (cmd == "ping") return Json(Json::Object{{"ok", true}, {"result", Json(Json::Object{{"pong", true}, {"seq", log_.last_seq()}})}});
    if (cmd == "cancel") return Json(Json::Object{{"ok", true}, {"result", Json(Json::Object{{"cancelled", false}})}});
    if (cmd == "wait_event") return wait_event(request, sock, keep);
    if (cmd == "events") { // recorded events after a cursor, without waiting
        const auto cursor = std::uint64_t(request["after_seq"].as_number(0));
        Json list = Json(Json::Array{});
        for (const auto& event : log_.since(cursor, Filter::from_json(request), std::size_t(request["limit"].as_number(200)))) {
            list.push(event.to_json());
        }
        Json result;
        result.set("events", list).set("last_seq", log_.last_seq()).set("dropped", log_.dropped());
        return Json(Json::Object{{"ok", true}, {"result", result}});
    }
    return on_game_thread(request);
}

Json Server::on_game_thread(const Json& request) {
    auto pending = std::make_unique<Pending>();
    pending->request = request;
    pending->connection = connection_;
    auto future = pending->reply.get_future();
    {
        std::lock_guard lock(queue_mutex_);
        if (queue_.size() >= limits_.max_queue) return error_reply(Json(), "busy", "too many requests waiting for the game thread");
        queue_.push_back(std::move(pending));
    }
    if (future.wait_for(std::chrono::duration<double, std::milli>(limits_.game_thread_ms)) != std::future_status::ready) {
        // The request stays queued; the game thread answers into a promise no one reads.
        return error_reply(Json(), "game_thread_timeout", "the game thread did not answer (frozen or loading)");
    }
    return future.get();
}

Json Server::wait_event(const Json& request, std::intptr_t sock_value, bool& keep) {
    const socket_t sock = socket_t(sock_value);
    const auto filter = Filter::from_json(request);
    std::uint64_t cursor = request.has("after_seq") ? std::uint64_t(request["after_seq"].as_number(0)) : log_.last_seq();
    const double timeout = std::clamp(request["timeout_ms"].as_number(5000), 0.0, limits_.max_wait_ms);
    const auto deadline = std::chrono::steady_clock::now() + std::chrono::duration<double, std::milli>(timeout);
    std::string buffer;
    while (true) {
        const double left = std::chrono::duration<double, std::milli>(deadline - std::chrono::steady_clock::now()).count();
        auto result = log_.wait(cursor, filter, std::clamp(left, 0.0, 100.0));
        cursor = result.cursor;
        const bool timed_out = result.status == WaitResult::Status::timeout;
        if (!timed_out || left <= 100) {
            Json out;
            out.set("status", WaitResult::name(result.status)).set("cursor", cursor).set("last_seq", log_.last_seq());
            if (result.event) out.set("event", result.event->to_json());
            return Json(Json::Object{{"ok", true}, {"result", out}});
        }
        // Between slices: a cancel line ends the wait; a closed socket ends the connection.
        if (readable(sock, 0)) {
            char chunk[4096];
            const int got = recv(sock, chunk, int(sizeof chunk), 0);
            if (got <= 0) {
                keep = false;
                return error_reply(Json(), "closed", "connection closed during wait");
            }
            buffer.append(chunk, std::size_t(got));
            if (const auto nl = buffer.find('\n'); nl != std::string::npos) {
                std::string line = buffer.substr(0, nl);
                if (!line.empty() && line.back() == '\r') line.pop_back();
                const auto cancel = Json::parse(line);
                if (cancel && (*cancel)["cmd"].as_string() == "cancel") {
                    Json out;
                    out.set("status", "cancelled").set("cursor", cursor).set("last_seq", log_.last_seq());
                    return Json(Json::Object{{"ok", true}, {"result", out}});
                }
                // Another request while waiting: answered after this wait.
                pending_line_ = line;
            }
        }
    }
}

} // namespace client::control
