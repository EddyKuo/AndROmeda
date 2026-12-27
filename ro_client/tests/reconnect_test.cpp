// Logging in again after a lost connection (ro_client/src/app/reconnect.hpp): how many tries, how far apart, and
// what ends them. A made-up login server on this machine; retry_now() skips the waits.
#include "app/reconnect.hpp"

#include "ro/char_select.hpp"

#include <atomic>
#include <iostream>
#include <string>
#include <thread>
#include <vector>
#ifdef _WIN32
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

namespace {

namespace protocol = ro::protocol;
using ro::net::NetError;
using ro::net::Refusal;
using ro::net::RefusedError;

int failures = 0;
void check(bool ok, const std::string& what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}

void close_socket(Socket s) {
#ifdef _WIN32
    ::closesocket(s);
#else
    ::close(s);
#endif
}

// Answers every login with the same packet, or hangs up without one, and counts them.
class LoginServer {
public:
    explicit LoginServer(protocol::Bytes answer) : answer_(std::move(answer)) {
#ifdef _WIN32
        WSADATA data;
        (void)WSAStartup(MAKEWORD(2, 2), &data);
#endif
        socket_ = ::socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        sockaddr_in address{};
        address.sin_family = AF_INET;
        address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        ok_ = ::bind(socket_, reinterpret_cast<sockaddr*>(&address), sizeof address) == 0 && ::listen(socket_, 4) == 0;
        socklen_t size = sizeof address;
        ::getsockname(socket_, reinterpret_cast<sockaddr*>(&address), &size);
        port_ = ntohs(address.sin_port);
        thread_ = std::thread([this] { serve(); });
    }
    ~LoginServer() {
        done_ = true;
        thread_.join();
        close_socket(socket_);
    }
    [[nodiscard]] bool ok() const { return ok_; }
    [[nodiscard]] std::uint16_t port() const { return port_; }
    [[nodiscard]] int logins() const { return logins_; }

private:
    void serve() {
        while (!done_) {
            fd_set set;
            FD_ZERO(&set);
            FD_SET(socket_, &set);
            timeval wait{0, 20000};
            if (::select(int(socket_) + 1, &set, nullptr, nullptr, &wait) <= 0) continue;
            const auto peer = ::accept(socket_, nullptr, nullptr);
            char asked[512];
            (void)::recv(peer, asked, sizeof asked, 0);
            ++logins_;
            if (!answer_.empty()) (void)::send(peer, reinterpret_cast<const char*>(answer_.data()), int(answer_.size()), 0);
            close_socket(peer);
        }
    }
    protocol::Bytes answer_;
    Socket socket_{};
    bool ok_ = false;
    std::uint16_t port_ = 0;
    std::atomic<bool> done_ = false;
    std::atomic<int> logins_ = 0;
    std::thread thread_;
};

protocol::Bytes login_refusal(std::uint8_t code) {
    protocol::Bytes out(26);
    out[0] = 0x3e, out[1] = 0x08, out[2] = code;
    return out;
}
protocol::Bytes ban(std::uint8_t code) { return {0x81, 0x00, code}; }

struct Game {
    LoginServer server;
    protocol::PacketLengths lengths;
    std::optional<Reconnect> reconnect;
    Game(protocol::Bytes answer, bool endless) : server(std::move(answer)) {
        check(server.ok(), "a socket to listen on");
        lengths.set(0x083e, 26), lengths.set(0x0081, 3);
        ro::net::Account account;
        account.port = server.port();
        reconnect.emplace(account, lengths, false);
        reconnect->keep_trying(endless);
    }
    // One try, without its wait.
    void attempt() {
        const int before = server.logins();
        reconnect->retry_now();
        for (int i = 0; i < 1000; ++i) {
            check(!reconnect->update(), "nobody lets us in");
            if (server.logins() > before && (reconnect->gave_up() || reconnect->progress().find("秒後") != std::string::npos)) return;
            std::this_thread::sleep_for(std::chrono::milliseconds(5));
        }
        check(false, "the try did not end");
    }
};

void waits() {
    const std::vector<double> planned{3, 6, 12, 24, 30, 30};
    for (int n = 0; n < Reconnect::max_tries; ++n) {
        check(Reconnect::wait_s(n, false) == planned[std::size_t(n)] && Reconnect::wait_s(n, true) == planned[std::size_t(n)],
              "the same first waits, try " + std::to_string(n + 1));
    }
    check(!Reconnect::wait_s(Reconnect::max_tries, false), "without a settings file: no seventh");
    check(Reconnect::wait_s(Reconnect::max_tries, true) == 60 && Reconnect::wait_s(5000, true) == 60, "with one: every minute, without end");
}

void refusals() {
    const auto ends = [](Refusal::Source source, std::uint32_t code) {
        return Reconnect::final_refusal(RefusedError("x", Refusal{source, code, {}}));
    };
    using Source = Refusal::Source;
    for (const std::uint32_t code : {0u, 1u, 2u, 3u, 4u, 6u, 11u, 99u}) check(ends(Source::login_refused, code), "refused, code " + std::to_string(code));
    check(!ends(Source::login_refused, 7), "a full server has room later");
    check(ends(Source::banned, 2), "somebody else logged in");
    check(!ends(Source::banned, 1) && !ends(Source::banned, 8), "closed, or still logged in: both pass");
    check(ends(Source::pincode, 0), "a wrong PIN is not tried again and again");
    check(!ends(Source::connect, 0) && !ends(Source::timeout, 0) && !ends(Source::no_char_server, 0) && !ends(Source::char_refused, 0),
          "a server that is away comes back");
    check(Reconnect::final_refusal(NetError("char: " + ro::net::ban_text(2))), "somebody else, while the character is chosen");
    check(!Reconnect::final_refusal(NetError("char: " + ro::net::ban_text(8))) && !Reconnect::final_refusal(NetError("char: no answer")), "not these");
}

void tries() {
    {
        Game game({}, false);
        game.reconnect->lost("closed", true);
        check(game.reconnect->progress().find("第 1/6 次") != std::string::npos, "counted out of six");
        for (int n = 0; n < Reconnect::max_tries; ++n) {
            check(!game.reconnect->gave_up(), "still trying");
            game.attempt();
        }
        check(game.reconnect->gave_up() && game.server.logins() == Reconnect::max_tries, "six, and no more");
    }
    {
        Game game({}, true);
        game.reconnect->lost("closed", true);
        for (int n = 0; n < Reconnect::max_tries + 3; ++n) game.attempt();
        check(!game.reconnect->gave_up() && game.reconnect->active(), "no end");
        const auto line = game.reconnect->progress();
        check(line.starts_with("60 秒後第 10 次重試") && line.find("/6") == std::string::npos, "every minute: " + line);
    }
    {
        Game game(ban(8), true);
        game.reconnect->lost("closed", true);
        game.attempt();
        check(!game.reconnect->gave_up(), "still logged in: goes away by itself");
    }
    for (const auto& answer : {login_refusal(1), login_refusal(6), ban(2)}) {
        Game game(answer, true);
        game.reconnect->lost("closed", true);
        game.attempt();
        check(game.reconnect->gave_up() && game.server.logins() == 1, "refused for good: one try");
        check(game.reconnect->progress().starts_with("伺服器拒絕登入"), "and the banner says so");
    }
    {
        Game game(login_refusal(1), false);
        game.reconnect->lost("closed", true);
        game.attempt();
        check(!game.reconnect->gave_up(), "without a settings file as before");
    }
    {
        Game game({}, true);
        game.reconnect->lost("someone has already logged in", false);
        check(game.reconnect->gave_up(), "another login took the account: no try at all");
        check(!game.reconnect->update() && game.server.logins() == 0, "nor later");
    }
}

} // namespace

int main() {
    waits();
    refusals();
    tries();
    if (failures) return 1;
    std::cout << "reconnect: all checks passed\n";
    return 0;
}
