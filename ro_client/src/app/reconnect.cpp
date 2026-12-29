#include "app/reconnect.hpp"

#include "locale/network_text.hpp"

#include "ro/char_select.hpp"

#include <algorithm>
#include <iostream>

namespace {
constexpr double first_wait_s = 3, longest_wait_s = 30, endless_wait_s = 60;
} // namespace

Reconnect::Reconnect(ro::net::Account account, const ro::protocol::PacketLengths& lengths, bool trace)
    : account_(std::move(account)), lengths_(lengths), trace_(trace) {
    account_.ask_pincode = {}; // no console prompt from the worker thread
}

Reconnect::~Reconnect() {
    if (!pending_.valid()) return;
    // refactor-review P2: the try's connects and receives stop on the flag,
    // so this waits about 100 ms instead of a whole connect or login timeout.
    // Only a try still running gets it: a finished one's connection may be
    // the game's map link now.
    cancel_->store(true);
    pending_.wait();
}

std::optional<double> Reconnect::wait_s(int tries, bool endless) {
    if (tries >= max_tries) return endless ? std::optional(endless_wait_s) : std::nullopt;
    return std::min(longest_wait_s, first_wait_s * double(1 << std::min(tries, 10)));
}

bool Reconnect::final_refusal(const std::exception& error) {
    using Source = ro::net::Refusal::Source;
    if (const auto* refused = dynamic_cast<const ro::net::RefusedError*>(&error)) {
        switch (refused->refusal.source) {
        case Source::login_refused: return refused->refusal.code != 7; // rathena loginclif.cpp: 7 is a full server
        case Source::banned: return refused->refusal.code == 2;        // 1 server closed, 8 still logged in: both pass
        case Source::pincode: return true;
        default: return false;
        }
    }
    // While the character is chosen the same SC_NOTIFY_BAN comes as text only (ro_core net.cpp select_character).
    return std::string_view(error.what()).ends_with(ro::net::ban_text(2));
}

void Reconnect::lost(const std::string& reason, bool allowed) {
    reason_ = reason;
    refused_ = false;
    last_error_.clear();
    if (screen_) {
        // Back to the login screen on the next update(), whatever the reason.
        state_ = State::waiting;
        next_ = Clock::now();
        std::cerr << "reconnect: back to the login screen (" << reason << ")\n";
        return;
    }
    if (!allowed) {
        state_ = State::gave_up;
        std::cerr << "reconnect: not retrying (" << reason << ")\n";
        return;
    }
    if (state_ != State::entering) tries_ = 0;
    schedule();
}

void Reconnect::schedule() {
    const auto wait = wait_s(tries_, endless_);
    if (!wait) {
        state_ = State::gave_up;
        std::cerr << "reconnect: gave up after " << tries_ << " tries\n";
        return;
    }
    state_ = State::waiting;
    next_ = Clock::now() + std::chrono::milliseconds(int(*wait * 1000));
    std::cerr << "reconnect: try " << tries_ + 1;
    if (!endless_) std::cerr << "/" << max_tries;
    std::cerr << " in " << *wait << " s\n";
}

void Reconnect::retry_now() {
    if (state_ == State::trying) return;
    if (state_ == State::gave_up) tries_ = 0;
    refused_ = false;
    state_ = State::waiting;
    next_ = Clock::now();
}

void Reconnect::settled() {
    if (state_ != State::entering) return;
    state_ = State::idle;
    tries_ = 0;
    last_error_.clear();
}

std::optional<Reconnect::Session> Reconnect::update() {
    if (screen_) {
        if (state_ != State::waiting || window_closed_) return std::nullopt;
        state_ = State::trying;
        const auto ticket = screen_(last_error_.empty() ? reason() : reason() + "\n" + network_text::in_chinese(last_error_));
        if (!ticket) {
            window_closed_ = true;
            state_ = State::gave_up;
            return std::nullopt;
        }
        try {
            Session session;
            session.ticket = *ticket;
            session.link = ro::net::connect_map(session.ticket, lengths_);
            remember_pincode(session.ticket.pincode); // review client#37: as the background branch
            state_ = State::entering;
            std::cerr << "reconnect: entered again from the login screen as \"" << session.ticket.character.name
                      << "\"\n";
            return session;
        } catch (const std::exception& error) {
            last_error_ = error.what();
            state_ = State::waiting; // the login screen again, with the error
            return std::nullopt;
        }
    }
    if (state_ == State::waiting && Clock::now() >= next_) {
        state_ = State::trying;
        ++tries_;
        // A fresh flag per try: one handed to an earlier map link stays unset.
        cancel_ = std::make_shared<std::atomic<bool>>(false);
        auto account = account_;
        account.cancel = cancel_;
        pending_ = std::async(std::launch::async, [account = std::move(account), &lengths = lengths_, trace = trace_]() {
            const ro::net::Log log = [](const std::string& line) { std::cerr << line << '\n'; };
            Session session;
            session.ticket = ro::net::select_character(account, lengths, log, trace ? log : ro::net::Log{});
            session.link = ro::net::connect_map(session.ticket, lengths, account.cancel);
            return session;
        });
        return std::nullopt;
    }
    if (state_ != State::trying || !pending_.valid() ||
        pending_.wait_for(std::chrono::seconds(0)) != std::future_status::ready) {
        return std::nullopt;
    }
    try {
        auto session = pending_.get();
        remember_pincode(session.ticket.pincode);
        state_ = State::entering; // settled() once the map lets us in
        std::cerr << "reconnect: logged in again on try " << tries_ << '\n';
        return session;
    } catch (const std::exception& error) {
        last_error_ = error.what();
        std::cerr << "reconnect: try " << tries_ << " failed: " << last_error_ << '\n';
        if (endless_ && final_refusal(error)) {
            refused_ = true;
            state_ = State::gave_up;
            std::cerr << "reconnect: not retrying, the server refuses the account\n";
            return std::nullopt;
        }
        schedule();
        return std::nullopt;
    }
}

std::string ask_pincode_on_console(const std::string& what) {
    std::cerr << "char server: " << what << ". PIN (4 digits, empty to give up): " << std::flush;
    std::string line;
    if (!std::getline(std::cin, line)) return {};
    while (!line.empty() && (line.back() == '\r' || line.back() == ' ')) line.pop_back();
    return line;
}

std::string Reconnect::reason() const { return network_text::in_chinese(reason_); }

std::string Reconnect::progress() const {
    const auto nth = [&](int n) { return "第 " + std::to_string(n) + (endless_ ? "" : "/" + std::to_string(max_tries)) + " 次"; };
    switch (state_) {
    case State::idle:
    case State::entering: return {};
    case State::trying: return nth(tries_) + "重新登入中…";
    case State::waiting: {
        const auto left = std::chrono::duration_cast<std::chrono::seconds>(next_ - Clock::now()).count();
        auto line = std::to_string(std::max<long long>(0, left) + 1) + " 秒後" + nth(tries_ + 1) + "重試";
        if (!last_error_.empty()) line += "（上次：" + network_text::in_chinese(last_error_) + "）";
        return line;
    }
    case State::gave_up:
        if (refused_) return "伺服器拒絕登入，不再自動重試（" + network_text::in_chinese(last_error_) + "）；按 F12 重試";
        return last_error_.empty() ? "不再自動重試；按 F12 重試，Esc 結束"
                                   : "重試 " + std::to_string(tries_) + " 次都失敗（" + network_text::in_chinese(last_error_) + "）；按 F12 重試";
    }
    return {};
}
