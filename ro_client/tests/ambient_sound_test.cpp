// RSW ambient sounds (ro_client/src/audio/ambient_sound.hpp): which sources
// are heard, how loud, when they repeat, and a map change. The numbers follow
// rustnarok-client src/ambient.rs's tests (the bell of prt_church).
#include "audio/ambient_sound.hpp"

#include <cmath>
#include <iostream>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}
bool near(float got, float want) { return std::abs(got - want) < 1e-5f; }

// A 1000 x 1000 world-unit map (half 500): the bell's box is 50 x 40 around
// (500, 600), range 70, half volume, every 6 s.
ro::SceneSound bell() { return {"bell", "bell.wav", {0, -40, 100}, 0.5f, 50, 40, 70, 6.0f}; }
} // namespace

int main() {
    using A = AmbientSounds;
    // The nearest point of the box: the listener inside it, the edge beside
    // it, the corner past it.
    {
        const std::array<float, 2> center{500, 600}, size{50, 40};
        check(A::nearest(center, size, {510, 590}) == std::array<float, 2>{510, 590}, "inside: itself");
        check(A::nearest(center, size, {400, 610}) == std::array<float, 2>{475, 610}, "beside: the edge");
        check(A::nearest(center, size, {600, 700}) == std::array<float, 2>{525, 620}, "past a corner: the corner");
    }
    // Loudness: range 70 is full within 11 units, 11 / d beyond, 0 from 70.
    {
        check(A::loudness(0, 70) == 1 && A::loudness(11, 70) == 1, "full within a sixth");
        check(near(A::loudness(22, 70), 0.5f) && near(A::loudness(55, 70), 0.2f), "fades as 11 / d");
        check(near(A::loudness(69, 70), 11.0f / 69), "just inside the range");
        check(A::loudness(70, 70) == 0 && A::loudness(100, 70) == 0, "silent from the range on");
    }
    // Placement: centre + half the map; no cycle (RSW before 2.0) is 4 s.
    ro::Scene scene;
    scene.sounds = {bell(), bell()};
    scene.sounds[1].width = 0; // no width: never played
    {
        const auto placed = A::place(scene, 500, 500);
        check(placed.size() == 2 && placed[0].center == std::array<float, 2>{500, 600}, "placed from the centre");
        check(placed[0].size == std::array<float, 2>{50, 40} && placed[0].cycle_ms == 6000, "box and cycle");
        auto old = scene;
        old.sounds[0].cycle.reset();
        check(A::place(old, 500, 500)[0].cycle_ms == 4000, "no cycle: 4 s");
    }
    // In range: the first play at once, 20 units south of the box: 11 / 20
    // of the half volume; then once a cycle (strictly after 6 s).
    AmbientSounds ambient;
    const double start = 1000;
    const std::array<float, 2> close{500, 560};
    {
        const auto first = ambient.update(scene, "prt_church", 500, 500, close, start);
        check(first.reset && first.stop.empty(), "first update is a reset with nothing to stop");
        check(first.plays.size() == 1 && first.plays[0].index == 0 && first.plays[0].file == "bell.wav",
              "only the source with a width plays");
        check(first.plays.size() == 1 && near(first.plays[0].distance, 20) &&
                  near(first.plays[0].volume, 0.5f * 11 / 20),
              "volume by distance");
        check(ambient.update(scene, "prt_church", 500, 500, close, start + 3000).plays.empty(), "mid-cycle: nothing");
        check(ambient.update(scene, "prt_church", 500, 500, close, start + 6000).plays.empty(), "the cycle's edge: nothing");
        const auto again = ambient.update(scene, "prt_church", 500, 500, close, start + 6001);
        check(!again.reset && again.plays.size() == 1, "after the cycle: again");
    }
    // Out of range: 150 units off (past range + 75) nothing, and its timer waits.
    {
        check(ambient.update(scene, "prt_church", 500, 500, {500, 430}, start + 20000).plays.empty(), "far: nothing");
        // Exactly range + 75 (145 units south of the box) still keeps time.
        const auto edge = ambient.update(scene, "prt_church", 500, 500, {500, 580 - 145}, start + 20000);
        check(edge.plays.size() == 1 && edge.plays[0].volume == 0, "range + 75: a silent play");
        // Between range and range + 75: silent, restarting the cycle.
        const auto silent = ambient.update(scene, "prt_church", 500, 500, {500, 500}, start + 30000);
        check(silent.plays.size() == 1 && silent.plays[0].volume == 0, "past range: volume 0");
        check(ambient.update(scene, "prt_church", 500, 500, close, start + 33000).plays.empty(),
              "a silent play restarted the cycle");
        // Inside the box: full volume.
        const auto inside = ambient.update(scene, "prt_church", 500, 500, {505, 605}, start + 40000);
        check(inside.plays.size() == 1 && near(inside.plays[0].volume, 0.5f) && inside.plays[0].distance == 0,
              "inside the box: full");
    }
    // A map change: the old sources go, what they started is to stop, and
    // the new map's sources start at once.
    {
        ro::Scene other;
        other.sounds = {{"fall", "water.wav", {0, 0, 0}, 1.0f, 20, 20, 100, 2.0f}};
        const auto changed = ambient.update(other, "prt_fild08", 500, 500, {500, 500}, start + 41000);
        check(changed.reset && changed.stop == std::vector<std::string>{"bell.wav"}, "stop the old map's files");
        check(ambient.sources().size() == 1 && changed.plays.size() == 1 && changed.plays[0].file == "water.wav",
              "new map plays at once");
        check(near(changed.plays[0].volume, 1), "new map's volume");
        // The same scene under a new name (another map with the same RSW) starts over too.
        const auto renamed = ambient.update(other, "prt_fild09", 500, 500, {500, 500}, start + 41100);
        check(renamed.reset && renamed.plays.size() == 1, "a new name starts over");
        // An empty map stops everything and plays nothing.
        const ro::Scene empty;
        const auto none = ambient.update(empty, "none", 500, 500, {500, 500}, start + 42000);
        check(none.reset && none.plays.empty() && ambient.sources().empty() &&
                  none.stop == std::vector<std::string>{"water.wav"},
              "empty map");
    }
    if (failures) return 1;
    std::cout << "ambient sound tests passed\n";
    return 0;
}
