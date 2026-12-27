#pragma once

#include <algorithm>
#include <cstdint>
#include <vector>

// How often the game goes on and how often it is drawn (tests/frame_pace_test.cpp).
//
// A pass is one turn of the main loop: network, plugins, input, walking. A
// picture is the drawing of one, by far the dearer part: at 3840 x 2160 with
// depth of field it keeps the graphics card busy for most of the time. Nobody
// sees the picture of a window that lies behind others, so there only the
// passes go on; ro_agent plays through them.
//
// The drawing also takes the effects, sounds and unit changes that the packets
// left (ClientApp::render_effects), so it never stops altogether.
namespace frame_pace {

enum class View {
    played, // has the keyboard, or an automatic run that counts its frames
    beside, // on the screen, another window has the keyboard
    hidden, // minimised, behind other windows, or the screen is locked
};

inline constexpr int hidden_passes = 60;   // the most a hidden window's game needs
inline constexpr int hidden_pictures = 20; // so what waits for the drawing waits 50 ms at most

struct Rates {
    int passes = 0, pictures = 0; // a second; 0: as the screen's refresh has it
    bool operator==(const Rates&) const = default;
};

// limit: Graphics.fpslimit, -1 for the screen's refresh. background:
// Graphics.backgroundfps, the most pictures while another window has the
// keyboard; 0 leaves such a window as if it were played.
[[nodiscard]] inline Rates rates(View view, int limit, int background) {
    const int own = std::max(limit, 0);
    if (view == View::played || background <= 0) return {own, own};
    const auto at_most = [&](int hz) { return own ? std::min(own, hz) : hz; };
    if (view == View::beside) return {at_most(background), at_most(background)};
    return {at_most(hidden_passes), std::min(at_most(background), hidden_pictures)};
}

// One thing that is due so many times a second.
class Beat {
public:
    // Due now? Then the next one is counted from here on.
    [[nodiscard]] bool due(std::uint64_t now_ns, int hz) {
        if (hz <= 0) return next_ = 0, true;
        const std::uint64_t period = 1'000'000'000ull / std::uint64_t(hz);
        // Half a millisecond early is on time: waiting for the next pass would be far too late.
        if (next_ > now_ns + 500'000 && next_ - now_ns <= period) return false;
        // Kept to the beat, unless it fell behind by more than one.
        next_ = std::max(next_, now_ns > period ? now_ns - period : 0) + period;
        return true;
    }
    // Nanoseconds to wait until the next one; 0: go on at once.
    [[nodiscard]] std::uint64_t wait(std::uint64_t now_ns, int hz) const {
        if (hz <= 0) return 0;
        const std::uint64_t period = 1'000'000'000ull / std::uint64_t(hz);
        return next_ > now_ns && next_ - now_ns <= period ? next_ - now_ns : 0;
    }

private:
    std::uint64_t next_ = 0;
};

// The buffer swap is to wait for the screen. Some drivers and settings do not
// let it, and then the loop runs as fast as the machine can. Counts the
// pictures of a second against the screen's refresh rate.
class SyncWatch {
public:
    void restart() { *this = {}; }
    // After every swap that should have waited.
    void swapped(std::uint64_t now_ns, float refresh) {
        if (!since_ || now_ns - since_ > 2'000'000'000ull) return since_ = now_ns, count_ = 0, void();
        ++count_;
        if (now_ns - since_ < 1'000'000'000ull) return;
        const double a_second = count_ * 1e9 / double(now_ns - since_);
        if (refresh > 0 && a_second > refresh * 1.25) broken_ = true;
        since_ = now_ns, count_ = 0;
    }
    [[nodiscard]] bool broken() const { return broken_; }

private:
    std::uint64_t since_ = 0;
    int count_ = 0;
    bool broken_ = false;
};

struct Rect {
    int left = 0, top = 0, right = 0, bottom = 0;
};

// Nothing of `window` shows: every part of it on one of the screens lies under
// one of the windows above it.
[[nodiscard]] inline bool covered(const Rect& window, const std::vector<Rect>& screens, const std::vector<Rect>& above) {
    const auto overlap = [](const Rect& a, const Rect& b) {
        return Rect{std::max(a.left, b.left), std::max(a.top, b.top), std::min(a.right, b.right), std::min(a.bottom, b.bottom)};
    };
    const auto empty = [](const Rect& r) { return r.left >= r.right || r.top >= r.bottom; };
    std::vector<Rect> showing, left;
    for (const auto& screen : screens)
        if (const auto part = overlap(window, screen); !empty(part)) showing.push_back(part);
    for (const auto& cover : above) {
        left.clear();
        for (const auto& part : showing) {
            const auto hit = overlap(part, cover);
            if (empty(hit)) {
                left.push_back(part);
                continue;
            }
            for (const Rect& rest : {Rect{part.left, part.top, part.right, hit.top}, Rect{part.left, hit.bottom, part.right, part.bottom},
                                     Rect{part.left, hit.top, hit.left, hit.bottom}, Rect{hit.right, hit.top, part.right, hit.bottom}})
                if (!empty(rest)) left.push_back(rest);
        }
        showing.swap(left);
    }
    return showing.empty();
}

} // namespace frame_pace
