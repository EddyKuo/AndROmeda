#include "weather/city_sky.hpp"

#include "weather/weather.hpp"

#include <algorithm>
#include <array>
#include <cstdio>
#include <ctime>
#include <sstream>
#include <utility>

using ro_city::WeatherKind;

namespace {

constexpr std::array<const char*, 5> chinese{"晴", "多雲", "雨", "雪", "霧"};
constexpr const char* usage = "用法：/sky on 開｜off 關｜auto 一天 30 分鐘｜fast 一天 1 分鐘｜real 照電腦時間｜18:30 固定時刻｜"
                              "clear 晴｜cloudy 多雲｜rain 雨｜snow 雪｜fog 霧";
constexpr double fast = 30; // a whole day in a minute

bool falls(WeatherKind kind) { return kind == WeatherKind::rain || kind == WeatherKind::snow; }
// The names and EffectTable IDs of Weather::start.
const char* effect_name(WeatherKind kind) { return kind == WeatherKind::rain ? "Rain" : "Snow"; }
int effect_of(WeatherKind kind) { return kind == WeatherKind::rain ? 161 : 162; }

float hour_of_the_computer(double unix_seconds) {
    const auto seconds = std::time_t(unix_seconds);
    std::tm local{};
#ifdef _WIN32
    localtime_s(&local, &seconds);
#else
    localtime_r(&seconds, &local);
#endif
    return float(local.tm_hour) + float(local.tm_min) / 60 + float(local.tm_sec) / 3600;
}

} // namespace

std::string CitySky::describe(bool shown) const {
    if (!shown) return "日夜與天氣：關";
    static constexpr std::array modes{"一天 30 分鐘", "一天 1 分鐘", "照電腦時間", "固定時刻"};
    std::string out = std::string("日夜與天氣：開，") + modes[std::size_t(mode_)];
    if (here_) {
        char now[8];
        const auto& sky = clock_.sky();
        std::snprintf(now, sizeof now, "%02d:%02d", int(sky.hour), int(sky.hour * 60) % 60);
        out += std::string("，現在 ") + now + "，" + chinese[std::size_t(clock_.kind())];
    } else out += "（只有 3D 重製城市看得到）";
    return out + (asked_ ? "（天氣固定）" : "");
}

bool CitySky::command(const std::string& line, bool& shown, std::string& reply) {
    std::istringstream in(line);
    std::string verb, what, more;
    in >> verb >> what >> more;
    if (verb != "/sky") return false;
    if (what.empty()) {
        reply = describe(shown) + "。" + usage;
        return true;
    }
    if (!more.empty()) return false;
    if (what == "off") shown = false;
    else if (what == "on") shown = true;
    else if (what == "auto") mode_ = Clock::game, asked_.reset(), declined_.reset(), shown = true;
    else if (what == "fast") mode_ = Clock::fast, shown = true;
    else if (what == "real") mode_ = Clock::real, shown = true;
    else if (const auto kind = ro_city::weather_named(what)) asked_ = kind, declined_.reset(), shown = true;
    else if (const auto hour = ro_city::read_hour(what)) mode_ = Clock::fixed, hour_ = *hour, shown = true;
    else {
        reply = "/sky 不認得「" + what + "」。" + usage;
        return true;
    }
    clock_.settle(); // asked for: no waiting for the clouds
    static constexpr std::array modes{"一天 30 分鐘", "一天 1 分鐘", "照電腦時間", "固定時刻"};
    reply = !shown ? "日夜與天氣：關"
                   : std::string("日夜與天氣：開，") + modes[std::size_t(mode_)] + "，天氣" +
                         (asked_ ? std::string("固定為") + chinese[std::size_t(*asked_)] : std::string("自動變化"));
    return true;
}

void CitySky::update(Weather& weather, bool here, const std::string& map, double unix_seconds, double now) {
    if (map != map_) {
        map_ = map;
        started_.reset(), declined_.reset(); // a new map drops its weather
        clock_.settle();
    }
    const double passed = std::clamp((now - last_ms_) / 1000, 0.0, 1.0);
    last_ms_ = now;
    if (here && !here_) clock_.settle();
    here_ = here;

    const auto wanted = asked_.value_or(ro_city::forecast_at(unix_seconds));
    if (declined_ && *declined_ != wanted) declined_.reset();
    if (weather.enabled()) { // off in the settings: what runs is kept there, not here
        if (started_ && !weather.running(effect_name(*started_))) declined_ = std::exchange(started_, std::nullopt);
        if (started_ && (!here || *started_ != wanted)) weather.end(effect_name(*std::exchange(started_, std::nullopt)), now);
        if (here && falls(wanted) && !started_ && !declined_ && !weather.running(effect_name(wanted))) {
            weather.start(effect_name(wanted), effect_of(wanted), now);
            started_ = wanted;
        }
    }
    if (!here) return;

    // What falls decides; a rain that may not fall leaves its clouds.
    const bool on = weather.enabled();
    clock_.fixed_kind = on && weather.running("Snow")   ? WeatherKind::snow
                        : on && weather.running("Rain") ? WeatherKind::rain
                        : falls(wanted)                 ? WeatherKind::cloudy
                                                        : wanted;
    clock_.fixed_hour = mode_ == Clock::fixed  ? hour_
                        : mode_ == Clock::real ? hour_of_the_computer(unix_seconds)
                                               : ro_city::hour_at(mode_ == Clock::fast ? unix_seconds * fast : unix_seconds);
    clock_.update(unix_seconds, passed);
}
