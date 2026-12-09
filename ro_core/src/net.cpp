#include "ro/net.hpp"
#include "ro/char_select.hpp"
#include "ro/pincode.hpp"

#include <algorithm>
#include <climits>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <sstream>
#include <thread>

#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#else
#include <arpa/inet.h>
#include <cerrno>
#include <fcntl.h>
#include <netdb.h>
#include <poll.h>
#include <sys/socket.h>
#include <unistd.h>
#endif

namespace ro::net {

using namespace protocol;

namespace {

#ifdef _WIN32
using socket_t = SOCKET;
const socket_t no_socket = INVALID_SOCKET;
constexpr short read_event = POLLRDNORM, write_event = POLLWRNORM;
constexpr int send_flags = 0;
#else
using socket_t = int;
const socket_t no_socket = -1;
constexpr short read_event = POLLIN, write_event = POLLOUT;
// review ro_core#8: a send on a socket the peer closed raises SIGPIPE, which
// ends the process. Linux has MSG_NOSIGNAL per call; macOS/BSD have
// SO_NOSIGPIPE per socket (set in connect_to).
#ifdef MSG_NOSIGNAL
constexpr int send_flags = MSG_NOSIGNAL;
#else
constexpr int send_flags = 0;
#endif
#endif

socket_t native(std::intptr_t s) { return socket_t(s); }

std::string hex(std::uint16_t id) {
    char text[8];
    std::snprintf(text, sizeof text, "0x%04x", id);
    return text;
}

int last_error() {
#ifdef _WIN32
    return WSAGetLastError();
#else
    return errno;
#endif
}

bool would_block(int error) {
#ifdef _WIN32
    return error == WSAEWOULDBLOCK || error == WSAEINPROGRESS;
#else
    return error == EAGAIN || error == EWOULDBLOCK || error == EINPROGRESS;
#endif
}

bool interrupted(int error) {
#ifdef _WIN32
    return error == WSAEINTR;
#else
    return error == EINTR;
#endif
}

void close_socket(socket_t s) {
#ifdef _WIN32
    closesocket(s);
#else
    ::close(s);
#endif
}

bool set_non_blocking(socket_t s) {
#ifdef _WIN32
    u_long on = 1;
    return ioctlsocket(s, FIONBIO, &on) == 0;
#else
    const int flags = fcntl(s, F_GETFL, 0);
    return flags >= 0 && fcntl(s, F_SETFL, flags | O_NONBLOCK) == 0;
#endif
}

// Milliseconds until deadline, 0 when it passed, at most INT_MAX
// (review ro_core#22: a far deadline must not wrap to a negative timeout).
long long ms_until(Clock::time_point deadline) {
    const auto now = Clock::now();
    if (deadline <= now) return 0;
    const auto left = std::chrono::ceil<std::chrono::milliseconds>(deadline - now).count();
    return std::min<long long>(left, INT_MAX);
}

} // namespace

SocketLibrary::SocketLibrary() {
#ifdef _WIN32
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) throw NetError("WSAStartup failed");
#endif
}

SocketLibrary::~SocketLibrary() {
#ifdef _WIN32
    WSACleanup();
#endif
}

std::uint32_t tick() {
    return std::uint32_t(
        std::chrono::duration_cast<std::chrono::milliseconds>(Clock::now().time_since_epoch()).count());
}

Connection::Connection(const std::string& host, std::uint16_t port, const PacketLengths& lengths, std::string name,
                       CancelFlag cancel, std::chrono::milliseconds timeout)
    : reader_(lengths), name_(std::move(name)), cancel_(std::move(cancel)) {
    check_cancel();
    addrinfo hints{};
    hints.ai_family = AF_INET;
    hints.ai_socktype = SOCK_STREAM;
    addrinfo* found = nullptr;
    // getaddrinfo itself cannot be cancelled; the servers are IP addresses
    // here (rathena sends them as such in AC_ACCEPT_LOGIN / HC_NOTIFY_ZONESVR).
    if (getaddrinfo(host.c_str(), std::to_string(port).c_str(), &hints, &found) != 0 || !found) {
        throw NetError(name_ + ": cannot resolve " + host);
    }
    const auto deadline = Clock::now() + timeout;
    std::string why;
    try {
        // review ro_core#24: try every address getaddrinfo gave.
        for (auto* address = found; address; address = address->ai_next) {
            if (connect_to(address, deadline, why)) break;
        }
    } catch (...) {
        freeaddrinfo(found);
        close();
        throw;
    }
    freeaddrinfo(found);
    if (native(socket_) == no_socket) {
        throw NetError(name_ + ": cannot connect to " + host + ":" + std::to_string(port) +
                       (why.empty() ? "" : " (" + why + ")"));
    }
}

