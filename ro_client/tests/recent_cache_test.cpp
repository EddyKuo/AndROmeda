// render/recent_cache.hpp and render/image_key.hpp: which pictures are kept, and what tells them apart.
#include "render/image_key.hpp"
#include "render/recent_cache.hpp"

#include <algorithm>
#include <chrono>
#include <iostream>
#include <iterator>
#include <set>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) std::cerr << "FAILED: " << what << '\n', ++failures;
}
} // namespace

int main() {
    RecentCache<std::string, int> cache;
    std::vector<int> dropped;
    const auto drop = [&](int& value) { dropped.push_back(value); };
    auto& first = cache.add("a", 1, 10);
    cache.add("b", 2, 10);
    cache.add("c", 3, 10);
    check(cache.size() == 3 && cache.weight() == 30, "three kept");
    check(cache.find("a") == &first && !cache.find("x"), "found where it was put");
    cache.trim(30, drop);
    check(dropped.empty(), "nothing goes while there is room");
    cache.trim(20, drop);
    check(dropped == std::vector{2} && cache.find("a") && !cache.find("b"), "the one not used for longest goes first");
    cache.add("big", 4, 100);
    cache.trim(50, drop);
    check(cache.size() == 0 && cache.weight() == 0 && dropped.size() == 4, "one that is too big alone goes as well");
    cache.add("d", 5, 1);
    cache.clear(drop);
    check(dropped.back() == 5 && cache.size() == 0 && !cache.find("d"), "clear hands over what is left");

    std::set<std::uint64_t> sums;
    int pictures = 0;
    for (const std::size_t size : {0, 4, 31, 32, 36, 4096, 40000}) {
        std::vector<unsigned char> pixels(size);
        sums.insert(image_sum(pixels.data(), size)), ++pictures;
        for (std::size_t i = 0; i < size; ++i) { // one byte different, everywhere
            for (const unsigned char value : {1, 255}) {
                pixels[i] = value;
                sums.insert(image_sum(pixels.data(), size)), ++pictures;
            }
            pixels[i] = 0;
        }
    }
    check(int(sums.size()) == pictures, "every changed pixel changes the sum");
    std::vector<unsigned char> swapped(64);
    swapped.resize(256);
    swapped[0] = 7;
    const auto before = image_sum(swapped.data(), 256);
    for (const int to : {8, 32, 64, 192}) {
        std::swap(swapped[0], swapped[to]);
        check(before != image_sum(swapped.data(), 256), "the order counts");
        std::swap(swapped[0], swapped[to]);
    }

    std::uint64_t quick[8]{1, 2, 3, 4, 5, 6, 7, 8}, plain[8]{1, 2, 3, 4, 5, 6, 7, 8};
    unsigned char noise[256];
    for (int i = 0; i < 256; ++i) noise[i] = static_cast<unsigned char>(i * 167 + 13);
    image_key_detail::stripes(quick, noise, 4);
    for (int i = 0; i < 4; ++i) image_key_detail::stripe_plain(plain, noise + i * 64);
    check(std::equal(std::begin(quick), std::end(quick), std::begin(plain)), "both ways of adding agree");

    const std::vector<unsigned char> window(560 * 600 * 4, 200); // a window at the interface scale 200 %
    const auto began = std::chrono::steady_clock::now();
    std::uint64_t all = 0;
    for (int i = 0; i < 100; ++i) all += image_sum(window.data(), window.size() - std::size_t(i % 2));
    std::cout << "image_sum: " << std::chrono::duration<double, std::micro>(std::chrono::steady_clock::now() - began).count() / 100
              << " us for " << window.size() / 1024 << " KiB (" << (all & 1) << ")\n";
    if (!failures) std::cout << "recent_cache_test: all passed\n";
    return failures ? 1 : 0;
}
