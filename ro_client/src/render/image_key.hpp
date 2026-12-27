#pragma once

#include <compare>
#include <cstddef>
#include <cstdint>
#include <cstring>

#if defined(_M_X64) || defined(__SSE2__)
#define RO_IMAGE_SUM_SSE2 1
#include <emmintrin.h>
#endif

// What tells two pictures apart: their size and a 64-bit sum of all their
// pixels. The windows and sprites are drawn from images that come and go, often
// at the address of the one before, so an address says nothing about the
// content. Two different pictures get the same sum about once in 10^19 pairs.
struct ImageKey {
    std::uint64_t sum = 0;
    unsigned width = 0, height = 0;
    int variant = 0; // how it is filtered
    auto operator<=>(const ImageKey&) const = default;
};

namespace image_key_detail {

inline constexpr std::uint64_t odd = 0x9E3779B97F4A7C15ull, mix = 0xD6E8FEB86659FD93ull;
inline constexpr std::uint64_t keys[8]{0xb8fe6c3923a44bbeull, 0x7c01812cf721ad1cull, 0xded46de9839097dbull, 0x7240a4a4b7b3671full,
                                       0xcb79e64eccc0e578ull, 0x825ad07dccff7221ull, 0xb8084674f743248eull, 0xe03590e6813a264cull};

// Eight lanes of 64 bytes. What a lane has so far goes into the product of the
// next word's halves, so that the order counts over any distance; with the lane
// only turned and added to, what moved by 4 KiB looked the same.
inline void stripe_plain(std::uint64_t (&lanes)[8], const unsigned char* at) {
    for (int i = 0; i < 8; ++i) {
        std::uint64_t word = 0;
        std::memcpy(&word, at + i * 8, 8);
        const std::uint64_t keyed = word ^ lanes[i] ^ keys[i];
        lanes[i] = (keyed << 29 | keyed >> 35) + (keyed & 0xffffffffu) * (keyed >> 32);
    }
}

inline void stripes(std::uint64_t (&lanes)[8], const unsigned char* at, std::size_t count) {
#ifdef RO_IMAGE_SUM_SSE2 // the same, two lanes at a time
    __m128i lane[4], key[4];
    for (int i = 0; i < 4; ++i) {
        lane[i] = _mm_loadu_si128(reinterpret_cast<const __m128i*>(lanes + i * 2));
        key[i] = _mm_loadu_si128(reinterpret_cast<const __m128i*>(keys + i * 2));
    }
    for (; count; --count, at += 64) {
        for (int i = 0; i < 4; ++i) {
            const __m128i word = _mm_loadu_si128(reinterpret_cast<const __m128i*>(at + i * 16));
            const __m128i keyed = _mm_xor_si128(_mm_xor_si128(word, lane[i]), key[i]);
            const __m128i turned = _mm_or_si128(_mm_slli_epi64(keyed, 29), _mm_srli_epi64(keyed, 35));
            lane[i] = _mm_add_epi64(turned, _mm_mul_epu32(keyed, _mm_srli_epi64(keyed, 32)));
        }
    }
    for (int i = 0; i < 4; ++i) _mm_storeu_si128(reinterpret_cast<__m128i*>(lanes + i * 2), lane[i]);
#else
    for (; count; --count, at += 64) stripe_plain(lanes, at);
#endif
}

} // namespace image_key_detail

// So fast that it costs far less than the upload it saves.
[[nodiscard]] inline std::uint64_t image_sum(const void* data, std::size_t size) {
    using namespace image_key_detail;
    std::uint64_t lanes[8];
    for (int i = 0; i < 8; ++i) lanes[i] = odd * std::uint64_t(2 * i + 1);
    const auto* at = static_cast<const unsigned char*>(data);
    stripes(lanes, at, size / 64);
    if (const std::size_t left = size % 64) {
        unsigned char rest[64]{};
        std::memcpy(rest, at + (size - left), left);
        stripes(lanes, rest, 1);
    }
    std::uint64_t sum = size * mix;
    for (const auto lane : lanes) {
        sum = (sum ^ lane ^ lane >> 31) * mix;
        sum ^= sum >> 32;
    }
    return sum;
}