bool Connection::connect_to(const void* entry, Clock::time_point deadline, std::string& why) {
    const auto& address = *static_cast<const addrinfo*>(entry);
    const auto s = ::socket(address.ai_family, address.ai_socktype, address.ai_protocol);
    if (s == no_socket) {
        why = "no socket";
        return false;
    }
    socket_ = std::intptr_t(s);
    const auto fail = [&](std::string reason) {
        why = std::move(reason);
        close();
        return false;
    };
    if (!set_non_blocking(s)) return fail("cannot make the socket non-blocking");
#if !defined(_WIN32) && defined(SO_NOSIGPIPE)
    const int on = 1;
    setsockopt(s, SOL_SOCKET, SO_NOSIGPIPE, &on, sizeof on); // review ro_core#8 (macOS/BSD)
#endif
    if (::connect(s, address.ai_addr, int(address.ai_addrlen)) == 0) return true;
    const int error = last_error();
    if (!would_block(error) && !interrupted(error)) return fail("refused");
    // Non-blocking connect: wait until the socket is writable (connected or
    // failed), then read the result from SO_ERROR.
#ifdef _WIN32
    // WSAPoll did not report a failed connect before Windows 10 2004
    // (Microsoft's WSAPoll documentation); select() reports it in exceptfds.
    while (true) {
        check_cancel();
        const auto left = ms_until(deadline);
        const auto step = cancel_ ? std::min<long long>(left, cancel_slice_ms) : left;
        fd_set writable, failed;
        FD_ZERO(&writable);
        FD_ZERO(&failed);
        FD_SET(s, &writable);
        FD_SET(s, &failed);
        timeval wait_time{long(step / 1000), long(step % 1000 * 1000)};
        const int ready = ::select(0, nullptr, &writable, &failed, &wait_time);
        if (ready == SOCKET_ERROR) return fail("select failed");
        if (ready > 0) {
            if (FD_ISSET(s, &failed)) return fail("refused");
            break;
        }
        if (left == 0) return fail("timed out");
    }
#else
    if (!wait(write_event, deadline)) return fail("timed out");
#endif
    int result = 0;
    socklen_t length = sizeof result;
    if (getsockopt(s, SOL_SOCKET, SO_ERROR, reinterpret_cast<char*>(&result), &length) != 0 || result != 0) {
        return fail("refused");
    }
    return true;
}

Connection::~Connection() { close(); }

void Connection::close() {
    if (native(socket_) == no_socket) return;
    close_socket(native(socket_));
    socket_ = std::intptr_t(no_socket);
}

void Connection::check_cancel() const {
    if (cancel_ && cancel_->load()) throw NetError(name_ + ": cancelled");
}

int Connection::wait(int events, Clock::time_point deadline) {
    while (true) {
        check_cancel();
        const auto left = ms_until(deadline);
        const int step = int(cancel_ ? std::min<long long>(left, cancel_slice_ms) : left);
#ifdef _WIN32
        WSAPOLLFD poll_fd{native(socket_), short(events), 0};
        const int ready = WSAPoll(&poll_fd, 1, step);
        if (ready == SOCKET_ERROR) throw NetError(name_ + ": poll failed");
#else
        pollfd poll_fd{native(socket_), short(events), 0};
        const int ready = ::poll(&poll_fd, 1, step);
        if (ready < 0 && errno == EINTR) continue; // review ro_core#22
        if (ready < 0) throw NetError(name_ + ": poll failed");
#endif
        if (ready > 0) {
            // review ro_core#9: a closed or invalid socket shows up here, not in recv.
            if (poll_fd.revents & POLLNVAL) throw NetError(name_ + ": the socket is not open");
            return poll_fd.revents;
        }
        if (left == 0) return 0;
    }
}

void Connection::send(const Bytes& packet) {
    // review ro_core#8: the trace below reads the id; check before sending.
    if (packet.size() < 2) throw NetError(name_ + ": a packet needs at least its 2-byte id");
    check_cancel();
    const auto deadline = Clock::now() + send_timeout;
    std::size_t sent = 0;
    while (sent < packet.size()) {
        const int chunk = int(std::min<std::size_t>(packet.size() - sent, INT_MAX));
        const auto n = ::send(native(socket_), reinterpret_cast<const char*>(packet.data() + sent), chunk, send_flags);
        if (n > 0) {
            sent += std::size_t(n);
            continue;
        }
        const int error = last_error();
        if (n < 0 && interrupted(error)) continue;
        if (n < 0 && would_block(error)) {
            // The send buffer is full: wait for room, then send the rest of
            // this packet (it must stay one packet; see net.hpp).
            if (!wait(write_event, deadline)) throw NetError(name_ + ": send timed out");
            continue;
        }
        throw NetError(name_ + ": send failed");
    }
    if (trace) trace("[" + name_ + "] -> " + hex(packet_id(packet)) + " (" + std::to_string(packet.size()) + ")");
}

bool Connection::fill(Clock::time_point deadline) {
    if (!wait(read_event, deadline)) return false;
    std::uint8_t buffer[16384];
    while (true) {
        const auto n = ::recv(native(socket_), reinterpret_cast<char*>(buffer), int(sizeof buffer), 0);
        if (n > 0) {
            reader_.feed({buffer, std::size_t(n)});
            return true;
        }
        if (n == 0) throw NetError(name_ + ": server closed the connection");
        const int error = last_error();
        if (interrupted(error)) continue;
        // review ro_core#9: poll can report a socket readable with nothing
        // to read; the non-blocking recv then says so instead of blocking.
        if (would_block(error)) return false;
        throw NetError(name_ + ": receive failed");
    }
}

