#pragma once

#include <cstdint>
#include <deque>
#include <future>
#include <memory>
#include <mutex>
#include <string>

// What the login screen's worker thread (connecting, entering the char
// server) and the screen share (login_screen.cpp): the last log lines and a
// PIN the worker waits for.
namespace login_channel {

// A PIN the worker thread waits for.
struct PinRequest {
    std::string what;
    std::uint16_t state = 0;
    std::uint32_t seed = 0;
    std::promise<std::string> answer;
    bool shown = false;
};

struct Channel {
    std::mutex mutex;
    std::deque<std::string> lines; // the last few log lines
    std::shared_ptr<PinRequest> request;
    // review client#19: set when the window closed. A request the worker
    // makes after that would wait for an answer nobody gives while the
    // screen waits for the worker, so it gets "" at once instead.
    bool cancelled = false;

    // Worker side: posts the request and waits for the screen's answer
    // ("" when the window was closed).
    std::string ask(const std::string& what, std::uint16_t state, std::uint32_t seed) {
        auto request = std::make_shared<PinRequest>();
        request->what = what;
        request->state = state;
        request->seed = seed;
        auto answer = request->answer.get_future();
        {
            std::lock_guard lock(mutex);
            if (cancelled) return {};
            this->request = request;
        }
        return answer.get();
    }
    // Screen side, when the window closed: no more requests, and the one
    // not shown yet is answered with "".
    void cancel() {
        std::lock_guard lock(mutex);
        cancelled = true;
        if (request && !request->shown) {
            request->answer.set_value({});
            request.reset();
        }
    }
};

} // namespace login_channel
