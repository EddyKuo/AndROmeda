#pragma once

#include <algorithm>
#include <array>
#include <cstddef>
#include <cstdint>
#include <span>

namespace ro::grf_detail {

// Standard DES permutation and S-box values. GRF applies a single zero-key
// round without the Feistel half swap. Format reference: roBrowserLegacy,
// src/Loaders/GameFileDecrypt.js, and rAthena src/common/grfio.cpp.
inline constexpr std::array<unsigned, 64> initial_permutation{
    58, 50, 42, 34, 26, 18, 10, 2, 60, 52, 44, 36, 28, 20, 12, 4,
    62, 54, 46, 38, 30, 22, 14, 6, 64, 56, 48, 40, 32, 24, 16, 8,
    57, 49, 41, 33, 25, 17, 9, 1, 59, 51, 43, 35, 27, 19, 11, 3,
    61, 53, 45, 37, 29, 21, 13, 5, 63, 55, 47, 39, 31, 23, 15, 7,
};
inline constexpr std::array<unsigned, 64> final_permutation{
    40, 8, 48, 16, 56, 24, 64, 32, 39, 7, 47, 15, 55, 23, 63, 31,
    38, 6, 46, 14, 54, 22, 62, 30, 37, 5, 45, 13, 53, 21, 61, 29,
    36, 4, 44, 12, 52, 20, 60, 28, 35, 3, 43, 11, 51, 19, 59, 27,
    34, 2, 42, 10, 50, 18, 58, 26, 33, 1, 41, 9, 49, 17, 57, 25,
};
inline constexpr std::array<unsigned, 32> transposition{
    16, 7, 20, 21, 29, 12, 28, 17, 1, 15, 23, 26, 5, 18, 31, 10,
    2, 8, 24, 14, 32, 27, 3, 9, 19, 13, 30, 6, 22, 11, 4, 25,
};
inline constexpr std::array<std::array<unsigned, 64>, 4> substitutions{{
    {
        0xef, 0x03, 0x41, 0xfd, 0xd8, 0x74, 0x1e, 0x47, 0x26, 0xef, 0xfb, 0x22, 0xb3, 0xd8, 0x84, 0x1e,
        0x39, 0xac, 0xa7, 0x60, 0x62, 0xc1, 0xcd, 0xba, 0x5c, 0x96, 0x90, 0x59, 0x05, 0x3b, 0x7a, 0x85,
        0x40, 0xfd, 0x1e, 0xc8, 0xe7, 0x8a, 0x8b, 0x21, 0xda, 0x43, 0x64, 0x9f, 0x2d, 0x14, 0xb1, 0x72,
        0xf5, 0x5b, 0xc8, 0xb6, 0x9c, 0x37, 0x76, 0xec, 0x39, 0xa0, 0xa3, 0x05, 0x52, 0x6e, 0x0f, 0xd9,
    },
    {
        0xa7, 0xdd, 0x0d, 0x78, 0x9e, 0x0b, 0xe3, 0x95, 0x60, 0x36, 0x36, 0x4f, 0xf9, 0x60, 0x5a, 0xa3,
        0x11, 0x24, 0xd2, 0x87, 0xc8, 0x52, 0x75, 0xec, 0xbb, 0xc1, 0x4c, 0xba, 0x24, 0xfe, 0x8f, 0x19,
        0xda, 0x13, 0x66, 0xaf, 0x49, 0xd0, 0x90, 0x06, 0x8c, 0x6a, 0xfb, 0x91, 0x37, 0x8d, 0x0d, 0x78,
        0xbf, 0x49, 0x11, 0xf4, 0x23, 0xe5, 0xce, 0x3b, 0x55, 0xbc, 0xa2, 0x57, 0xe8, 0x22, 0x74, 0xce,
    },
    {
        0x2c, 0xea, 0xc1, 0xbf, 0x4a, 0x24, 0x1f, 0xc2, 0x79, 0x47, 0xa2, 0x7c, 0xb6, 0xd9, 0x68, 0x15,
        0x80, 0x56, 0x5d, 0x01, 0x33, 0xfd, 0xf4, 0xae, 0xde, 0x30, 0x07, 0x9b, 0xe5, 0x83, 0x9b, 0x68,
        0x49, 0xb4, 0x2e, 0x83, 0x1f, 0xc2, 0xb5, 0x7c, 0xa2, 0x19, 0xd8, 0xe5, 0x7c, 0x2f, 0x83, 0xda,
        0xf7, 0x6b, 0x90, 0xfe, 0xc4, 0x01, 0x5a, 0x97, 0x61, 0xa6, 0x3d, 0x40, 0x0b, 0x58, 0xe6, 0x3d,
    },
    {
        0x4d, 0xd1, 0xb2, 0x0f, 0x28, 0xbd, 0xe4, 0x78, 0xf6, 0x4a, 0x0f, 0x93, 0x8b, 0x17, 0xd1, 0xa4,
        0x3a, 0xec, 0xc9, 0x35, 0x93, 0x56, 0x7e, 0xcb, 0x55, 0x20, 0xa0, 0xfe, 0x6c, 0x89, 0x17, 0x62,
        0x17, 0x62, 0x4b, 0xb1, 0xb4, 0xde, 0xd1, 0x87, 0xc9, 0x14, 0x3c, 0x4a, 0x7e, 0xa8, 0xe2, 0x7d,
        0xa0, 0x9f, 0xf6, 0x5c, 0x6a, 0x09, 0x8d, 0xf0, 0x0f, 0xe3, 0x53, 0x25, 0x95, 0x36, 0x28, 0xcb,
    },
}};

template<std::size_t N>
inline std::uint64_t permute(std::uint64_t value, unsigned input_bits,
                             const std::array<unsigned, N>& table) {
    std::uint64_t result = 0;
    for (const auto bit : table) result = (result << 1) | ((value >> (input_bits - bit)) & 1);
    return result;
}

inline void decode_block(std::span<std::byte, 8> block) {
    std::uint64_t value = 0;
    for (auto byte : block) value = (value << 8) | std::to_integer<unsigned>(byte);
    value = permute(value, 64, initial_permutation);
    constexpr std::array<unsigned, 48> expansion{
        32, 1, 2, 3, 4, 5, 4, 5, 6, 7, 8, 9, 8, 9, 10, 11,
        12, 13, 12, 13, 14, 15, 16, 17, 16, 17, 18, 19, 20, 21, 20, 21,
        22, 23, 24, 25, 24, 25, 26, 27, 28, 29, 28, 29, 30, 31, 32, 1,
    };
    const auto expanded = permute(value, 32, expansion);
    std::uint32_t combined = 0;
    for (unsigned i = 0; i < 4; ++i) {
        const auto high = (expanded >> (42 - 12 * i)) & 63;
        const auto low = (expanded >> (36 - 12 * i)) & 63;
        combined = (combined << 8) |
                   (substitutions[i][high] & 0xf0) | (substitutions[i][low] & 0x0f);
    }
    value ^= permute(combined, 32, transposition) << 32;
    value = permute(value, 64, final_permutation);
    for (unsigned i = 0; i < block.size(); ++i) {
        block[i] = std::byte((value >> (56 - 8 * i)) & 0xff);
    }
}

inline void decode_name(std::span<std::byte> name) {
    for (std::size_t i = 0; i + 8 <= name.size(); i += 8) {
        auto block = name.subspan(i).first<8>();
        for (auto& b : block) {
            const auto value = std::to_integer<unsigned>(b);
            b = std::byte(((value << 4) | (value >> 4)) & 0xff);
        }
        decode_block(block);
    }
}

inline void unshuffle(std::span<std::byte, 8> block) {
    const std::array order{3u, 4u, 6u, 0u, 1u, 2u, 5u};
    std::array<std::byte, 7> original{};
    std::copy_n(block.begin(), original.size(), original.begin());
    for (unsigned i = 0; i < order.size(); ++i) block[i] = original[order[i]];
    constexpr std::array substitutions{0x00, 0x2b, 0x6c, 0x80, 0x01, 0x68, 0x48, 0x77,
                                       0x60, 0xff, 0xb9, 0xc0, 0xfe, 0xeb};
    const auto found = std::ranges::find(substitutions, std::to_integer<int>(block[7]));
    if (found != substitutions.end()) block[7] = std::byte(substitutions[(found - substitutions.begin()) ^ 1]);
}

inline void decode_body(std::span<std::byte> data, std::uint32_t packed_size, bool mixed) {
    const auto blocks = data.size() / 8;
    const auto header_blocks = std::min(blocks, std::size_t{20});
    for (std::size_t i = 0; i < header_blocks; ++i) decode_block(data.subspan(i * 8).first<8>());
    if (!mixed) return;

    unsigned digits = 1;
    for (auto size = packed_size; size >= 10; size /= 10) ++digits;
    const auto cycle = digits < 3 ? 1 : digits < 5 ? digits + 1 : digits < 7 ? digits + 9 : digits + 15;
    unsigned plain = 0;
    for (std::size_t i = header_blocks; i < blocks; ++i) {
        auto block = data.subspan(i * 8).first<8>();
        if (i % cycle == 0) {
            decode_block(block);
        } else {
            if (plain != 0 && plain % 7 == 0) unshuffle(block);
            ++plain;
        }
    }
}

} // namespace ro::grf_detail