std::optional<Bytes> Connection::receive(Clock::time_point deadline) {
    while (true) {
        if (auto packet = reader_.next()) {
            if (trace) {
                trace("[" + name_ + "] <- " + hex(packet_id(*packet)) + " (" + std::to_string(packet->size()) + ")");
            }
            return packet;
        }
        if (Clock::now() >= deadline) return std::nullopt;
        static_cast<void>(fill(deadline));
    }
}

std::optional<Bytes> Connection::receive_raw(std::size_t n, Clock::time_point deadline) {
    while (true) {
        if (auto bytes = reader_.take(n)) return bytes;
        if (Clock::now() >= deadline) return std::nullopt;
        static_cast<void>(fill(deadline));
    }
}

std::optional<Bytes> Connection::poll() {
    while (true) {
        if (auto packet = reader_.next()) {
            if (trace) {
                trace("[" + name_ + "] <- " + hex(packet_id(*packet)) + " (" + std::to_string(packet->size()) + ")");
            }
            return packet;
        }
        if (!fill(Clock::now())) return std::nullopt;
    }
}

std::string ban_text(std::uint8_t code) {
    switch (code) {
    case 1: return "server closed / no map server";
    case 2: return "someone has already logged in with this ID";
    case 8: return "still logged in (previous session not cleared yet; wait 10 s)";
    // rathena/src/map/clif.cpp clif_GM_kick sends 15 (@kick).
    case 15: return "disconnected by a GM";
    default: return "code " + std::to_string(code);
    }
}

Ticket select_character(const Account& account, const PacketLengths& lengths, const Log& log, const Log& trace) {
    // The same steps the login screen runs one by one (ro/char_select.hpp).
    const auto say = [&](const std::string& line) {
        if (log) log(line);
    };
    auto accepted = login(account, lengths, log, trace);
    const auto server = accepted.servers.front();
    CharSession session(std::move(accepted), server, lengths, trace);
    session.enter(account, log);
    const auto& characters = session.characters();
    const auto chosen = std::ranges::find_if(characters, [&](const CharEntry& c) {
        return account.character.empty() || c.info.name == account.character;
    });
    if (chosen == characters.end()) {
        throw NetError(account.character.empty() ? "char: the account has no character"
                                                 : "char: no character named " + account.character);
    }
    session.select(chosen->info);
    const auto deadline = Clock::now() + std::chrono::seconds(10);
    while (true) {
        for (const auto& event : session.poll()) {
            using Type = CharSession::Event::Type;
            if (event.type == Type::zone) {
                auto ticket = session.ticket();
                say("char: selected character " + std::to_string(ticket.zone.char_id) + ", map " + ticket.zone.map +
                    " at " + ticket.zone.ip + ":" + std::to_string(ticket.zone.port));
                return ticket;
            }
            if (event.type == Type::select_refused) throw NetError("char: selection refused");
            if (event.type == Type::map_unavailable) throw NetError("char: no map server has that map");
            if (event.type == Type::banned) throw NetError("char: " + ban_text(std::uint8_t(event.code)));
            if (event.type == Type::closed) throw NetError("char: server closed the connection");
        }
        if (account.cancel && account.cancel->load()) throw NetError("char: cancelled");
        if (Clock::now() >= deadline) throw NetError("char: no answer to character selection");
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
}

std::unique_ptr<Connection> connect_map(const Ticket& ticket, const PacketLengths& lengths, CancelFlag cancel) {
    auto connection = std::make_unique<Connection>(ticket.zone.ip, ticket.zone.port, lengths, "map", std::move(cancel));
    connection->send(encode_map_enter(ticket.login.account_id, ticket.zone.char_id, ticket.login.login_id1, tick(),
                                      ticket.character.sex));
    return connection;
}

std::filesystem::path find_packet_lengths(const std::vector<std::filesystem::path>& bases) {
    // The client's own table (tools/datagen/gen_packet_lengths.py): beside the
    // program in an installed dist/, or under protocol/ in a source tree.
    const std::filesystem::path name = packet_length_file;
    std::error_code error;
    for (const auto& base : bases) {
        if (std::filesystem::is_regular_file(base / name, error)) return base / name;
        if (std::filesystem::is_regular_file(base / "protocol" / name, error)) return base / "protocol" / name;
    }
    return {};
}

PacketLengths load_packet_lengths(const std::filesystem::path& table, std::size_t* loaded) {
    std::ifstream file(table, std::ios::binary);
    if (!file) throw NetError("cannot read " + table.string());
    std::stringstream text;
    text << file.rdbuf();
    PacketLengths lengths;
    const auto count = lengths.load_text(text.str());
    if (loaded) *loaded = count;
    add_known_lengths(lengths);
    return lengths;
}

} // namespace ro::net
