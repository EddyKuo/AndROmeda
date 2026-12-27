#include "plugins/plugin_ipc_server.hpp"

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <winsock2.h>
#include <ws2tcpip.h>
#pragma comment(lib, "ws2_32.lib")
using socket_t = SOCKET;
static int close_socket(socket_t s) { return closesocket(s); }
static bool would_block() { return WSAGetLastError() == WSAEWOULDBLOCK; }
#define SHUT_WR SD_SEND
#else
#include <arpa/inet.h>
#include <cerrno>
#include <csignal>
#include <fcntl.h>
#include <netinet/in.h>
#include <netinet/tcp.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <unistd.h>
using socket_t = int;
static int close_socket(socket_t s) { return close(s); }
static bool would_block() { return errno == EWOULDBLOCK || errno == EAGAIN || errno == EINTR; }
#define INVALID_SOCKET (-1)
#endif

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <deque>
#include <map>
#include <mutex>
#include <random>
#include <thread>
#include <utility>

namespace client::plugins {

using control::Json;
using Clock = std::chrono::steady_clock;

void secure_zero(void* data, std::size_t size) {
    auto* p = static_cast<volatile unsigned char*>(data); // volatile: not optimised away
    while (size--) *p++ = 0;
}

std::string random_token() {
    std::random_device device; // the operating system's cryptographic source (MSVC: rand_s)
    static constexpr char hex[] = "0123456789abcdef";
    std::string token;
    for (int word = 0; word < 8; ++word) {
        const std::uint32_t bits = device();
        for (int shift = 0; shift < 32; shift += 4) token += hex[(bits >> shift) & 15];
    }
    return token;
}

std::string error_line(std::uint64_t id, const std::string& code, const std::string& message, int retry_ms) {
    Json error;
    error.set("code", code).set("message", message);
    if (retry_ms >= 0) error.set("retryAfterMs", retry_ms);
    Json reply;
    reply.set("id", id).set("ok", false).set("error", error);
    return reply.dump();
}

bool is_priority(const std::string& cmd) { return cmd == "control.heartbeat" || cmd == "control.release" || cmd == "action.cancel"; }

namespace {

double ms_since(Clock::time_point t) { return std::chrono::duration<double, std::milli>(Clock::now() - t).count(); }

void set_non_blocking(socket_t s) {
#ifdef _WIN32
    u_long on = 1;
    ioctlsocket(s, FIONBIO, &on);
#else
    fcntl(s, F_SETFL, fcntl(s, F_GETFL, 0) | O_NONBLOCK);
#endif
}

class IpcServer final : public Transport {
public:
    explicit IpcServer(TransportLimits limits) : limits_(limits) {}
    ~IpcServer() override { stop(); }

    bool start(std::string& error) override {
        if (thread_.joinable()) return true;
#ifdef _WIN32
        WSADATA wsa;
        if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) {
            error = "WSAStartup failed";
            return false;
        }
#else
        signal(SIGPIPE, SIG_IGN);
#endif
        listener_ = bound(SOCK_STREAM, port_);
        std::uint16_t wake_port = 0;
        wake_ = bound(SOCK_DGRAM, wake_port);
        sockaddr_in self{};
        self.sin_family = AF_INET;
        self.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        self.sin_port = htons(wake_port);
        // Connected to itself: a datagram from anywhere else is dropped by the system.
        if (listener_ == INVALID_SOCKET || wake_ == INVALID_SOCKET || listen(listener_, 8) != 0 ||
            connect(wake_, reinterpret_cast<sockaddr*>(&self), sizeof self) != 0) {
            error = "cannot listen on 127.0.0.1";
            close_all();
            return false;
        }
        stopping_ = false;
        thread_ = std::thread([this] { serve(); });
        return true;
    }

    void stop() override {
        if (!thread_.joinable()) return;
        stopping_ = true;
        wake();
        thread_.join();
        close_all();
    }

    std::uint16_t port() const override { return port_; }

