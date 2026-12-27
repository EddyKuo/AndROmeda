// app/frame_pace.hpp: how often the game goes on and is drawn while it is played, beside other windows and hidden.
#include "app/frame_pace.hpp"

#include <cstdlib>
#include <iostream>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) std::cerr << "FAILED: " << what << '\n', ++failures;
}

struct Counted {
    int passes = 0, pictures = 0;
};
// One second of the loop with passes that take no time and pictures that take `cost`.
Counted run(frame_pace::Rates rates, std::uint64_t cost) {
    frame_pace::Beat pass, picture;
    Counted counted;
    std::uint64_t now = 5'000'000'000ull;
    const auto end = now + 1'000'000'000ull;
    while (now < end && counted.passes < 100000) {
        ++counted.passes;
        if (rates.pictures == rates.passes || picture.due(now, rates.pictures)) ++counted.pictures, now += cost;
        const auto wait = pass.wait(now, rates.passes);
        now += wait ? wait : 1000;
        (void)pass.due(now, rates.passes);
    }
    return counted;
}
bool near(int value, int wanted) { return std::abs(value - wanted) <= 2; }
} // namespace

int main() {
    using namespace frame_pace;
    check(rates(View::played, -1, 60) == Rates{0, 0}, "played: the screen's refresh");
    check(rates(View::played, 90, 60) == Rates{90, 90}, "played: the player's own limit");
    check(rates(View::beside, -1, 60) == Rates{60, 60}, "beside: the background limit");
    check(rates(View::beside, 30, 60) == Rates{30, 30}, "beside: a lower own limit stays");
    check(rates(View::hidden, -1, 60) == Rates{60, 20}, "hidden: the game goes on, few pictures");
    check(rates(View::hidden, 120, 20) == Rates{60, 20}, "hidden: a high limit does not count");
    check(rates(View::hidden, 30, 60) == Rates{30, 20}, "hidden: a lower own limit stays");
    check(rates(View::hidden, -1, 0) == Rates{0, 0} && rates(View::beside, 120, 0) == Rates{120, 120}, "0 switches it off");

    const auto hidden = run(rates(View::hidden, -1, 60), 2'000'000);
    check(near(hidden.passes, 60) && near(hidden.pictures, 20), "a hidden second: 60 passes, 20 pictures");
    const auto slow = run(rates(View::hidden, -1, 60), 30'000'000);
    check(slow.pictures >= 18 && slow.passes >= 35, "slow pictures hold up only themselves");
    const auto beside = run(rates(View::beside, -1, 60), 3'000'000);
    check(near(beside.passes, 60) && beside.pictures == beside.passes, "beside: every pass has its picture");

    Beat late;
    (void)late.due(1'000'000'000ull, 20);
    int caught_up = 0;
    for (std::uint64_t at = 9'000'000'000ull; at < 9'045'000'000ull; at += 1'000'000) caught_up += late.due(at, 20);
    check(caught_up <= 2, "after a stall of 8 s it makes up for one, not for 160");

    SyncWatch watch;
    std::uint64_t now = 1'000'000'000ull;
    for (int i = 0; i < 400; ++i) watch.swapped(now += 1'000'000'000ull / 120, 120);
    check(!watch.broken(), "120 a second on a 120 Hz screen: the swap waits");
    for (int i = 0; i < 1500; ++i) watch.swapped(now += 1'000'000'000ull / 700, 120);
    check(watch.broken(), "700 a second: it does not");
    watch.restart();
    check(!watch.broken(), "asked anew after a change of the settings");
    for (int i = 0; i < 3000; ++i) watch.swapped(now += 1'000'000'000ull / 700, 0);
    check(!watch.broken(), "nothing to compare with while the refresh rate is not known");

    const std::vector<Rect> one{{0, 0, 1000, 800}}, two{{0, 0, 1000, 800}, {1000, 0, 2000, 800}};
    const Rect window{100, 100, 900, 700};
    check(!covered(window, one, {}), "nothing above");
    check(covered(window, one, {{0, 0, 1000, 800}}), "one maximised window above");
    check(!covered(window, one, {{0, 0, 899, 800}}), "one column shows");
    check(covered(window, one, {{0, 0, 500, 800}, {500, 0, 1000, 800}}), "two halves side by side");
    check(!covered(window, one, {{0, 0, 500, 800}, {501, 0, 1000, 800}}), "a gap between them");
    check(!covered(window, one, {{200, 200, 800, 600}}), "a smaller one in the middle");
    check(!covered({900, 100, 1100, 700}, two, {{0, 0, 1000, 800}}), "the half on the other screen shows");
    check(covered({900, 100, 1100, 700}, one, {{0, 0, 1000, 800}}), "what is off the screens does not count");
    check(covered({-500, -500, -100, -100}, one, {}), "wholly off the screens");
    if (!failures) std::cout << "frame_pace_test: all passed\n";
    return failures ? 1 : 0;
}
