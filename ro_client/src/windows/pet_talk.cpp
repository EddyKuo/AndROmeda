#include "windows/pet_talk.hpp"

#include "windows/social_data.hpp"
#include "ui/window_data.hpp"

#include <random>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#endif

namespace {

std::uint16_t le16(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint16_t(p[at] | p[at + 1] << 8);
}
std::uint32_t le32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(p[at]) | std::uint32_t(p[at + 1]) << 8 | std::uint32_t(p[at + 2]) << 16 |
           std::uint32_t(p[at + 3]) << 24;
}

} // namespace

namespace pet_talk {
namespace {

// The twRO file is Big5 (<?xml ... encoding="BIG5"?>).
std::string from_big5(std::string_view bytes) {
#ifdef _WIN32
    if (bytes.empty()) return {};
    const int wide_n = MultiByteToWideChar(950, 0, bytes.data(), int(bytes.size()), nullptr, 0);
    if (wide_n <= 0) return std::string(bytes);
    std::wstring wide(std::size_t(wide_n), L'\0');
    MultiByteToWideChar(950, 0, bytes.data(), int(bytes.size()), wide.data(), wide_n);
    const int n = WideCharToMultiByte(CP_UTF8, 0, wide.data(), wide_n, nullptr, 0, nullptr, nullptr);
    if (n <= 0) return std::string(bytes); // review U7
    std::string out(std::size_t(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wide.data(), wide_n, out.data(), n, nullptr, nullptr);
    return out;
#else
    return std::string(bytes); // 推論: other systems would need iconv; not built here
#endif
}

void put_utf8(std::string& out, std::uint32_t c) {
    if (c < 0x80) {
        out += char(c);
    } else if (c < 0x800) {
        out += char(0xc0 | c >> 6);
        out += char(0x80 | (c & 0x3f));
    } else if (c < 0x10000) {
        out += char(0xe0 | c >> 12);
        out += char(0x80 | (c >> 6 & 0x3f));
        out += char(0x80 | (c & 0x3f));
    } else {
        out += char(0xf0 | c >> 18);
        out += char(0x80 | (c >> 12 & 0x3f));
        out += char(0x80 | (c >> 6 & 0x3f));
        out += char(0x80 | (c & 0x3f));
    }
}

// &#N; &#xN; and the five named XML entities (DOMParser does the same).
std::string unescape(std::string_view text) {
    std::string out;
    for (std::size_t i = 0; i < text.size(); ++i) {
        if (text[i] != '&') {
            out += text[i];
            continue;
        }
        const auto end = text.find(';', i);
        if (end == std::string_view::npos) {
            out += text[i];
            continue;
        }
        const auto name = text.substr(i + 1, end - i - 1);
        if (name.size() > 1 && name[0] == '#') {
            const bool hex = name[1] == 'x' || name[1] == 'X';
            const auto digits = std::string(name.substr(hex ? 2 : 1));
            try {
                put_utf8(out, std::uint32_t(std::stoul(digits, nullptr, hex ? 16 : 10)));
            } catch (const std::exception&) {
                out += std::string(text.substr(i, end - i + 1));
            }
        } else if (name == "amp") out += '&';
        else if (name == "lt") out += '<';
        else if (name == "gt") out += '>';
        else if (name == "quot") out += '"';
        else if (name == "apos") out += '\'';
        else out += std::string(text.substr(i, end - i + 1));
        i = end;
    }
    return out;
}

std::string lower(std::string s) {
    for (auto& c : s) {
        if (c >= 'A' && c <= 'Z') c = char(c - 'A' + 'a');
    }
    return s;
}

} // namespace

std::uint32_t talk_number(std::uint32_t job, int act, int hunger_state) {
    // parseInt(job + ("0" + hungry).slice(-2) + act)
    auto two = "0" + std::to_string(hunger_state);
    two = two.substr(two.size() - 2);
    return std::uint32_t(std::stoul(std::to_string(job) + two + std::to_string(act)));
}

TalkKey split(std::uint32_t data) {
    // parseInt(data.toString().substring(a, b)) || default
    const auto s = std::to_string(data);
    const auto part = [&](std::size_t from, std::size_t count) {
        if (from >= s.size()) return 0;
        return std::stoi(s.substr(from, count));
    };
    TalkKey key;
    key.mob = part(0, 4);
    if (!key.mob) key.mob = 1001;
    key.hunger = part(4, 2);
    key.act = part(6, 1);
    return key;
}

const char* hunger_text(int state) {
    switch (state) {
    case 0: return "hungry";
    case 1: return "bit_hungry";
    case 2: return "noting";
    case 3: return "full";
    case 4: return "so_full";
    default: return "hungry";
    }
}

const char* act_text(int act) {
    switch (act) {
    case feeding: return "feeding";
    case hunting: return "hunting";
    case danger: return "danger";
    case dead: return "dead";
    case normal: return "stand";
    case connect: return "connect";
    case levelup: return "levelup";
    case performance1: return "perfor_1";
    case performance2: return "perfor_2";
    case performance3: return "perfor_3";
    case performance_s: return "perfor_s";
    default: return "stand";
    }
}

void TalkTable::load(std::string_view xml, bool big5) {
    const std::string text = big5 ? from_big5(xml) : std::string(xml);
    std::vector<std::string> path; // open elements below the root
    std::size_t at = 0;
    while (true) {
        const auto open = text.find('<', at);
        if (open == std::string::npos) break;
        const auto close = text.find('>', open);
        if (close == std::string::npos) break;
        const std::string_view tag(text.data() + open + 1, close - open - 1);
        at = close + 1;
        if (tag.empty() || tag[0] == '?' || tag[0] == '!') continue;
        if (tag.back() == '/') continue; // <x/>: nothing inside
        if (tag[0] == '/') {
            if (!path.empty()) path.pop_back();
            continue;
        }
        auto name = std::string(tag.substr(0, tag.find_first_of(" \t\r\n")));
        if (name == "monster_talk_table") continue;
        path.push_back(lower(name));
        if (path.size() == 3) {
            const auto end = text.find('<', at);
            if (end == std::string::npos) break;
            auto line = unescape(std::string_view(text).substr(at, end - at));
            table_[path[0]][path[1]][path[2]].push_back(std::move(line));
            at = end;
        }
    }
}

const std::vector<std::string>* TalkTable::lines(const std::string& mob, const std::string& hunger,
                                                 const std::string& act) const {
    const auto m = table_.find(mob);
    if (m == table_.end()) return nullptr;
    const auto h = m->second.find(hunger);
    if (h == m->second.end()) return nullptr;
    const auto a = h->second.find(act);
    if (a == h->second.end() || a->second.empty()) return nullptr;
    return &a->second;
}

} // namespace pet_talk

bool PetTalk::loyal() const { return pet && pet->known && pet->intimacy > 900; }

int PetTalk::hunger_state() const {
    // getPetHungryState(Session.pet.oldHungry): 0 while unknown.
    return old_hunger_ ? social::pet_hunger_state(*old_hunger_) : 0;
}

void PetTalk::send(int act, double now_ms, bool remember) {
    const auto number = pet_talk::talk_number(pet ? pet->job : 0, act, hunger_state());
    outbox_.push_back(social::encode_pet_act(number));
    traces_.push_back("pet talk -> " + std::to_string(number) + " (" + pet_talk::act_text(act) + ")");
    if (remember) last_talk_ms_ = now_ms;
}

std::optional<std::string> PetTalk::line_for(std::uint32_t data) {
    const auto key = pet_talk::split(data);
    if (key.hunger >= 5 || key.act >= 11) return std::nullopt;
    if (key.mob < 1000 || key.mob >= 4000 || !mob_name) return std::nullopt;
    auto name = mob_name(std::uint32_t(key.mob));
    if (name.empty()) name = mob_name(1001); // MonsterTable[mobId] || MonsterTable[1001]
    if (name.empty()) return std::nullopt;
    const auto* lines = table.lines(name, pet_talk::hunger_text(key.hunger), pet_talk::act_text(key.act));
    if (!lines) return std::nullopt;
    if (!pick) {
        pick = [rng = std::mt19937(std::random_device{}())](int n) mutable {
            return int(std::uniform_int_distribution<int>(0, n - 1)(rng));
        };
    }
    return (*lines)[std::size_t(pick(int(lines->size())))];
}

void PetTalk::observe(std::span<const std::uint8_t> p, double now_ms) {
    using namespace ro::protocol;
    if (p.size() < 2) return;
    if (!pick) {
        pick = [rng = std::mt19937(std::random_device{}())](int n) mutable {
            return int(std::uniform_int_distribution<int>(0, n - 1)(rng));
        };
    }
    try {
        observe_packet(p, now_ms);
    } catch (const std::exception&) {
        // A short packet: main.cpp reports it; nothing to do here.
    }
}

void PetTalk::observe_packet(std::span<const std::uint8_t> p, double now_ms) {
    using namespace ro::protocol;
    switch (packet_id(p)) {
    case zc_notify_act: {
        // Entity.js onEntityAction, attacks (0, 4, 8, 9, 10, 11, 13) by the
        // hero: 3 in 10 to talk (PM_HUNTING), at most once in 10 seconds.
        const auto hit = decode_damage(p);
        switch (hit.type) {
        case dmg_normal: case dmg_endure: case dmg_multi_hit: case dmg_multi_hit_endure:
        case dmg_critical: case dmg_lucky_dodge: case dmg_multi_hit_critical: break;
        default: return;
        }
        if (hit.source != self_aid || !loyal() || !may_talk(now_ms)) return;
        if (pick(10) < 3) send(pet_talk::hunting, now_ms, true);
        return;
    }
    case zc_notify_skill: {
        // Entity.js onEntityUseSkillToAttack: the same, unless dead or sitting.
        const auto hit = decode_skill_hit(p);
        if (hit.source != self_aid || hero_down || !loyal() || !may_talk(now_ms)) return;
        if (pick(10) < 3) send(pet_talk::hunting, now_ms, true);
        return;
    }
    case zc_par_change:
    case zc_longpar_change:
    case zc_longlongpar_change: {
        // Main.js onParameterChange.
        const auto change = decode_parameter(p);
        if (change.id == sp_max_hp) max_hp_ = change.value;
        if (change.id == sp_hp) {
            hp_ = change.value;
            if (max_hp_ > 0 && hp_ * 4 <= max_hp_) {
                traces_.push_back("pet talk: hp " + std::to_string(hp_) + "/" + std::to_string(max_hp_) +
                                  (loyal() ? " (loyal)" : ""));
            }
            // Danger: HP at most a quarter (PM_DANGER, 10 s apart).
            if (max_hp_ > 0 && hp_ * 4 <= max_hp_ && loyal() && may_talk(now_ms)) {
                send(pet_talk::danger, now_ms, true);
            }
            // Died: HP 1 or less (PM_DEAD, no wait).
            if (hp_ <= 1 && loyal()) send(pet_talk::dead, now_ms, true);
        }
        // CLEVEL: PM_LEVELUP on every base level packet.
        if (change.id == sp_base_level && loyal()) send(pet_talk::levelup, now_ms, true);
        return;
    }
    case window_data::zc_property_pet:
        // Pet.js onPetInformation: oldHungry = hungry || nFullness.
        if (p.size() >= 37) {
            const int fullness = le16(p, 29);
            old_hunger_ = hunger_ && *hunger_ ? *hunger_ : fullness;
            hunger_ = fullness;
        }
        return;
    case window_data::zc_changestate_pet:
        // onPetInformationUpdate type 2: oldHungry = hungry.
        if (p.size() >= 11 && p[2] == 2) {
            old_hunger_ = hunger_;
            hunger_ = int(le32(p, 7));
        }
        return;
    case social::zc_pet_act: {
        // Pet.js onPetAction: 5000 and up is a talk number.
        if (p.size() < 10) return;
        const auto gid = le32(p, 2), data = le32(p, 6);
        if (data < 5000) return;
        if (auto line = line_for(data)) {
            traces_.push_back("pet talk <- " + std::to_string(data) + " " + *line);
            talks_.push_back({gid, std::move(*line)});
        } else {
            traces_.push_back("pet talk <- " + std::to_string(data) + " (no line)");
        }
        return;
    }
    default: return;
    }
}
