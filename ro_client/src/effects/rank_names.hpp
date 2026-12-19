#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// Character names by character ID (roBrowserLegacy
// src/DB/System/OwnerNameResolver.js getNameByGID): CZ_REQNAME_BYGID asks,
// ZC_ACK_REQNAME_BYGID2 answers. Used here for the /blacksmith, /alchemist
// and /taekwon rankings (Main.js onRank waits for the names, 5 s at most,
// then onRankDisplay prints them; a name not back by then shows "None").
//
// CZ_REQNAME_BYGID at PACKETVER 20260219: clif_parse_SolveCharName is
// registered at 0x00a2 (14), 0x0369 (6), 0x0884 (6) and 0x094c (6) in the
// compiled rathena packet table (clif_packetdb.hpp + clif_shuffle.hpp, last
// definition wins); 0x0369 is used, character ID at offset 2.
// ZC_ACK_REQNAME_BYGID 0x0af7 (rathena packets.hpp, PACKETVER >= 20180221):
// flag.W (3 found, 2 not) CID.L name.24B, 32 bytes.
namespace rank_names {
inline constexpr std::uint16_t cz_reqname_bygid = 0x0369, zc_ack_reqname_bygid = 0x0af7, zc_ack_ranking2 = 0x0af6;
[[nodiscard]] ro::protocol::Bytes encode_reqname_bygid(std::uint32_t char_id);
} // namespace rank_names

class CharNames {
public:
    // A known name, if any.
    [[nodiscard]] const std::string* find(std::uint32_t char_id) const;
    // Asks the server unless the name is known or a request is under 8 s
    // old (OwnerNameResolver ttl).
    void request(std::uint32_t char_id, double now_ms);
    [[nodiscard]] bool pending(std::uint32_t char_id) const { return asked_.contains(char_id); }
    // ZC_ACK_REQNAME_BYGID2: stores the name. Returns true when this cache
    // asked for it (the packet is then consumed; others are left for any
    // other reader, such as the item maker names).
    bool observe(std::span<const std::uint8_t> packet);
    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }

private:
    std::map<std::uint32_t, std::string> names_;
    std::map<std::uint32_t, double> asked_;
    std::vector<ro::protocol::Bytes> outbox_;
};

class RankNames {
public:
    // ZC_ACK_RANKING2 (consumed: its lines come out of tick()), and
    // ZC_ACK_REQNAME_BYGID2 answers to our requests.
    bool handle(std::span<const std::uint8_t> packet, double now_ms);
    // Prints a waiting ranking once all names are in or 5 s have passed.
    void tick(double now_ms);

    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    std::vector<ro::protocol::Bytes> take_outbox() { return names.take_outbox(); }

    CharNames names;
    // msgstringtable rows (main.cpp's Online::messages).
    const std::vector<std::string>* messages = nullptr;

private:
    [[nodiscard]] std::string msg(std::size_t id, const char* fallback) const;
    void print(double now_ms);
    struct Board {
        std::uint16_t type = 0;
        std::uint32_t ids[10]{}, points[10]{};
        double since_ms = 0;
    };
    std::optional<Board> board_;
    std::vector<Notice> notices_;
};
