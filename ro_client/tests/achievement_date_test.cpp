// windows/achievement_date.hpp: the achievement window's completion date.
#include "windows/achievement_date.hpp"

#include <cstdlib>
#include <ctime>
#include <iostream>
#include <string>

namespace {

int failures = 0;

void check(bool ok, const std::string& what) {
    if (!ok) {
        ++failures;
        std::cerr << "FAIL " << what << '\n';
    }
}

} // namespace

int main() {
    using namespace achievement_date;
    // 2026-12-12: the epoch a server sent for an achievement done that day
    // (2026-12-11 18:52:32 UTC, 2026-12-12 02:52:32 in Taipei).
    constexpr std::uint32_t done = 1797015152;
    check(format(done, 0) == "2026/12/11", "UTC date " + format(done, 0));
    check(format(done, 8 * 3600) == "2026/12/12", "UTC+8 date " + format(done, 8 * 3600));
    check(format(done, -10 * 3600) == "2026/12/11", "UTC-10 date " + format(done, -10 * 3600));
    check(local(done).starts_with("2026/12/1"), "local date " + local(done));
    {
        // The C library's own local date agrees.
        const std::time_t t = std::time_t(done);
        std::tm tm{};
#if defined(_WIN32)
        localtime_s(&tm, &t);
#else
        localtime_r(&t, &tm);
#endif
        char buffer[32];
        std::strftime(buffer, sizeof buffer, "%Y/%m/%d", &tm);
        check(local(done) == buffer, std::string("strftime ") + buffer + " vs " + local(done));
    }
    // Edges: 0 is "not completed", the epoch's first day, a leap day, the
    // last second of a year.
    check(format(0, 0).empty(), "0 is empty");
    check(format(1, 0) == "1970/01/01", "epoch day");
    check(format(951782400, 0) == "2000/02/29", "leap day 2000 " + format(951782400, 0));
    check(format(1798761599, 0) == "2026/12/31", "end of 2026 " + format(1798761599, 0));
    check(format(1798761600, 0) == "2027/01/01", "start of 2027 " + format(1798761600, 0));
    check(format(4294967295u, 0) == "2106/02/07", "uint32 max " + format(4294967295u, 0));
    // A day boundary shifted by the offset.
    check(format(1798761599, 3600) == "2027/01/01", "UTC+1 crosses the year");
    if (failures) return EXIT_FAILURE;
    std::cout << "achievement_date_test: all passed\n";
    return EXIT_SUCCESS;
}
