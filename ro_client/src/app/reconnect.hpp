#pragma once

#include "ro/net.hpp"

#include <atomic>
#include <chrono>
#include <functional>
#include <future>
#include <memory>
#include <optional>
#include <string>

// Logging back in after the map-server connection drops (socket closed, a
// read or write error, or the server's SC_NOTIFY_BAN). The login and
// character selection run on a worker thread so the window keeps drawing;
// tries are spaced 3, 6, 12, 24, 30, 30 s apart and stop after six; with
// keep_trying() they go on, one every 60 s, until the server refuses the
// account itself.
//
// roBrowserLegacy has no automatic reconnect: an unexpected close of the
// map socket only shows "Disconnected from Server."
// (roBrowserLegacy/src/Network/NetworkManager.js onClose). The schedule here
// is this project's own; the first wait is there because the char server may
// still hold the old session for a moment (推論; rathena answers such a
// login with SC_NOTIFY_BAN 8, see ro::net::ban_text).
class Reconnect {
public:
    struct Session {
        ro::net::Ticket ticket;
        std::unique_ptr<ro::net::Connection> link; // CZ_ENTER already sent
    };

    static constexpr int max_tries = 6;

    // lengths must outlive every connection made here: the packet reader
    // keeps a pointer to it (ro::protocol::PacketReader).
    Reconnect(ro::net::Account account, const ro::protocol::PacketLengths& lengths, bool trace);
    ~Reconnect();

    // The connection was lost. allowed = false (another login took the
    // account, SC_NOTIFY_BAN 2) shows the reason without retrying.
    void lost(const std::string& reason, bool allowed);
    // Starts a try when its time has come; returns the new session once one
    // finished. A failed try schedules the next one.
    [[nodiscard]] std::optional<Session> update();
    // Back in the map: the next loss starts counting from one again.
    void settled();
    // Nobody may be there to press F12 (a plugin plays from its settings
    // file): do not stop after max_tries. In turn a refusal that will not go
    // away by itself (final_refusal) ends it at once.
    void keep_trying(bool on) { endless_ = on; }
    // The wait before the next try after so many; nullopt: no more.
    [[nodiscard]] static std::optional<double> wait_s(int tries, bool endless);
    // The password, a ban, the PIN, or another login that took the account.
    [[nodiscard]] static bool final_refusal(const std::exception& error);
    // Retry now (skips the wait), after giving up too.
    void retry_now();

    // Disconnected: waiting for, or running, a try, or given up.
    [[nodiscard]] bool active() const { return state_ != State::idle && state_ != State::entering; }
    [[nodiscard]] bool gave_up() const { return state_ == State::gave_up; }
    [[nodiscard]] std::string reason() const; // in Chinese (network_text.hpp)
    // One line for the banner: "第 2/6 次重試，5 秒後" and the like.
    [[nodiscard]] std::string progress() const;
    // The PIN the char server accepted, reused for the next try.
    void remember_pincode(const std::string& pin) {
        if (!pin.empty()) account_.pincode = pin;
    }

    // --on-disconnect login (char-manage): instead of retrying, show the
    // login screens again, as roBrowserLegacy does
    // (src/Network/NetworkManager.js onClose -> UIManager.showErrorBox
    // 'Disconnected from Server.' -> GameEngine.reload -> server list / login).
    // screen runs those screens (blocking; login_screen.hpp) with the reason
    // and returns the ticket, or nothing when the window was closed.
    using LoginScreen = std::function<std::optional<ro::net::Ticket>(const std::string& reason)>;
    void use_login_screen(LoginScreen screen) { screen_ = std::move(screen); }
    // The window was closed on the login screen: the game should end.
    [[nodiscard]] bool window_closed() const { return window_closed_; }

private:
    // entering: logged in again, waiting for the map to accept us; a loss
    // then keeps counting tries instead of starting over.
    enum class State { idle, waiting, trying, entering, gave_up };
    using Clock = std::chrono::steady_clock;
    void schedule();

    ro::net::Account account_;
    const ro::protocol::PacketLengths& lengths_;
    bool trace_ = false;
    State state_ = State::idle;
    int tries_ = 0;
    bool endless_ = false, refused_ = false;
    Clock::time_point next_{};
    std::string reason_, last_error_;
    std::future<Session> pending_;
    // Stops a running try when this object goes (window closed): its
    // connects and waits throw within ro::net::Connection::cancel_slice_ms.
    std::shared_ptr<std::atomic<bool>> cancel_ = std::make_shared<std::atomic<bool>>(false);
    LoginScreen screen_;
    bool window_closed_ = false;
};

// Account::ask_pincode for the first login: prints what the char server
// wants and reads four digits from standard input ("" when there is none).
[[nodiscard]] std::string ask_pincode_on_console(const std::string& what);
