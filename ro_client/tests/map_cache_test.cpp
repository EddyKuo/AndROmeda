// world/map_cache.hpp: what is still there after some maps.
#include "world/map_cache.hpp"

#include <iostream>
#include <string>

int main() {
    int failures = 0;
    const auto check = [&](bool ok, const char* what) {
        if (!ok) std::cerr << "FAILED: " << what << '\n', ++failures;
    };
    MapCache<std::string, int> cache;
    cache.add("poring", std::make_shared<int>(1));
    cache.add("missing", nullptr);
    const auto held = cache.add("held", std::make_shared<int>(3));
    check(cache.find("poring") && **cache.find("poring") == 1, "kept");
    check(cache.find("missing") && !*cache.find("missing"), "what is not in the files is not looked for again");
    check(!cache.find("lunatic"), "never asked for");
    cache.next_map(), cache.next_map();
    check(cache.size() == 3, "two maps later all are there");
    check(cache.find("poring") != nullptr, "asked for again on the third map");
    cache.next_map();
    check(cache.size() == 2 && !cache.find("missing"), "three maps without it: gone");
    cache.next_map(), cache.next_map();
    check(!cache.find("poring"), "counted from the last time it was asked for");
    check(cache.find("held") && *cache.find("held") == held, "never while somebody holds it");

    // From map to map for hours, each with ten kinds of its own.
    std::size_t most = 0;
    for (int map = 0; map < 500; ++map) {
        cache.next_map();
        for (int kind = 0; kind < 10; ++kind) cache.add(std::to_string(map * 10 + kind), std::make_shared<int>(kind));
        most = std::max(most, cache.size());
    }
    check(most <= 31, "three maps' worth at the most");
    if (!failures) std::cout << "map_cache_test: all passed\n";
    return failures ? 1 : 0;
}
