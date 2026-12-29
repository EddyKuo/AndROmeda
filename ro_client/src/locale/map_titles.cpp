#include "locale/map_titles.hpp"

#include <algorithm>
#include <cctype>
#include <fstream>
#include <unordered_map>
#include <vector>

namespace map_titles {
namespace {

std::unordered_map<std::string, std::string>& titles() {
    static std::unordered_map<std::string, std::string> table;
    return table;
}

std::string code_of(std::string_view map) {
    std::string out(map);
    while (!out.empty() && std::isspace(static_cast<unsigned char>(out.back()))) out.pop_back();
    std::ranges::transform(out, out.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    if (out.ends_with(".gat") || out.ends_with(".rsw") || out.ends_with(".gnd")) out.resize(out.size() - 4);
    return out;
}

} // namespace

std::span<const Family> families() {
    // The first start that fits is taken: the longer one stands before the shorter.
    // Names: twRO's data/mapnametable.txt where it has the map or its sisters
    // ("new_1-1", "job_knt", "guild_vs1", "turbo_n_1", "que_god02"), else what
    // rathena's scripts use the map for.
    static constexpr Family table[]{
        {"1@bamq", "飛空艇機坪"},
        {"1@ghg", "水上花園"},
        {"1@herbs", "祕密花園"},
        {"1@lost", "被時間遺忘的飼養場"},
        {"1@odin", "奧丁神殿"},
        {"1@gl_he", "污染的次元"},
        {"niflxmas", "尼芙菲姆"},
        {"n_castle", "十字星"},
        {"nguild_", "十字星"},
        {"new_event", "活動地圖"},
        {"new_", "新手修練場"},
        {"sword_", "劍士轉職所"},
        {"job_sword", "劍士轉職所"},
        {"job", "轉職考場"},
        {"force_", "限時激鬥模式"},
        {"ordeal_", "團體戰鬥模式"},
        {"pvp_", "PvP 競技場"},
        {"g_room", "公會對抗競技場 等候室"},
        {"guild_vs", "公會對抗競技場"},
        {"2009rwc", "世界大賽競賽場"},
        {"2012rwc", "世界大賽競賽場"},
        {"evt_", "活動地圖"},
        {"rag_fes", "活動地圖"},
        {"que_", "任務地圖"},
        {"mosk_que", "任務地圖"},
        {"tha_scene", "達納托斯塔"},
        {"alde_tt", "艾爾帕蘭鐘塔"},
        {"iz_in_", "依斯魯得島內部"},
        {"airplane", "飛空艇"},
        {"pprontera", "普隆德拉"},
    };
    return table;
}

std::string_view unknown() { return "未知的地區"; }

bool add_row(std::string_view row) {
    if (!row.empty() && row.back() == '\r') row.remove_suffix(1);
    if (!row.starts_with("map\t")) return false;
    std::vector<std::string_view> cells;
    for (std::size_t at = 0; at != std::string_view::npos;) {
        const auto tab = row.find('\t', at);
        cells.push_back(row.substr(at, tab == std::string_view::npos ? tab : tab - at));
        at = tab == std::string_view::npos ? tab : tab + 1;
    }
    // ui_partials.tsv: map, code, notify, background, main title, sub title, display name.
    // world_info.tsv:  map, code, display name, kind, width, height.
    const std::size_t at = cells.size() == 7 ? 6 : 2;
    if (cells.size() <= at || cells[1].empty()) return false;
    const auto title = cells[at];
    // Without a letter outside ASCII it is a code, not a name.
    if (std::ranges::none_of(title, [](char c) { return static_cast<unsigned char>(c) >= 0x80; })) return false;
    return titles().emplace(code_of(cells[1]), std::string(title)).second;
}

std::size_t load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    std::size_t added = 0;
    for (std::string line; std::getline(in, line);) added += add_row(line) ? 1 : 0;
    return added;
}

void clear() { titles().clear(); }

std::string of(std::string_view map) {
    const auto code = code_of(map);
    if (code.empty()) return {};
    if (const auto it = titles().find(code); it != titles().end()) return it->second;
    for (const auto& family : families()) {
        if (code.starts_with(family.start)) return std::string(family.title);
    }
    return std::string(unknown());
}

std::string of_warp(std::string_view entry) {
    // skill.cpp skill_teleport: clif_skill_warppoint(sd, ..., "Random", save point).
    return code_of(entry) == "random" ? std::string("隨機移動") : of(entry);
}

std::string end_of(const std::string& title, const std::function<bool(const std::string&)>& fits) {
    if (fits(title)) return title;
    // A capital is called after its country ("盧恩 米德加茲王國  首都普隆德拉"): without it the name is still whole.
    for (const std::string_view country : {"王國", "共和國", "教國"}) {
        const auto at = title.rfind(country);
        if (at == std::string::npos) continue;
        const auto from = title.find_first_not_of(' ', at + country.size());
        if (from != std::string::npos && fits(title.substr(from))) return title.substr(from);
    }
    std::string shown;
    for (std::size_t at = 0; at < title.size();) {
        ++at;
        while (at < title.size() && (static_cast<unsigned char>(title[at]) & 0xc0) == 0x80) ++at; // the rest of one letter
        shown = "…" + title.substr(at);
        if (fits(shown)) break;
    }
    return shown;
}

} // namespace map_titles