    std::vector<Request> take() override {
        std::vector<Arrived> got;
        {
            std::lock_guard lock(mutex_);
            got.swap(arrived_);
        }
        std::vector<Request> out;
        out.reserve(got.size());
        for (auto& a : got) {
            a.request.age_ms = ms_since(a.at);
            out.push_back(std::move(a.request));
        }
        return out;
    }

    std::vector<Closed> take_closed() override {
        std::lock_guard lock(mutex_);
        return std::exchange(closed_, {});
    }

    void accept(ConnId conn) override {
        std::lock_guard lock(mutex_);
        if (const auto it = shared_.find(conn); it != shared_.end()) it->second.accepted = true;
    }

    void reply(ConnId conn, std::uint64_t id, std::string line, bool sensitive) override {
        {
            std::lock_guard lock(mutex_);
            const auto it = shared_.find(conn);
            if (it == shared_.end()) return;
            const auto open = it->second.open.find(id);
            if (open != it->second.open.end()) {
                --(open->second ? it->second.open_priority : it->second.open_normal);
                it->second.open.erase(open);
            }
            push(it->second, {id, std::move(line), sensitive});
        }
        wake();
    }

    void notify(ConnId conn, std::string line) override { reply(conn, 0, std::move(line), false); }

    void withdraw(ConnId conn, const std::string& code, const std::string& message) override {
        std::lock_guard lock(mutex_);
        const auto it = shared_.find(conn);
        if (it == shared_.end()) return;
        for (auto& out : it->second.out) {
            if (!out.sensitive) continue;
            it->second.out_bytes -= out.line.size();
            out.line = error_line(out.id, code, message) + "\n";
            out.sensitive = false;
            it->second.out_bytes += out.line.size();
        }
    }

    void close(ConnId conn) override {
        {
            std::lock_guard lock(mutex_);
            if (const auto it = shared_.find(conn); it != shared_.end()) it->second.closing = true;
        }
        wake();
    }

private:
    struct Out {
        std::uint64_t id = 0;
        std::string line;
        bool sensitive = false;
    };
    struct Shared { // guarded by mutex_
        std::deque<Out> out;
        std::size_t out_bytes = 0, open_normal = 0, open_priority = 0;
        std::map<std::uint64_t, bool> open; // unanswered id -> priority
        bool accepted = false, closing = false;
    };
    struct Link { // the serving thread's own
        socket_t sock = INVALID_SOCKET;
        std::string in, sending;
        std::size_t scanned = 0, sent = 0;
        std::uint64_t last_id = 0;
        Clock::time_point since = Clock::now(), progress = since, closing_since{};
        bool closing = false, half_closed = false;
    };
    struct Arrived {
        Request request;
        Clock::time_point at;
    };

    static void push(Shared& shared, Out out) {
        out.line += '\n';
        shared.out_bytes += out.line.size();
        shared.out.push_back(std::move(out));
    }

    static socket_t bound(int type, std::uint16_t& port) {
        const socket_t s = socket(AF_INET, type, 0);
        if (s == INVALID_SOCKET) return s;
        sockaddr_in addr{};
        addr.sin_family = AF_INET;
        addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK); // loopback only
#ifdef _WIN32
        // No other program may bind the same port and take connections meant for us.
        int on = 1;
        setsockopt(s, SOL_SOCKET, SO_EXCLUSIVEADDRUSE, reinterpret_cast<const char*>(&on), sizeof on);
#endif
        if (bind(s, reinterpret_cast<sockaddr*>(&addr), sizeof addr) != 0) {
            close_socket(s);
            return INVALID_SOCKET;
        }
        socklen_t len = sizeof addr;
        getsockname(s, reinterpret_cast<sockaddr*>(&addr), &len);
        port = ntohs(addr.sin_port);
        set_non_blocking(s);
        return s;
    }

    void wake() const {
        const char byte = 1;
        send(wake_, &byte, 1, 0);
    }

