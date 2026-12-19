// ro::net::Connection against a listening socket on 127.0.0.1: packets both
// ways, poll() that does not block, connect timeouts and CancelFlag
// (review ro_core#8, #9, #22; refactor-review P2 "closing the window during
// a reconnect waits for the network"), and no SIGPIPE when the peer is gone.
#include "ro/net.hpp"

#include <atomic>
#include <chrono>
#include <iostream>
#include <memory>
#include <stdexcept>
#include <string>
#include <thread>

#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#else
#include <arpa/inet.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <unistd.h>
#endif

namespace {

using namespace ro::net;
using ro::protocol::Bytes;
using ro::protocol::PacketLengths;
using namespace std::chrono_literals;

#ifdef _WIN32
using socket_t = SOCKET;
void close_socket(socket_t s) { closesocket(s); }
#else
using socket_t = int;
void close_socket(socket_t s) { ::close(s); }
#endif

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

// A listening socket on 127.0.0.1 with a free port.
struct Listener {
    socket_t socket;
    std::uint16_t port = 0;
    Listener() {
        socket = ::socket(AF_INET, SOCK_STREAM, 0);
        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        require(::bind(socket, reinterpret_cast<sockaddr*>(&address), sizeof address) == 0, "bind");
        require(::listen(socket, 4) == 0, "listen");
        socklen_t length = sizeof address;
        require(::getsockname(socket, reinterpret_cast<sockaddr*>(&address), &length) == 0, "getsockname");
        port = ntohs(address.sin_port);
    }
    ~Listener() { close_socket(socket); }
    socket_t accept() { return ::accept(socket, nullptr, nullptr); }
};

// Every id this test sends has a fixed length (0x0187 CZ_PING-like: 6).
PacketLengths lengths() {
    PacketLengths table;
    table.set(0x0187, 6);
    return table;
}

using Seconds = std::chrono::duration<double>;
double since(std::chrono::steady_clock::time_point start) {
    return Seconds(std::chrono::steady_clock::now() - start).count();
}

void test_round_trip() {
    Listener server;
    const auto table = lengths();
    Connection link("127.0.0.1", server.port, table, "test");
    const auto peer = server.accept();
    require(peer != socket_t(-1), "accept");

    // poll() with nothing sent returns at once.
    const auto start = std::chrono::steady_clock::now();
    require(!link.poll(), "poll with nothing to read");
    require(since(start) < 0.05, "poll did not block");

    link.send(Bytes{0x87, 0x01, 1, 2, 3, 4});
    char got[6]{};
    std::size_t have = 0;
    while (have < 6) {
        const auto n = ::recv(peer, got + have, int(6 - have), 0);
        require(n > 0, "server recv");
        have += std::size_t(n);
    }
    require(got[0] == char(0x87) && got[5] == 4, "packet reached the server");

    const char answer[6]{char(0x87), 0x01, 9, 8, 7, 6};
    require(::send(peer, answer, 6, 0) == 6, "server send");
    const auto packet = link.receive(std::chrono::steady_clock::now() + 2s);
    require(packet && packet->size() == 6 && (*packet)[2] == 9, "packet reached the client");

    // A packet shorter than its id is refused before anything is sent.
    bool refused = false;
    try {
        link.send(Bytes{0x87});
    } catch (const NetError&) {
        refused = true;
    }
    require(refused, "1-byte packet refused");
    close_socket(peer);
}

void test_cancel_receive() {
    Listener server;
    const auto table = lengths();
    auto cancel = std::make_shared<std::atomic<bool>>(false);
    Connection link("127.0.0.1", server.port, table, "test", cancel);
    const auto peer = server.accept();
    std::thread stopper([&] {
        std::this_thread::sleep_for(200ms);
        cancel->store(true);
    });
    const auto start = std::chrono::steady_clock::now();
    std::string error;
    try {
        // time_point::max(): review ro_core#22, a far deadline must not wrap.
        (void)link.receive(std::chrono::steady_clock::time_point::max());
    } catch (const NetError& e) {
        error = e.what();
    }
    stopper.join();
    require(error.find("cancelled") != std::string::npos, "receive cancelled, got \"" + error + "\"");
    require(since(start) < 1.5, "receive stopped soon after the cancel");
    close_socket(peer);
}

void test_cancel_before_connect() {
    Listener server;
    const auto table = lengths();
    auto cancel = std::make_shared<std::atomic<bool>>(true);
    bool cancelled = false;
    try {
        Connection link("127.0.0.1", server.port, table, "test", cancel);
    } catch (const NetError& e) {
        cancelled = std::string(e.what()).find("cancelled") != std::string::npos;
    }
    require(cancelled, "a set CancelFlag stops the connect");
}

void test_connect_timeout() {
    // 10.255.255.1 is a private address nothing answers on here (推論: on
    // some networks the connect fails at once instead; both are fine, only a
    // long wait is not).
    const auto table = lengths();
    auto cancel = std::make_shared<std::atomic<bool>>(false);
    const auto start = std::chrono::steady_clock::now();
    bool failed = false;
    try {
        Connection link("10.255.255.1", 6900, table, "test", cancel, 300ms);
    } catch (const NetError&) {
        failed = true;
    }
    require(failed && since(start) < 2.0, "connect gave up after its timeout");

    std::thread stopper([&] {
        std::this_thread::sleep_for(200ms);
        cancel->store(true);
    });
    const auto again = std::chrono::steady_clock::now();
    failed = false;
    try {
        Connection link("10.255.255.1", 6900, table, "test", cancel, 30s);
    } catch (const NetError&) {
        failed = true;
    }
    stopper.join();
    require(failed && since(again) < 2.0, "a cancel stops a long connect");
}

void test_refused() {
    std::uint16_t port;
    {
        Listener probe;
        port = probe.port;
    } // closed: nothing listens on that port now
    const auto table = lengths();
    bool failed = false;
    try {
        Connection link("127.0.0.1", port, table, "test", {}, 3s);
    } catch (const NetError&) {
        failed = true;
    }
    require(failed, "connect to a closed port fails");
}

// review ro_core#8: sending to a peer that closed raises SIGPIPE on POSIX
// unless MSG_NOSIGNAL / SO_NOSIGPIPE is used; the process would end here.
void test_peer_gone() {
    Listener server;
    const auto table = lengths();
    Connection link("127.0.0.1", server.port, table, "test");
    close_socket(server.accept());
    bool failed = false;
    for (int i = 0; i < 1000 && !failed; ++i) {
        try {
            link.send(Bytes{0x87, 0x01, 0, 0, 0, 0});
        } catch (const NetError&) {
            failed = true;
        }
        std::this_thread::sleep_for(1ms);
    }
    require(failed, "send to a closed peer reports NetError");
}

} // namespace

int main() {
    try {
        SocketLibrary sockets;
        test_round_trip();
        test_cancel_receive();
        test_cancel_before_connect();
        test_connect_timeout();
        test_refused();
        test_peer_gone();
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "net: ok\n";
    return 0;
}
