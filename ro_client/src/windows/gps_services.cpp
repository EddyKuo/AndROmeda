#include "windows/gps_services.hpp"

#include <algorithm>
#include <cctype>

namespace {

// The menu texts below are the select() entries of the rathena Renewal
// scripts (upstream/rathena/npc, the files npc/re/scripts_main.conf loads);
// the NPC sits on the twRO Navi_Link cell, or within a few cells of it.
const std::vector<GpsService>& services() {
    static const std::vector<GpsService> table{
        // Fisk (cities/alberta.txt:198, select :204; Fisk#a2t :238),
        // Sailor_izlude (cities/izlude.txt:37, select :45, placed by
        // re/cities/izlude.txt:20), Sailor#2izlude (cities/izlude.txt:510).
        {"船員",
         {"船員"},
         {"Fisk", "Sailor", "船員"},
         {{"alb2trea", "Sunken Ship"},
          {"izlude", "Izlude Marina"},
          {"alberta", "Yes please."},
          {"izlu2dun", "Byalan Island"},
          {"alberta", "Alberta Marina"},
          {"izlude", "Yeah, I'm tired to death."}},
         {}},
        // Zain#cmd / Sarumane#cmd on cmd_fild07 (cities/comodo.txt:338, :376;
        // select :347).
        {"快艇船員", {"快艇船員"}, {"Zain", "Sarumane", "船員"}, {{"alberta", "Alberta -"}, {"izlude", "Izlude -"}}, {}},
        // Sea Captain (Walter Moers): cities/amatsu.txt:20 Sea_Captain_amatsu,
        // select :27 then "All Aboard!" :96; back from Amatsu :134.
        {"貿易船船長",
         {"貿易船 船長"},
         {"Sea Captain", "船長"},
         {{"amatsu", "Go to Amatsu"}, {"alberta", "Back to Alberta"}},
         {"All Aboard!"}},
        // Crewman_bra2 (cities/brasilis.txt:16, select :31), Crewman#bra1 (:57).
        {"布蘭妮號船員",
         {"布蘭妮號 船員"},
         {"Crewman", "船員"},
         {{"brasilis", "Take me to Brasilis!"}, {"alberta", "Go back to Alberta."}},
         {}},
        // Dewata Sailor#alberta (re/cities/dewata.txt:22, select :34),
        // Alberta Sailor#dewata (:58, select :62).
        {"德瓦他船員",
         {"德瓦他方向船員", "艾爾貝塔方向船員"},
         {"Sailor", "船員"},
         {{"dewata", "Yes!"}, {"alberta", "Yes."}},
         {}},
        // Optamara Crew#alberta (re/cities/malaya.txt:22, select :27),
        // Optamara Crew#malaya (:65, select :79).
        {"歐巴塔拉馬號船員",
         {"歐巴塔拉馬號船員"},
         {"Optamara Crew", "船員"},
         {{"malaya", "Go to Port Malaya."}, {"alberta", "Return."}},
         {}},
        // Con-Chliina Crewman#doi / #dom (re/custom/lasagna/lasagna_npcs.txt:1347,
        // select :1358 "To Lasagna - <cost>z").
        {"康-奇麗娜號船員", {"康-奇麗娜號船員"}, {"Con-Chliina", "船員"}, {{"lasagna", "To Lasagna"}}, {}},
        // Boatman#hugel to the Odin Shrine and back (quests/quests_hugel.txt:9497,
        // select :9505; Boatman :9542, select :9549); Sailor#tur2 back from
        // Turtle Island (quests/quests_alberta.txt:1234, select :1240). The way
        // to Turtle Island is left out: Gotanblue only sails after the TURTLE
        // quest (quests_alberta.txt:1109).
        {"船夫",
         {"船夫"},
         {"Boatman", "Sailor", "船夫"},
         {{"odin_tem01", "Sure!"}, {"hugel", "Yes, take me back to Hugel."}, {"alberta", "Go to Alberta"}},
         {}},
        // Eden Teleport Officer (re/quests/eden/eden_common.txt:215 eto, select
        // :227, then close2 and the warp).
        {"伊甸園傳送師",
         {"伊甸園傳送師"},
         {"Eden Teleport Officer", "伊甸園"},
         {{"moc_para01", "Move to Eden Group."}},
         {},
         true},
        // Airship Representative in Juno (cities/yuno.txt:342, select :370).
        {"飛空艇宣傳人員",
         {"飛空艇 宣傳人員"},
         {"Airship Representative", "飛空艇"},
         {{"prontera", "Prontera"},
          {"izlude", "Izlude"},
          {"geffen", "Geffen"},
          {"morocc", "Morocc"},
          {"payon", "Payon"},
          {"alberta", "Alberta"},
          {"comodo", "Comodo"}},
         {}},
    };
    return table;
}

// Lower case without spaces: "Alberta Marina  -> 500 Zeny." and "alberta marina" compare.
std::string squash(std::string_view s) {
    std::string out;
    for (const char c : s) {
        if (!std::isspace(static_cast<unsigned char>(c))) out += char(std::tolower(static_cast<unsigned char>(c)));
    }
    return out;
}

} // namespace

const GpsService* gps_service(std::string_view label) {
    for (const auto& service : services()) {
        if (std::ranges::find(service.labels, label) != service.labels.end()) return &service;
    }
    return nullptr;
}

int gps_service_destination(const GpsService& service, const std::string& map, const std::string& display,
                            const std::vector<std::string>& options, const std::vector<std::string>& shown) {
    for (const auto& d : service.destinations) {
        if (d.map != map) continue;
        const auto want = squash(d.option);
        for (std::size_t i = 0; i < options.size(); ++i) {
            if (squash(options[i]).starts_with(want)) return int(i);
        }
    }
    if (display.empty()) return -1;
    for (std::size_t i = 0; i < shown.size(); ++i) {
        if (shown[i].find(display) != std::string::npos) return int(i);
    }
    return -1;
}

int gps_service_go_on(const GpsService& service, const std::vector<std::string>& options) {
    for (const auto& go : service.go_on) {
        const auto want = squash(go);
        for (std::size_t i = 0; i < options.size(); ++i) {
            if (squash(options[i]) == want) return int(i);
        }
    }
    return -1;
}

bool gps_service_goes_to(const GpsService& service, const std::string& map) {
    return std::ranges::any_of(service.destinations, [&](const auto& d) { return d.map == map; });
}

bool gps_service_npc(const GpsService& service, const std::string& name) {
    return std::ranges::any_of(service.names, [&](std::string_view n) { return name.find(n) != std::string::npos; });
}
