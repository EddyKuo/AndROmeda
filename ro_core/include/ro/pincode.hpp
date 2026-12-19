#pragma once

// Char-server PIN code ("second password") packets and their digit
// scrambling, for PACKETVER 20260219.
//
// Packet layouts: rathena/src/common/packets.hpp (PACKET_CH_SECOND_PASSWD_ACK
// 0x08b8, PACKET_HC_SECOND_PASSWD_LOGIN 0x08b9, PACKET_CH_MAKE_SECOND_PASSWD
// 0x08ba, PACKET_CH_EDIT_SECOND_PASSWD 0x08be, PACKET_CH_AVAILABLE_SECOND_PASSWD
// 0x08c5). The char server's packets are not shuffled per PACKETVER.
// States: rathena/src/char/char.hpp enum pincode_state and
// rathena/src/char/char_clif.cpp chclif_pincode_sendstate.
// Scrambling: rathena/src/char/char.cpp char_pincode_decrypt and
// roBrowserLegacy/src/UI/Components/PincodeWindow/PincodeWindow.js
// generateKeypad / encryptPincode.

#include "ro/protocol.hpp"

#include <array>
#include <cstdint>
#include <optional>
#include <string>
#include <string_view>

namespace ro::protocol {

inline constexpr std::uint16_t ch_second_passwd_ack = 0x08b8;       // check the PIN
inline constexpr std::uint16_t ch_make_second_passwd = 0x08ba;      // set the first PIN
inline constexpr std::uint16_t ch_edit_second_passwd = 0x08be;      // change the PIN
inline constexpr std::uint16_t ch_available_second_passwd = 0x08c5; // ask for the PIN window

inline constexpr std::size_t pincode_length = 4; // rathena PINCODE_LENGTH

// HC_SECOND_PASSWD_LOGIN.result as rathena sends it at PACKETVER >= 20180124
// (PINCODE_PASSED == PINCODE_OK there; 7 is the passed state of older
// clients, which roBrowserLegacy CharEngine.js also treats as passed).
enum class PincodeStep : std::uint16_t {
    passed = 0,     // correct, or the feature is off
    ask = 1,        // send CH_SECOND_PASSWD_ACK
    not_set = 2,    // send CH_MAKE_SECOND_PASSWD
    expired = 3,    // send CH_EDIT_SECOND_PASSWD (old and new)
    create = 4,     // PINCODE_NEW: send CH_MAKE_SECOND_PASSWD
    illegal = 5,    // the new PIN is not allowed (repeated / sequential digits)
    kssn = 6,       // not used by rathena
    passed_old = 7, // old clients' passed state
    wrong = 8,      // the PIN was wrong
};

// The digit each key stands for after the seed's shuffle: rathena turns a
// sent digit d back into tab[d]; keypad is tab's inverse, so the client
// sends keypad[digit] (roBrowserLegacy generateKeypad).
[[nodiscard]] std::array<std::uint8_t, 10> pincode_table(std::uint32_t seed);
[[nodiscard]] std::array<std::uint8_t, 10> pincode_keypad(std::uint32_t seed);

// The four digits as they go on the wire for this seed, or nothing when pin
// is not exactly four ASCII digits.
[[nodiscard]] std::optional<std::string> encrypt_pincode(std::string_view pin, std::uint32_t seed);
// What rathena's char_pincode_decrypt makes of the wire digits (tests).
[[nodiscard]] std::optional<std::string> decrypt_pincode(std::string_view wire, std::uint32_t seed);

// The packets; pin arguments are the plain digits (encrypted here with the
// seed of the latest HC_SECOND_PASSWD_LOGIN). Throw ProtocolError on a bad PIN.
[[nodiscard]] Bytes encode_pincode_check(std::uint32_t account_id, std::string_view pin, std::uint32_t seed);
[[nodiscard]] Bytes encode_pincode_set(std::uint32_t account_id, std::string_view pin, std::uint32_t seed);
[[nodiscard]] Bytes encode_pincode_change(std::uint32_t account_id, std::string_view old_pin, std::string_view new_pin,
                                          std::uint32_t seed);
[[nodiscard]] Bytes encode_pincode_window_request(std::uint32_t account_id);

// A readable line for a state (roBrowserLegacy CharEngine.js onPincodeCheckSuccess
// comments; msgstringtable numbers are not used here).
[[nodiscard]] std::string pincode_step_text(std::uint16_t result);

} // namespace ro::protocol
