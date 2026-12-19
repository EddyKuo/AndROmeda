// world/renderer_swap.hpp: the renderer swap of world.cpp enter() never
// leaves a null renderer after a failed map load, with the HD pack's
// release-first order too.
#include "world/renderer_swap.hpp"

#include <iostream>
#include <memory>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

struct Fake {
    std::string map;
    bool hd = false;
};

void require(bool condition, const char* message) {
    if (!condition) throw std::logic_error(message);
}

struct Run {
    std::unique_ptr<Fake> current;
    std::unique_ptr<Fake> next;
    std::vector<bool> rebuilds; // with_hd of each rebuild_old call
    std::string error;          // what build() threw, empty when nothing
};

// `fail_new`: build_new throws. `fail_rebuild`: how many rebuild_old calls
// throw before one succeeds (2: both).
Run swap(bool release_first, bool fail_new, int fail_rebuild) {
    Run run;
    run.current = std::make_unique<Fake>(Fake{"old", true});
    try {
        run.next = renderer_swap::build(
            run.current, release_first,
            [&] {
                // The old renderer is already gone when release_first.
                require(release_first == !run.current, "released before the new one is built");
                if (fail_new) throw std::runtime_error("new map failed");
                return std::make_unique<Fake>(Fake{"new", true});
            },
            [&](bool with_hd) {
                run.rebuilds.push_back(with_hd);
                if (int(run.rebuilds.size()) <= fail_rebuild) throw std::runtime_error("rebuild failed");
                return std::make_unique<Fake>(Fake{"old", with_hd});
            });
    } catch (const std::runtime_error& error) {
        run.error = error.what();
    }
    return run;
}

void run_all() {
    // Success: the new one is returned; current is untouched or released.
    for (const bool release_first : {false, true}) {
        const auto run = swap(release_first, false, 0);
        require(run.error.empty() && run.next && run.next->map == "new", "new renderer returned");
        require(run.rebuilds.empty(), "no rebuild on success");
        require(release_first ? !run.current : run.current && run.current->map == "old", "current per order");
    }
    // Without release_first a failure leaves the old renderer as it was.
    {
        const auto run = swap(false, true, 0);
        require(run.error == "new map failed" && run.current && run.current->map == "old" && run.current->hd,
                "old kept, error passed on");
        require(run.rebuilds.empty(), "nothing rebuilt when nothing was freed");
    }
    // release_first, the new map fails: the old map is rebuilt with the HD layer.
    {
        const auto run = swap(true, true, 0);
        require(run.error == "new map failed", "the new map's error is reported");
        require(run.current && run.current->map == "old" && run.current->hd, "old rebuilt with HD");
        require(run.rebuilds == std::vector<bool>{true}, "one rebuild");
    }
    // ... and that rebuild fails too: rebuilt without the HD layer, never null.
    {
        const auto run = swap(true, true, 1);
        require(run.error == "new map failed", "still the new map's error");
        require(run.current && run.current->map == "old" && !run.current->hd, "old rebuilt without HD");
        require(run.rebuilds == std::vector<bool>{true, false}, "HD first, then without");
    }
    // Both rebuilds fail: the error still goes out (the caller ends or drops the session).
    {
        const auto run = swap(true, true, 2);
        require(run.error == "new map failed" && !run.current && run.rebuilds.size() == 2, "both tried");
    }
}

} // namespace

int main() {
    try {
        run_all();
    } catch (const std::exception& error) {
        std::cerr << "renderer_swap_test: " << error.what() << '\n';
        return 1;
    }
    std::cout << "renderer_swap checks passed\n";
    return 0;
}
