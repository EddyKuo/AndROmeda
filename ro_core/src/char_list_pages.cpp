// final-polish: HC_CHARLIST_NOTIFY and the character pages it asks for
// (docs/9-archive/94-client-features/final-polish.md §4).
//
// rathena sends HC_ACCEPT_ENTER2, HC_ACCEPT_ENTER and then
// HC_CHARLIST_NOTIFY with the page count max(char_slots / 3, 1)
// (rathena/src/char/char_clif.cpp chclif_mmo_char_send, chclif_charlist_notify).
// roBrowserLegacy src/Engine/CharEngine.js onCharListNotify answers with
// CH_CHARLIST_REQ max(TotalCnt, 1) times; every request gets an
// HC_ACK_CHARINFO_PER_PAGE with the characters (chclif_parse_req_charlist ->
// chclif_mmo_send099d, 0x0b72 at this PACKETVER), which onCharacterListChunk
// adds slot by slot (CharSelectCommon.js addCharacter: _slots[CharNum]).
#include "ro/char_select.hpp"

#include <algorithm>
#include <string>

namespace ro::protocol {

std::uint32_t decode_charlist_notify(std::span<const std::uint8_t> p) {
    // review C3: a short packet is an error, not "no pages".
    if (p.size() < 6) throw ProtocolError("HC_CHARLIST_NOTIFY shorter than 6 bytes");
    return std::uint32_t(p[2]) | std::uint32_t(p[3]) << 8 | std::uint32_t(p[4]) << 16 | std::uint32_t(p[5]) << 24;
}

std::uint32_t charlist_page_requests(std::uint32_t total) {
    // review C1: the count comes from the packet. rathena sends
    // max(char_slots / 3, 1) with char_slots <= MAX_CHARS, whose comment says
    // "Max value tested was 265" (rathena/src/common/mmo.hpp), so 88 pages at
    // most; 96 leaves room without letting a broken packet ask for billions.
    constexpr std::uint32_t most = 96;
    return std::clamp<std::uint32_t>(total, 1, most);
}

Bytes charinfo_page_as_list(std::span<const std::uint8_t> p) {
    // HC_ACK_CHARINFO_PER_PAGE: id, length, CHARACTER_INFO[] (rathena
    // src/common/packets.hpp). Re-wrapped as an HC_ACCEPT_ENTER (27-byte
    // header) so the list decoders read the records with the same offsets.
    constexpr std::size_t page_header = 4, list_header = 27;
    // review C3: the declared length must hold whole records and fit the packet.
    if (p.size() < page_header) throw ProtocolError("HC_ACK_CHARINFO_PER_PAGE shorter than 4 bytes");
    const std::size_t length = std::size_t(p[2] | p[3] << 8);
    if (length < page_header || length > p.size() || (length - page_header) % character_info_size) {
        throw ProtocolError("HC_ACK_CHARINFO_PER_PAGE length " + std::to_string(length) +
                            " does not hold whole characters");
    }
    const std::size_t count = (length - page_header) / character_info_size;
    Bytes list(list_header + count * character_info_size, 0);
    list[0] = std::uint8_t(hc_accept_enter);
    list[1] = std::uint8_t(hc_accept_enter >> 8);
    list[2] = std::uint8_t(list.size());
    list[3] = std::uint8_t(list.size() >> 8);
    if (count) std::copy_n(p.begin() + page_header, count * character_info_size, list.begin() + list_header);
    return list;
}

} // namespace ro::protocol
