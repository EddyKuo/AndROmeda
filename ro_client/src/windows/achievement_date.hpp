#pragma once

// The date of an achievement's completion in the achievement window.
// ZC_ALL_ACH_LIST / ZC_ACH_UPDATE carry completed_at as a Unix epoch in
// seconds, UTC (rathena clif.cpp clif_achievement_list_all:
// WFIFOL(fd, i * 50 + 67) = achievements[i].completed, "Epoch time"; the
// achievement's `completed` is time(nullptr), achievement.cpp). The
// window shows it as a local date, as roBrowserLegacy
// UI/Components/Achievement/Achievement.js does (new Date(completed_at *
// 1000), getFullYear / getMonth + 1 / getDate).

#include <cstdint>
#include <cstdio>
#include <ctime>
#include <string>

namespace achievement_date {

// Days since 1970-01-01 to a civil date (proleptic Gregorian); Howard
// Hinnant's days_from_civil inverse (public domain algorithm).
struct Civil {
    int year = 1970;
    unsigned month = 1, day = 1;
};
constexpr Civil civil_from_days(std::int64_t z) {
    z += 719468;
    const std::int64_t era = (z >= 0 ? z : z - 146096) / 146097;
    const auto doe = unsigned(z - era * 146097);
    const unsigned yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
    const std::int64_t y = std::int64_t(yoe) + era * 400;
    const unsigned doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    const unsigned mp = (5 * doy + 2) / 153;
    const unsigned d = doy - (153 * mp + 2) / 5 + 1;
    const unsigned m = mp < 10 ? mp + 3 : mp - 9;
    return {int(y + (m <= 2)), m, d};
}

// The date of `seconds` (UTC epoch) at `utc_offset_seconds` from UTC.
constexpr Civil civil(std::uint32_t seconds, std::int64_t utc_offset_seconds) {
    const std::int64_t local = std::int64_t(seconds) + utc_offset_seconds;
    const std::int64_t days = local >= 0 ? local / 86400 : (local - 86399) / 86400;
    return civil_from_days(days);
}

// This machine's offset from UTC at `seconds` (daylight saving included).
inline std::int64_t local_offset(std::uint32_t seconds) {
    const std::time_t t = std::time_t(seconds);
    std::tm local{}, utc{};
#if defined(_WIN32)
    localtime_s(&local, &t);
    gmtime_s(&utc, &t);
#else
    localtime_r(&t, &local);
    gmtime_r(&t, &utc);
#endif
    const auto day_seconds = [](const std::tm& tm) {
        return std::int64_t(tm.tm_hour) * 3600 + tm.tm_min * 60 + tm.tm_sec;
    };
    std::int64_t offset = day_seconds(local) - day_seconds(utc);
    // Different calendar days: the local day is one ahead or behind.
    if (local.tm_year != utc.tm_year ? local.tm_year > utc.tm_year : local.tm_yday > utc.tm_yday) offset += 86400;
    else if (local.tm_year != utc.tm_year ? local.tm_year < utc.tm_year : local.tm_yday < utc.tm_yday) offset -= 86400;
    return offset;
}

// "YYYY/MM/DD", or "" for 0 (not completed).
inline std::string format(std::uint32_t seconds, std::int64_t utc_offset_seconds) {
    if (!seconds) return {};
    const auto c = civil(seconds, utc_offset_seconds);
    char buffer[16];
    std::snprintf(buffer, sizeof buffer, "%04d/%02u/%02u", c.year, c.month, c.day);
    return buffer;
}

inline std::string local(std::uint32_t seconds) { return seconds ? format(seconds, local_offset(seconds)) : std::string(); }

} // namespace achievement_date
