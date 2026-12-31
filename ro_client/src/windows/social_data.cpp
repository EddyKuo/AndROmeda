#include "windows/social_data.hpp"

#include "windows/guild_window.hpp"
#include "windows/item_tooltip.hpp" // named
#include "windows/party_window.hpp"
#include "ui/window_data.hpp"
#include "ro/packets_gen.hpp"

#include <algorithm>
#include <chrono>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <random>

#ifdef _WIN32
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <winsock2.h>
#include <ws2tcpip.h>
#endif

namespace social {
namespace {

using ro::protocol::Bytes;

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 2 <= p.size() ? std::uint16_t(p[at] | p[at + 1] << 8) : 0;
}
std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 4 <= p.size() ? std::uint32_t(p[at] | p[at + 1] << 8 | p[at + 2] << 16 | std::uint32_t(p[at + 3]) << 24) : 0;
}
std::string text(std::span<const std::uint8_t> p, std::size_t at, std::size_t size) {
    std::string out;
    for (std::size_t i = at; i < at + size && i < p.size() && p[i]; ++i) out += char(p[i]);
    return out;
}
void put16(Bytes& b, std::uint16_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put32(Bytes& b, std::uint32_t v) {
    put16(b, std::uint16_t(v));
    put16(b, std::uint16_t(v >> 16));
}
Bytes with32(std::uint16_t id, std::uint32_t v) {
    Bytes b;
    put16(b, id);
    put32(b, v);
    return b;
}

// DB/EmotionsConst.js.
enum : int {
    ET_SURPRISE = 0, ET_DELIGHT = 2, ET_THROB = 3, ET_BIGTHROB = 4, ET_SWEAT = 5, ET_AHA = 6, ET_FRET = 7,
    ET_MONEY = 9, ET_THINK = 10, ET_THANKS = 15, ET_SMILE = 18, ET_PROFUSELY_SWEAT = 19, ET_SCRATCH = 20,
    ET_BEST = 21, ET_STARE_ABOUT = 22, ET_HUK = 23, ET_HELP = 26, ET_CRY = 28, ET_KIK = 29, ET_CHUP = 30,
    ET_HNG = 32, ET_OK = 33
};
// DB/Pets/PetEmotionTable.js, [hunger][friendly][act] with act 0..6
// (PetMessageConst PM_FEEDING .. PM_LEVELUP).
constexpr int pet_emotions[5][5][7]{
    {{ET_HNG, ET_HNG, ET_KIK, ET_KIK, ET_FRET, ET_HUK, ET_CRY},
     {ET_HNG, ET_HNG, ET_KIK, ET_KIK, ET_FRET, ET_FRET, ET_SWEAT},
     {ET_SCRATCH, ET_HNG, -1, ET_HNG, ET_SWEAT, ET_SCRATCH, ET_THINK},
     {ET_OK, -1, -1, ET_THINK, ET_SCRATCH, ET_THINK, ET_AHA},
     {ET_SMILE, -1, -1, ET_SCRATCH, ET_OK, ET_DELIGHT, ET_AHA}},
    {{ET_SCRATCH, ET_HNG, ET_KIK, ET_KIK, ET_HNG, ET_HNG, ET_SWEAT},
     {ET_SCRATCH, ET_HNG, -1, ET_HNG, ET_KIK, ET_HNG, ET_HNG},
     {ET_OK, -1, -1, ET_THINK, ET_SCRATCH, ET_THINK, ET_AHA},
     {ET_SMILE, -1, -1, ET_SCRATCH, ET_OK, ET_DELIGHT, ET_AHA},
     {ET_THANKS, -1, -1, ET_PROFUSELY_SWEAT, ET_THROB, ET_DELIGHT, ET_BEST}},
    {{ET_HNG, ET_HNG, -1, ET_HNG, ET_KIK, ET_SWEAT, ET_HNG},
     {ET_SCRATCH, -1, -1, ET_THINK, ET_THINK, ET_THINK, ET_SCRATCH},
     {ET_OK, -1, -1, ET_SCRATCH, ET_OK, ET_DELIGHT, ET_AHA},
     {ET_SMILE, -1, -1, ET_PROFUSELY_SWEAT, ET_SMILE, ET_DELIGHT, ET_BEST},
     {ET_THANKS, ET_BEST, -1, ET_HUK, ET_BIGTHROB, ET_OK, ET_BEST}},
    {{ET_HNG, -1, -1, ET_THINK, ET_THINK, ET_THINK, ET_SCRATCH},
     {ET_HNG, -1, -1, ET_SCRATCH, ET_SCRATCH, ET_SCRATCH, ET_THINK},
     {ET_SCRATCH, -1, -1, ET_PROFUSELY_SWEAT, ET_BEST, ET_DELIGHT, ET_AHA},
     {ET_OK, ET_BEST, ET_PROFUSELY_SWEAT, ET_HUK, ET_THROB, ET_OK, ET_BEST},
     {ET_SMILE, ET_BEST, ET_HELP, ET_CRY, ET_CHUP, ET_STARE_ABOUT, ET_SMILE}},
    {{ET_HUK, -1, -1, ET_SCRATCH, ET_SCRATCH, ET_SCRATCH, ET_MONEY},
     {ET_HNG, -1, -1, ET_PROFUSELY_SWEAT, ET_SCRATCH, ET_SURPRISE, ET_SURPRISE},
     {ET_HNG, ET_BEST, ET_PROFUSELY_SWEAT, ET_HUK, ET_SMILE, ET_OK, ET_BEST},
     {ET_SCRATCH, ET_BEST, ET_HELP, ET_CRY, ET_THROB, ET_SMILE, ET_SMILE},
     {ET_SCRATCH, ET_BEST, ET_HELP, ET_CRY, ET_CHUP, ET_SMILE, ET_CHUP}}};

#ifdef _WIN32
// One blocking HTTP/1.0 POST; the whole answer, or empty on failure.
std::string http_post(const std::string& host, std::uint16_t port, const std::string& path,
                      const std::string& content_type, const std::string& body) {
    addrinfo hints{};
    hints.ai_family = AF_INET;
    hints.ai_socktype = SOCK_STREAM;
    addrinfo* found = nullptr;
    if (getaddrinfo(host.c_str(), std::to_string(port).c_str(), &hints, &found) != 0 || !found) return {};
    const SOCKET s = socket(found->ai_family, found->ai_socktype, found->ai_protocol);
    if (s == INVALID_SOCKET) {
        freeaddrinfo(found);
        return {};
    }
    // Guild.js: xhr.timeout = 5000.
    DWORD timeout = 5000;
    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout), sizeof timeout);
    setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<const char*>(&timeout), sizeof timeout);
    const bool connected = connect(s, found->ai_addr, int(found->ai_addrlen)) == 0;
    freeaddrinfo(found);
    std::string answer;
    if (connected) {
        const std::string request = "POST " + path + " HTTP/1.0\r\nHost: " + host + ":" + std::to_string(port) +
                                    "\r\nContent-Type: " + content_type +
                                    "\r\nContent-Length: " + std::to_string(body.size()) + "\r\nConnection: close\r\n\r\n" +
                                    body;
        std::size_t sent = 0;
        while (sent < request.size()) {
            const int n = ::send(s, request.data() + sent, int(request.size() - sent), 0);
            if (n <= 0) break;
            sent += std::size_t(n);
        }
        char buffer[4096];
        for (int n; (n = recv(s, buffer, sizeof buffer, 0)) > 0;) answer.append(buffer, std::size_t(n));
    }
    closesocket(s);
    return answer;
}
#else
std::string http_post(const std::string&, std::uint16_t, const std::string&, const std::string&, const std::string&) {
    return {};
}
#endif

} // namespace

