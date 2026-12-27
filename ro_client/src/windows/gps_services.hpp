#pragma once

#include <string>
#include <string_view>
#include <vector>

// gps-services (docs/3-features/35-movement/351-gps.md §5): the service NPCs
// besides the Kafra Employees that GPS can drive. Each kind lists the twRO
// Navi_Link labels it covers (navi_link_tw.lub, world_info.tsv `link` rows
// of type 201..205), the names the server or twRO gives the NPC (to pick it
// among the NPCs near the link's cell), the menu entries that name each
// destination map and the entries that only go on ("All Aboard!"). The menu
// texts are those of the rathena Renewal scripts the server runs; each entry
// in gps_services.cpp names the script file and line of its select().
//
// Kinds left out on purpose (the link stays unused, so GPS plans round it):
// - 分流移動器: every one leads to or from a twRO channel map (orcsd01a,
//   ve_fild03_b, ...) that rathena's db/map_index.txt does not have.
// - 緊急傳送 職員: twRO only; rathena has no NPC at those cells (izlude
//   125,148 is a Kafra Employee, kafras.txt).
// - 登艇機組員 / 搭艇機組員 / air_top / to_bridge ...: the airship. Leaving it
//   is a warp that only opens while the ship stands at a stop, on a timer
//   (airports/airships.txt #AirshipWarp-1, Domestic_Airship OnTimer*), so
//   the hero would have to wait for the right stop.
// - 船夫 to Turtle Island: Gotanblue only sails after the TURTLE quest
//   (quests/quests_alberta.txt:1109).
// - Quest NPCs (解說員, 洲際衛隊 警備兵, 時間通道, ...): their menus depend on
//   quest state.
struct GpsService {
    struct Destination {
        std::string_view map;    // Navi_Link to_map
        std::string_view option; // the menu entry starts with this (case and spaces ignored)
    };
    std::string_view who;                 // for the status line, e.g. "船員"
    std::vector<std::string_view> labels; // twRO Navi_Link labels (exact)
    std::vector<std::string_view> names;  // a part of the NPC's server or twRO name
    std::vector<Destination> destinations;
    std::vector<std::string_view> go_on; // entries that go on without naming the place
    bool free = false; // takes no zeny, so his menu names no price: used whatever may be spent
};

// The kind a Navi_Link label belongs to; nullptr when GPS cannot drive it.
[[nodiscard]] const GpsService* gps_service(std::string_view label);
// The destination entry (0-based) naming `map` in a service menu: the server
// text first (`options`), then the shown twRO text starting with or holding
// the map's Navi_Map name `display`. -1 when none.
[[nodiscard]] int gps_service_destination(const GpsService& service, const std::string& map, const std::string& display,
                                          const std::vector<std::string>& options,
                                          const std::vector<std::string>& shown);
// An entry that goes on (service.go_on), or -1.
[[nodiscard]] int gps_service_go_on(const GpsService& service, const std::vector<std::string>& options);
// Whether some menu of the service names `map`.
[[nodiscard]] bool gps_service_goes_to(const GpsService& service, const std::string& map);
// Whether an NPC's name (shown and server name joined) is one of the service's.
[[nodiscard]] bool gps_service_npc(const GpsService& service, const std::string& name);
