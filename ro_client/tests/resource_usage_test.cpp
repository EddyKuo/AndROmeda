// The parts of --resource-log that need no window: which OpenGL names a look
// at them finds, the bytes of a picture, and what the system says of this process.
#include "app/process_usage.hpp"
#include "render/gl_census.hpp"

#include <cstdio>
#include <set>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) std::printf("FAILED: %s\n", what), ++failures;
}

std::vector<unsigned> found(const std::set<unsigned>& live, unsigned known, unsigned gap, unsigned* highest = nullptr) {
    std::vector<unsigned> out;
    const auto last = gl_census::each_name([&](unsigned name) { return live.contains(name); },
                                           [&](unsigned name) { out.push_back(name); }, known, gap);
    if (highest) *highest = last;
    return out;
}
} // namespace

int main() {
    unsigned highest = 9;
    check(found({}, 0, 10, &highest).empty() && highest == 0, "nothing alive: nothing found, and it ends");
    check(found({1, 2, 5, 14}, 0, 10, &highest) == std::vector<unsigned>{1, 2, 5, 14} && highest == 14, "small holes are walked over");
    check(found({1, 40}, 0, 10) == std::vector<unsigned>{1}, "a hole larger than the gap ends the look");
    check(found({1, 40}, 38, 10) == std::vector<unsigned>{1, 40}, "but not below the highest name known before");
    check(found({60}, 50, 10) == std::vector<unsigned>{60}, "the last name inside the gap counts");
    check(gl_census::level_bytes(256, 128, 1, 32) == 131072 && gl_census::level_bytes(3, 1, 1, 24) == 9, "bytes of a level");

#ifdef _WIN32
    const auto before = client::process_usage();
    check(before.private_bytes > 0 && before.working_set > 0 && before.handles > 0 && before.threads > 0, "this process has memory, handles, threads");
    std::vector<char> block(64u << 20, 1);
    const auto after = client::process_usage();
    check(after.private_bytes >= before.private_bytes + (60u << 20), "a block of 64 MiB is seen");
    check(block[12345] == 1, "the block is used");
#endif
    if (!failures) std::puts("resource_usage: all passed");
    return failures != 0;
}