Bytes encode_change_leader(std::uint32_t account_id) { return with32(cz_change_group_master, account_id); }

Bytes encode_party_options(std::uint32_t exp, bool pickup, bool division) {
    Bytes b = with32(cz_groupinfo_change_v2, exp);
    b.push_back(pickup ? 1 : 0);
    b.push_back(division ? 1 : 0);
    return b;
}

Bytes encode_guild_invite_aid(std::uint32_t target, std::uint32_t self_aid, std::uint32_t self_cid) {
    Bytes b = with32(cz_req_join_guild, target);
    put32(b, self_aid);
    put32(b, self_cid);
    return b;
}

Bytes encode_add_new_emblem(std::uint32_t guild_id, std::uint32_t version) {
    Bytes b = with32(cz_req_add_new_emblem, guild_id);
    put32(b, version);
    return b;
}

Bytes encode_change_title(std::uint32_t title_id) { return with32(cz_req_change_title, title_id); }
Bytes encode_pet_act(std::uint32_t data) { return with32(cz_pet_act, data); }
Bytes encode_rodex_return(std::uint32_t mail_id) { return with32(cz_rodex_return, mail_id); }
Bytes encode_reqname_bygid(std::uint32_t char_id) { return with32(cz_reqname_bygid, char_id); }
Bytes encode_bare(std::uint16_t id) {
    Bytes b;
    put16(b, id);
    return b;
}