    void close_all() {
        for (auto& [id, link] : links_) close_socket(link.sock);
        links_.clear();
        if (listener_ != INVALID_SOCKET) close_socket(listener_);
        if (wake_ != INVALID_SOCKET) close_socket(wake_);
        listener_ = wake_ = INVALID_SOCKET;
        port_ = 0;
#ifdef _WIN32
        WSACleanup();
#endif
        std::lock_guard lock(mutex_);
        shared_.clear();
        arrived_.clear();
        closed_.clear();
    }

    void drop(ConnId id, const std::string& why) {
        const auto it = links_.find(id);
        if (it == links_.end()) return;
        close_socket(it->second.sock);
        secure_zero(it->second.in.data(), it->second.in.size());
        links_.erase(it);
        std::lock_guard lock(mutex_);
        shared_.erase(id);
        closed_.push_back({id, why});
    }

    void serve() {
        while (!stopping_) {
            fd_set readable, writable;
            FD_ZERO(&readable);
            FD_ZERO(&writable);
            FD_SET(listener_, &readable);
            FD_SET(wake_, &readable);
            socket_t top = std::max(listener_, wake_);
            bool timed = false; // something ends by itself: hello, a stalled reader, closing
            {
                std::lock_guard lock(mutex_);
                for (auto& [id, link] : links_) {
                    auto& shared = shared_[id];
                    if (shared.closing && !link.closing) {
                        link.closing = true;
                        link.closing_since = Clock::now();
                    }
                    if (link.closing || shared.out_bytes <= limits_.out_pause) FD_SET(link.sock, &readable);
                    const bool pending = !link.sending.empty() || !shared.out.empty();
                    if (pending) FD_SET(link.sock, &writable);
                    timed |= pending || link.closing || !shared.accepted;
                    top = std::max(top, link.sock);
                }
            }
            timeval tv{};
            tv.tv_sec = timed ? 0 : 1;
            tv.tv_usec = timed ? 50000 : 0;
            if (select(int(top) + 1, &readable, &writable, nullptr, &tv) < 0) {
                std::this_thread::sleep_for(std::chrono::milliseconds(5));
                continue;
            }
            char sink[64];
            if (FD_ISSET(wake_, &readable)) {
                while (recv(wake_, sink, int(sizeof sink), 0) > 0) {}
            }
            if (FD_ISSET(listener_, &readable)) welcome();
            std::vector<ConnId> ids;
            for (const auto& [id, link] : links_) ids.push_back(id);
            for (const auto id : ids) {
                auto& link = links_[id];
                std::string why;
                // A link added by welcome() was not in the sets; FD_ISSET is then false for it.
                if (FD_ISSET(link.sock, &readable) && !receive(id, link, why)) {
                    drop(id, why);
                    continue;
                }
                if (!transmit(id, link, why)) drop(id, why);
            }
        }
    }

    void welcome() {
        while (true) {
            const socket_t s = ::accept(listener_, nullptr, nullptr);
            if (s == INVALID_SOCKET) return;
            set_non_blocking(s);
            int on = 1;
            setsockopt(s, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char*>(&on), sizeof on);
            std::lock_guard lock(mutex_);
            const auto strangers = std::size_t(std::count_if(shared_.begin(), shared_.end(), [](const auto& s) { return !s.second.accepted; }));
            if (links_.size() >= limits_.max_connections || strangers >= limits_.max_strangers) {
                close_socket(s);
                continue;
            }
            const ConnId id = ++next_;
            links_[id].sock = s;
            shared_[id];
        }
    }

    // False: the connection is over.
    bool receive(ConnId id, Link& link, std::string& why) {
        char chunk[65536];
        const int got = int(recv(link.sock, chunk, int(sizeof chunk), 0));
        if (got < 0 && would_block()) return true;
        if (got <= 0) {
            why = "closed by the plugin";
            return false;
        }
        if (link.closing) return true; // only drained
        link.in.append(chunk, std::size_t(got));
        secure_zero(chunk, std::size_t(got)); // a login password may have passed through here
        std::size_t begin = 0;
        bool ok = true;
        while (ok) {
            const auto nl = link.in.find('\n', std::max(begin, link.scanned));
            const auto end = nl == std::string::npos ? link.in.size() : nl;
            if (end - begin > limits_.request_bytes) {
                why = "a request line over " + std::to_string(limits_.request_bytes) + " bytes";
                ok = false;
            } else if (nl == std::string::npos) {
                break;
            } else {
                ok = line(id, link, std::string_view(link.in).substr(begin, nl - begin), why);
                begin = nl + 1;
                link.scanned = begin;
            }
        }
        secure_zero(link.in.data(), begin);
        link.in.erase(0, begin);
        link.scanned = link.in.size();
        return ok;
    }

