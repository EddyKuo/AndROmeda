#pragma once

#include <condition_variable>
#include <deque>
#include <exception>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>
#include <utility>

// Reads big things (a remade city: up to 1 GB) on one thread of its own, one
// after another. A reading nobody waits for any more is given up as soon as
// it asks wanted(), or its result is freed when it ends: always on that thread,
// so leaving a map never waits and never keeps the memory. No OpenGL here
// (tests/background_reader_test.cpp).
template <class T>
class BackgroundReader {
public:
    // Asked between the steps of a reading: false, nobody waits for it.
    using Wanted = std::function<bool()>;
    // Nothing: given up. An exception is thrown again by take().
    using Read = std::function<std::optional<T>(const Wanted& wanted)>;

private:
    struct Job {
        std::string name;
        Read read;
        std::optional<T> result;
        std::exception_ptr error;
        bool left = false, gave_up = false, done = false; // under mutex_
    };

public:
    using Ticket = std::shared_ptr<Job>;

    BackgroundReader() = default;
    BackgroundReader(const BackgroundReader&) = delete;
    BackgroundReader& operator=(const BackgroundReader&) = delete;
    // Gives up what is still to be read and waits for the step it is in.
    ~BackgroundReader() {
        {
            const std::lock_guard lock(mutex_);
            ending_ = true;
        }
        wake_.notify_all();
        if (thread_.joinable()) thread_.join();
    }

    // A reading of the same name that was left but still runs is taken back.
    [[nodiscard]] Ticket start(std::string name, Read read) {
        const std::lock_guard lock(mutex_);
        if (running_ && running_->left && !running_->gave_up && running_->name == name) {
            running_->left = false;
            return running_;
        }
        auto job = std::make_shared<Job>();
        job->name = std::move(name);
        job->read = std::move(read);
        waiting_.push_back(job);
        if (!thread_.joinable()) thread_ = std::thread([this] { work(); });
        wake_.notify_all();
        return job;
    }

    [[nodiscard]] bool ready(const Ticket& ticket) {
        const std::lock_guard lock(mutex_);
        return ticket->done;
    }

    // Only when ready(): the result, or what the reading threw.
    [[nodiscard]] T take(Ticket ticket) {
        const std::lock_guard lock(mutex_);
        if (ticket->error) std::rethrow_exception(ticket->error);
        return std::move(ticket->result.value());
    }

    // Nobody waits for it any more. Returns at once.
    void leave(Ticket ticket) {
        if (!ticket) return;
        const std::lock_guard lock(mutex_);
        ticket->left = true;
        if (ticket->result) garbage_.push_back(std::move(*ticket->result)), ticket->result.reset(), wake_.notify_all();
    }

    // Frees it on the reading thread: a gigabyte takes longer than a frame.
    void dispose(T value) {
        const std::lock_guard lock(mutex_);
        garbage_.push_back(std::move(value));
        if (!thread_.joinable()) thread_ = std::thread([this] { work(); });
        wake_.notify_all();
    }

private:
    void work() {
        std::unique_lock lock(mutex_);
        for (;;) {
            wake_.wait(lock, [&] { return ending_ || !waiting_.empty() || !garbage_.empty(); });
            if (!garbage_.empty()) {
                auto garbage = std::exchange(garbage_, {});
                lock.unlock();
                garbage.clear();
                lock.lock();
            }
            if (ending_) return;
            if (waiting_.empty()) continue;
            auto job = std::move(waiting_.front());
            waiting_.pop_front();
            if (job->left) continue;
            running_ = job;
            lock.unlock();
            std::optional<T> result;
            std::exception_ptr error;
            try {
                result = job->read([&] {
                    const std::lock_guard asking(mutex_);
                    if (job->left || ending_) job->gave_up = true;
                    return !job->gave_up;
                });
            } catch (...) {
                error = std::current_exception();
            }
            lock.lock();
            running_.reset();
            if (!job->left && !job->gave_up) {
                job->result = std::move(result);
                job->error = error;
            }
            job->done = true;
            job->read = {};
            lock.unlock();
            result.reset(); // here if nobody wants it
            job.reset();
            lock.lock();
        }
    }

    std::mutex mutex_;
    std::condition_variable wake_;
    std::deque<Ticket> waiting_;
    std::deque<T> garbage_;
    Ticket running_;
    bool ending_ = false;
    std::thread thread_;
};
