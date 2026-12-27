// render/background_reader.hpp: a map left before its city is read must not keep the city in memory, nor wait for it.
#include "render/background_reader.hpp"

#include <atomic>
#include <chrono>
#include <iostream>
#include <stdexcept>

namespace {

int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) std::cerr << "FAILED: " << what << '\n', ++failures;
}

std::atomic<int> alive = 0;
std::atomic<std::thread::id> freed_on;
struct City {
    int number;
    bool counts = true;
    explicit City(int n) : number(n) { ++alive; }
    City(City&& other) noexcept : number(other.number) { other.counts = false; }
    City& operator=(City&& other) noexcept {
        gone();
        number = other.number, counts = std::exchange(other.counts, false);
        return *this;
    }
    ~City() { gone(); }
    void gone() {
        if (counts) --alive, freed_on = std::this_thread::get_id();
        counts = false;
    }
};
using Reader = BackgroundReader<City>;

bool soon(const std::function<bool()>& what) {
    for (int i = 0; i < 2000 && !what(); ++i) std::this_thread::sleep_for(std::chrono::milliseconds(1));
    return what();
}

struct Gate { // holds a reading where the test wants it
    std::atomic<bool> reached = false, open = false;
    void pass() {
        reached = true;
        while (!open) std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
};

} // namespace

int main() {
    {
        Reader reader;
        const auto ticket = reader.start("a", [](const auto&) { return City(1); });
        check(soon([&] { return reader.ready(ticket); }), "a reading ends");
        auto city = reader.take(ticket);
        check(city.number == 1 && alive == 1, "the city that was read");
        reader.dispose(std::move(city));
        check(soon([] { return alive == 0; }) && freed_on.load() != std::this_thread::get_id(), "freed on the other thread");
    }
    {
        Reader reader;
        Gate gate;
        std::atomic<int> read = 0;
        auto left = reader.start("a", [&](const Reader::Wanted& wanted) -> std::optional<City> {
            gate.pass();
            if (!wanted()) return std::nullopt;
            ++read;
            return City(1);
        });
        auto never = reader.start("b", [&](const auto&) { return ++read, City(2); });
        const auto next = reader.start("c", [&](const auto&) { return City(3); });
        check(soon([&] { return gate.reached.load(); }), "the first is being read");
        reader.leave(std::move(left)); // returns although the reading is held
        reader.leave(std::move(never));
        gate.open = true;
        check(soon([&] { return reader.ready(next); }), "the next map's city comes");
        check(read == 0 && alive == 1, "given up, and the one in between never begun");
        check(reader.take(next).number == 3, "the right one");
    }
    {
        Reader reader;
        Gate gate;
        auto ticket = reader.start("a", [&](const auto&) {
            City city(1);
            gate.pass(); // too late to give up
            return city;
        });
        check(soon([&] { return gate.reached.load(); }), "being read");
        reader.leave(std::move(ticket));
        gate.open = true;
        check(soon([] { return alive == 0; }) && freed_on.load() != std::this_thread::get_id(), "a city nobody wants is freed at once, elsewhere");
    }
    {
        Reader reader;
        Gate gate;
        std::atomic<int> read = 0;
        auto ticket = reader.start("a", [&](const Reader::Wanted& wanted) -> std::optional<City> {
            ++read;
            gate.pass();
            if (!wanted()) return std::nullopt;
            return City(1);
        });
        check(soon([&] { return gate.reached.load(); }), "being read");
        reader.leave(std::move(ticket));
        const auto again = reader.start("a", [&](const auto&) { return ++read, City(9); });
        gate.open = true;
        check(soon([&] { return reader.ready(again); }) && reader.take(again).number == 1 && read == 1, "back on the map: the same reading");
    }
    {
        Reader reader;
        auto done = reader.start("a", [](const auto&) { return City(1); });
        check(soon([&] { return reader.ready(done); }) && alive == 1, "ready but never drawn");
        reader.leave(std::move(done));
        check(soon([] { return alive == 0; }), "left when ready: freed");
        const auto broken = reader.start("b", [](const auto&) -> std::optional<City> { throw std::runtime_error("not in the archive"); });
        check(soon([&] { return reader.ready(broken); }), "a broken file ends too");
        bool thrown = false;
        try {
            (void)reader.take(broken);
        } catch (const std::runtime_error&) {
            thrown = true;
        }
        check(thrown, "its reason is thrown");
        auto unread = reader.start("c", [](const Reader::Wanted& wanted) -> std::optional<City> {
            while (wanted()) std::this_thread::sleep_for(std::chrono::milliseconds(1));
            return std::nullopt;
        });
    } // the end of the program does not wait for one still wanted
    check(alive == 0, "nothing kept");
    if (!failures) std::cout << "background_reader_test: all passed\n";
    return failures ? 1 : 0;
}