PartyExit party_exit(const std::string& name, std::uint8_t result) {
    switch (result) {
    case 1: return {true, name + " 被踢出隊伍"};
    case 2: return {false, "現在不能離開隊伍（副本還開著）"}; // party_leave: instance_block_leave
    case 3: return {false, "現在不能把隊員踢出隊伍（副本還開著）"};
    default: return {true, name + " 離開隊伍"};
    }
}

int pet_hunger_state(int hunger) {
    // PetDatabase.js getPetHungryState (PetHungryState.js: HUNGER 0 .. FULL 4).
    if (hunger > 90) return 4;
    if (hunger > 75) return 3;
    if (hunger > 25) return 2;
    if (hunger > 10) return 1;
    return 0;
}

int pet_friendly_state(int intimacy) {
    // getPetFriendlyState (PetFriendlyState.js: ASHAMED 0 .. FAMILIAR 4).
    if (intimacy > 900) return 4;
    if (intimacy > 750) return 3;
    if (intimacy > 250) return 2;
    if (intimacy > 100) return 1;
    return 0;
}

int pet_emotion(int hunger_state, int friendly_state, int act) {
    if (hunger_state < 0 || hunger_state > 4 || friendly_state < 0 || friendly_state > 4 || act < 0 || act > 6) return -1;
    return pet_emotions[hunger_state][friendly_state][act];
}

bool is_super_novice(std::uint32_t job) {
    // JobConst.js SUPERNOVICE 23, SUPERNOVICE_B 4045, SUPERNOVICE2 4190,
    // SUPERNOVICE2_B 4191, HYPER_NOVICE 4307.
    return job == 23 || job == 4045 || job == 4190 || job == 4191 || job == 4307;
}

std::pair<std::string, std::string> emblem_form(std::uint32_t guild_id, const std::string& world, const std::string& token,
                                                std::uint32_t aid, const std::vector<std::uint8_t>& image) {
    // Guild.js sendEmblem: FormData GDID, WorldName, AuthToken, AID, Img (a
    // Blob of the file's type), ImgType ("GI" magic -> GIF, else BMP).
    const bool gif = image.size() >= 3 && image[0] == 'G' && image[1] == 'I' && image[2] == 'F';
    const std::string boundary = "----ro_client_emblem_7d3a91";
    std::string body;
    const auto field = [&](const std::string& name, const std::string& value) {
        body += "--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + name + "\"\r\n\r\n" + value + "\r\n";
    };
    field("GDID", std::to_string(guild_id));
    field("WorldName", world);
    field("AuthToken", token);
    field("AID", std::to_string(aid));
    body += "--" + boundary + "\r\nContent-Disposition: form-data; name=\"Img\"; filename=\"blob\"\r\nContent-Type: " +
            std::string(gif ? "image/gif" : "image/bmp") + "\r\n\r\n";
    body.append(reinterpret_cast<const char*>(image.data()), image.size());
    body += "\r\n";
    field("ImgType", gif ? "GIF" : "BMP");
    body += "--" + boundary + "--\r\n";
    return {"multipart/form-data; boundary=" + boundary, body};
}