    bool line(ConnId id, Link& link, std::string_view text, std::string& why) {
        if (text.empty() || text == "\r") return true;
        std::string error;
        auto body = Json::parse_strict(text, &error);
        if (!body || !body->is_object()) {
            why = "not a JSON object: " + error;
            return false;
        }
        const double number = (*body)["id"].as_number(0);
        if (number < 1 || number > 9007199254740991.0 || number != std::floor(number) || std::uint64_t(number) <= link.last_id) {
            why = "id is not a rising positive integer";
            return false;
        }
        link.last_id = std::uint64_t(number);
        Request request{id, link.last_id, (*body)["cmd"].as_string(), std::move(*body), 0};
        const bool priority = is_priority(request.cmd);
        std::lock_guard lock(mutex_);
        auto& shared = shared_[id];
        if (priority ? shared.open_priority >= limits_.max_open_priority : shared.open_normal >= limits_.max_open) {
            push(shared, {request.id, error_line(request.id, "RateLimited", "too many requests without an answer", 50), false});
            return true;
        }
        ++(priority ? shared.open_priority : shared.open_normal);
        shared.open[request.id] = priority;
        arrived_.push_back({std::move(request), Clock::now()});
        return true;
    }

    bool transmit(ConnId id, Link& link, std::string& why) {
        bool known = false;
        if (link.closing && ms_since(link.closing_since) > 1000) {
            why = "closed by the client";
            return false;
        }
        while (true) {
            if (link.sending.empty()) {
                std::lock_guard lock(mutex_);
                auto& shared = shared_[id];
                // One whose request waits is not to blame: the game may be loading a map and look at it later.
                known = shared.accepted || !shared.open.empty();
                if (shared.out_bytes > limits_.out_max) {
                    why = "does not read its replies";
                    return false;
                }
                if (shared.out.empty()) break;
                link.sending = std::move(shared.out.front().line);
                shared.out.pop_front();
                shared.out_bytes -= link.sending.size();
                link.sent = 0;
                link.progress = Clock::now();
            }
            const int n = int(send(link.sock, link.sending.data() + link.sent, int(std::min<std::size_t>(link.sending.size() - link.sent, 1 << 20)), 0));
            if (n < 0 && would_block()) {
                if (ms_since(link.progress) <= limits_.stall_ms) return true;
                why = "does not read its replies";
                return false;
            }
            if (n <= 0) {
                why = "closed by the plugin";
                return false;
            }
            link.progress = Clock::now();
            link.sent += std::size_t(n);
            if (link.sent == link.sending.size()) link.sending.clear();
        }
        if (link.closing) {
            // Half close first: closing with unread input would reset the connection and lose the last reply.
            if (!link.half_closed) shutdown(link.sock, SHUT_WR);
            link.half_closed = true;
            return true;
        }
        why = "no plugin.hello";
        return known || ms_since(link.since) <= limits_.hello_ms;
    }

    TransportLimits limits_;
    socket_t listener_ = INVALID_SOCKET, wake_ = INVALID_SOCKET;
    std::uint16_t port_ = 0;
    std::atomic<bool> stopping_{false};
    std::thread thread_;
    std::map<ConnId, Link> links_; // serving thread
    ConnId next_ = 0;
    std::mutex mutex_;
    std::map<ConnId, Shared> shared_;
    std::vector<Arrived> arrived_;
    std::vector<Closed> closed_;
};

} // namespace

std::shared_ptr<Transport> make_ipc_server(TransportLimits limits) { return std::make_shared<IpcServer>(limits); }

} // namespace client::plugins