std::optional<std::uint32_t> emblem_version(const std::string& http_response) {
    // HTTP/1.x 200 ... {"Type":1,"version":N} (emblem_controller.cpp emblem_upload).
    if (http_response.rfind("HTTP/", 0) != 0) return std::nullopt;
    const auto space = http_response.find(' ');
    if (space == std::string::npos || http_response.compare(space + 1, 3, "200") != 0) return std::nullopt;
    const auto key = http_response.find("\"version\"");
    if (key == std::string::npos) return std::nullopt;
    auto at = http_response.find(':', key);
    if (at == std::string::npos) return std::nullopt;
    ++at;
    while (at < http_response.size() && http_response[at] == ' ') ++at;
    std::uint32_t value = 0;
    bool any = false;
    while (at < http_response.size() && http_response[at] >= '0' && http_response[at] <= '9') {
        value = value * 10 + std::uint32_t(http_response[at++] - '0');
        any = true;
    }
    return any ? std::optional<std::uint32_t>(value) : std::nullopt;
}

} // namespace social

using namespace social;

void SocialData::add_lengths(ro::protocol::PacketLengths& lengths) {
    constexpr std::pair<std::uint16_t, int> known[]{
        {cz_change_group_master, 6},       {cz_groupinfo_change_v2, 8}, {zc_req_groupinfo_change_v2, 8},
        {zc_party_config, 3},              {zc_group_isalive, 7},       {cz_req_join_guild, 14},
        {cz_req_guild_menuinterface, 2},   {zc_ack_guild_menuinterface, 6}, {cz_req_add_new_emblem, 10},
        {zc_notify_position_to_guildm, 10}, {zc_guild_agit_info, -1},  {zc_ban_list3, -1},
        {cz_req_change_title, 6},          {zc_ack_change_title, 7},    {cz_pet_act, 6},
        {zc_pet_act, 10},                  {cz_standing_resurrection, 2}, {cz_rodex_return, 6},
        {zc_ack_mail_return, 8},           {cz_reqname_bygid, 6},       {zc_ack_reqname_bygid, 32},
        {zc_notify_mapproperty2, 4},       {cz_chopokgi, 2},            {cz_blocking_play_cancel, 2},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

std::string SocialData::msg(std::size_t id, const char* fallback) const {
    if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
    return fallback;
}

bool SocialData::party_leader() const {
    if (!party) return false;
    const auto me = party->members.find(self_aid);
    return me != party->members.end() && me->second.info.leader;
}

void SocialData::observe(std::span<const std::uint8_t> p) {
    if (p.size() < 2) return;
    switch (u16(p, 0)) {
    case zc_ack_reqnameall2:
        // ZC_ACK_REQNAMEALL2: title_id at 102 (rathena clif_name, PACKETVER >= 20150503).
        if (u32(p, 2) == self_aid && p.size() >= 106) {
            title = u32(p, 102);
            ++title_version;
        }
        break;
    case zc_feed_pet: {
        // Pet.js onFeedResult: on success, the emotion for (old hunger,
        // intimacy, PM_FEEDING) as CZ_PET_ACT "emotion + '2'", and the
        // feeding talk number when the pet is loyal (> 900).
        if (p.size() < 7 || !p[2] || !pet || !pet->known) break;
        const int hunger = pet_hunger_state(pet->hunger);
        const int emotion = pet_emotion(hunger, pet_friendly_state(pet->intimacy), 0);
        if (emotion > 0) pet_act(std::uint32_t(emotion) * 10 + 2);
        // getPetTalkNumber(job, PM_FEEDING, hunger): job, two hunger digits, act.
        if (pet->intimacy > 900) pet_act(std::uint32_t(pet->job) * 1000 + std::uint32_t(hunger) * 10);
        break;
    }
    default: break;
    }
}

bool SocialData::handle(std::span<const std::uint8_t> p) {
    if (p.size() < 2) return false;
    const ro::Rgba info{200, 220, 255, 255}, error{255, 120, 120, 255};
    switch (u16(p, 0)) {
    case zc_req_groupinfo_change_v2: {
        // Group.js onPartyOption: PartyFriends.setOptions and three lines
        // msg 291 - 292 / 293 / 738 : msg 287 + exp, 289 + pickup, 287 + division.
        party_options = {true, u32(p, 2), p.size() > 6 && p[6] != 0, p.size() > 7 && p[7] != 0};
        ++party_version;
        const std::string head = msg(291, "隊伍設定") + "  - ";
        say(head + msg(292, "經驗值分配方式") + "  : " + msg(287 + std::min<std::uint32_t>(party_options.exp, 2), "?"), info);
        say(head + msg(293, "道具蒐集方式") + "  : " + msg(289 + (party_options.pickup ? 1 : 0), "?"), info);
        say(head + msg(738, "物品分配方式") + "  : " + msg(287 + (party_options.division ? 1 : 0), "?"), info);
        return true;
    }
    case zc_party_config:
        // onPartyConfig: msg 1325 (refusing) / 1326 (accepting).
        refuse_invites = p.size() > 2 && p[2] != 0;
        ++party_version;
        say(*refuse_invites ? msg(1325, "拒絕所有加入隊伍的邀請") : msg(1326, "接受所有加入隊伍的邀請"), info);
        return true;
    case zc_group_isalive: {
        // onPartyIsAlive: PartyFriends.updateMemberDead.
        const auto aid = u32(p, 2);
        const bool dead = p.size() > 6 && p[6] != 0;
        if (dead) dead_.insert(aid);
        else dead_.erase(aid);
        if (party) {
            if (const auto it = party->members.find(aid); it != party->members.end()) {
                it->second.dead = dead;
                ++party->version;
            }
        }
        ++party_version;
        return true;
    }
    case zc_ack_guild_menuinterface:
        // onGuildAccess: Guild.setAccess(menuFlag) (0x57 member, 0xd7 master in rathena).
        guild_menu = std::int32_t(u32(p, 2));
        ++guild_version;
        return true;
    case zc_notify_position_to_guildm: {
        // onMemberMove: the server removes a mark with -1.
        const auto aid = u32(p, 2);
        const auto x = std::int16_t(u16(p, 6)), y = std::int16_t(u16(p, 8));
        if (x < 0 || y < 0) guild_spots.erase(aid);
        else guild_spots[aid] = {x, y};
        return true;
    }
    case zc_ban_list3: {
        // onGuildExpelList: { char_id.L reason.40B name.24B }* (clif_guild_expulsionlist).
        ban_list.clear();
        const std::size_t end = std::min<std::size_t>(u16(p, 2), p.size());
        for (std::size_t at = 4; at + 68 <= end; at += 68) {
            ban_list.push_back({u32(p, at), text(p, at + 4, 40), text(p, at + 44, 24)});
        }
        ++guild_version;
        return true;
    }
    case zc_guild_agit_info: {
        // onGuildCastleInfo is a TODO in roBrowserLegacy; the client castle IDs
        // (castle_db client_id) are kept for the guild info window.
        castles.clear();
        const std::size_t end = std::min<std::size_t>(u16(p, 2), p.size());
        for (std::size_t at = 4; at < end; ++at) castles.push_back(std::int8_t(p[at]));
        ++guild_version;
        return true;
    }
    case zc_ack_change_title: {
        // onTitleChangeAck: result 0 -> Equipment.setTitle(title_id).
        const auto id = u32(p, 3);
        if (p.size() > 2 && p[2] == 0) {
            title = id;
            ++title_version;
            say(id ? "稱號已變更（#" + std::to_string(id) + "）" : msg(2686, "取消稱號"), info);
        } else {
            say("沒有這個稱號（#" + std::to_string(id) + "）", error);
        }
        return true;
    }
    case zc_pet_act: {
        // Pet.js onPetAction: below 5000 an emotion (data / 10), else a
        // pet talk number (PetTalkTable, not loaded by this client).
        const auto gid = u32(p, 2), data = u32(p, 6);
        if (data < 5000) emotes_.push_back({gid, std::uint8_t(data / 10)});
        return true;
    }
    case zc_ack_mail_return:
        // Mail.js mailReturn: msg 1176 when MailID != 0 and Result 0.
        if (u32(p, 2) != 0 && u16(p, 6) == 0) say(msg(1176, "信件已退回"), info);
        else say("退件失敗", error);
        return true;
    case zc_ack_reqname_bygid: {
        // OwnerNameResolver.js onUpdateOwnerName: CNameTable[GID] = CName
        // (rathena flag 3 with a name, 2 without).
        names_[u32(p, 4)] = text(p, 8, 24);
        answered_.insert(u32(p, 4));
        ++names_version;
        return true;
    }
    case zc_notify_mapproperty2:
        // MapState.js onMapType: Session.mapState.type (19 battlefield).
        map_type = u16(p, 2);
        return true;
    default: return false;
    }
}

void SocialData::tick(double) {
    // Guild.requestAccessIfUnknown: ask once per guild for the menu flags.
    const std::uint32_t gid = guild ? guild->id : 0;
    if (gid != menu_guild_) {
        menu_guild_ = gid;
        guild_menu.reset();
        menu_asked_ = false;
        ban_list.clear();
        castles.clear();
        ++guild_version;
    }
    if (gid && !menu_asked_) {
        menu_asked_ = true;
        send(encode_bare(cz_req_guild_menuinterface));
    }
    if (upload_.valid() && upload_.wait_for(std::chrono::seconds(0)) == std::future_status::ready) {
        const auto answer = upload_.get();
        if (const auto version = emblem_version(answer)) {
            // The web server only stores the picture; CZ_REQ_ADD_NEW_EMBLEM
            // tells the map server (PACKETVER >= 20190724).
            send(encode_add_new_emblem(upload_guild_, *version));
            say("徽章已上傳（版本 " + std::to_string(*version) + "）", ro::Rgba{200, 220, 255, 255});
        } else {
            say(answer.empty() ? "徽章上傳失敗：連不上網頁伺服器 " + web_host + ":" + std::to_string(web_port)
                               : "徽章上傳失敗：" + answer.substr(0, answer.find("\r\n")),
                ro::Rgba{255, 120, 120, 255});
        }
    }
}

void SocialData::map_loaded() {
    // MapEngine.js onMapLoaded: CZ_BLOCKING_PLAY_CANCEL (PACKETVER >= 20130320).
    send(encode_bare(cz_blocking_play_cancel));
    guild_spots.clear();
}

void SocialData::change_leader(std::uint32_t aid) {
    if (!party_leader() || aid == self_aid) return;
    send(encode_change_leader(aid));
}

void SocialData::set_party_options(std::uint32_t exp, bool pickup, bool division) {
    if (!party_leader()) return;
    send(encode_party_options(exp, pickup, division));
}

void SocialData::create_party(const std::string& name, bool pickup, bool division) {
    if (name.empty()) return;
    send(ro::protocol::encode_party_create(name, pickup, division));
}

void SocialData::send_party_expel(std::uint32_t aid, const std::string& name) {
    if (!party_leader() || aid == self_aid) return;
    send(ro::protocol::encode_party_expel(aid, name));
}

void SocialData::ask_own_name() {
    if (self_aid) send(ro::protocol::encode_name_request(self_aid));
}

void SocialData::invite_to_guild(std::uint32_t aid, const std::string&) {
    if (!guild || !guild->id) return;
    send(encode_guild_invite_aid(aid, self_aid, self_cid));
}

void SocialData::request_guild_info(std::uint32_t type) {
    if (guild && guild->id) send(ro::protocol::encode_guild_info_request(type));
}

void SocialData::upload_emblem(const std::string& path) {
    const ro::Rgba error{255, 120, 120, 255};
    if (!guild || !guild->id) return say("沒有公會", error);
    if (!guild->is_master) return say("只有會長能換徽章", error);
    if (upload_.valid()) return say("上一個徽章還在上傳", error);
    std::ifstream file(std::filesystem::u8path(path), std::ios::binary);
    if (!file) return say("讀不到「" + path + "」", error);
    // review U7: at most one byte past the limit is read (enough to see it
    // is too big), not the whole file.
    std::vector<std::uint8_t> bytes(50001);
    file.read(reinterpret_cast<char*>(bytes.data()), std::streamsize(bytes.size()));
    bytes.resize(std::size_t(file.gcount()));
    const bool gif = bytes.size() >= 3 && bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F';
    const bool bmp = bytes.size() >= 2 && bytes[0] == 'B' && bytes[1] == 'M';
    // EmblemPicker accepts .bmp / .gif; the web server rejects other magic
    // bytes and files over 50000 bytes (MAX_EMBLEM_SIZE).
    if (!gif && !bmp) return say("「" + path + "」不是 BMP 或 GIF", error);
    if (bytes.size() > 50000) return say("徽章檔案超過 50000 個位元組", error);
    auto [type, body] = emblem_form(guild->id, world_name, web_token, self_aid, bytes);
    upload_guild_ = guild->id;
    upload_ = std::async(std::launch::async, [host = web_host, port = web_port, type = std::move(type),
                                              body = std::move(body)] {
        return http_post(host, port, "/emblem/upload", type, body);
    });
}

void SocialData::change_title(std::uint32_t id) { send(encode_change_title(id)); }

void SocialData::pet_act(std::uint32_t data) { send(encode_pet_act(data)); }

// CZ_STANDING_RESURRECTION from protocol/packets.yaml (rathena clif_parse_AutoRevive,
// clif.cpp:15783-15789); the death menu offers it per standing_resurrection.hpp.
void SocialData::standing_resurrection() {
    send(ro::protocol::gen::encode(ro::protocol::gen::CzStandingResurrection{}));
}

void SocialData::return_mail(std::uint64_t mail_id) {
    // PACKET_CZ_RODEX_RETURN carries a 32-bit msgId.
    send(encode_rodex_return(std::uint32_t(mail_id)));
}

std::string SocialData::char_name(std::uint32_t char_id) {
    if (!char_id) return {};
    if (char_id == self_cid) return self_name;
    const auto [it, fresh] = names_.try_emplace(char_id);
    if (fresh) send(encode_reqname_bygid(char_id)); // CZ_REQNAME_BYGID2 (PACKETVER >= 20180307)
    return it->second;
}

std::string SocialData::name_on(std::uint32_t item_id, const std::array<std::uint32_t, 4>& cards, const std::string& name) {
    const auto who = item_tooltip::named_after(cards);
    if (!who) return name;
    const auto owner = char_name(who);
    if (owner.empty() && !answered_.contains(who)) return name;
    return item_tooltip::named(item_id, cards, name, owner, [this](std::size_t id, const char* text) { return msg(id, text); });
}

void SocialData::said(const std::string& text) {
    // MapEngine.js onRequestTalk: public lines are counted (chatLines); a
    // Super Novice past 7 lines, at an exact 10 % step of base experience,
    // says msg 790, "791 NAME 792", 793, and the next line sends CZ_CHOPOKGI.
    ++public_lines_;
    if (public_lines_ <= 7 || !is_super_novice(job) || next_exp <= 0) return;
    if (std::int64_t(double(base_exp) / double(next_exp) * 1000.0) % 100 != 0) return;
    if (text == msg(790, "")) {
        chant_ = 1;
    } else if (chant_ == 1 && text == msg(791, "") + " " + self_name + " " + msg(792, "")) {
        chant_ = 2;
    } else if (chant_ == 2 && text == msg(793, "")) {
        chant_ = 3;
    } else if (chant_ == 3) {
        chant_ = 0;
        send(encode_bare(cz_chopokgi));
    } else {
        chant_ = 0;
    }
}
