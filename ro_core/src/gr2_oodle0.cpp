// Granny compression type 1 ("Oodle0"): three runs of an LZ stream coded with
// an arithmetic coder and adaptive escape models. Ported from rustnarok-client
// src/gr2/oodle0.rs (MIT OR Apache-2.0); the line numbers below are that
// file's. Unsigned 16-bit arithmetic wraps as the Rust wrapping_* calls do.
#include "gr2_coder.hpp"

#include "ro/gr2.hpp"

#include <algorithm>
#include <limits>
#include <stdexcept>
#include <string>

namespace ro::gr2 {
namespace detail {
namespace {

[[noreturn]] void bad(const char* what) { throw std::runtime_error(std::string("gr2 oodle0: ") + what); }

// Model sizes come from 9- and 23-bit fields; the alphabets rustnarok saw are
// at most 512 slots (oodle0.rs line 10). A cap keeps a corrupt header from
// asking for gigabytes (inference: 65536 is far above any real model).
constexpr std::size_t max_slots = 0x10000;

} // namespace

// oodle0.rs Model::new, lines 33-38.
Model::Model(std::size_t max) : max_count(max) {
    if (max > max_slots) bad("model too large");
    f.assign(max + 2, 0);
    symbols.assign(max + 2, 0);
    layout(max + 1);
    add(0, 0x30003);
}

// oodle0.rs Model::layout, lines 41-60: the group size (a power of two) that
// makes the last group the smallest, for n slots.
void Model::layout(std::size_t n) {
    if (n < 6) {
        shift_ = 15, last_group_ = 0;
        return;
    }
    std::size_t best = std::numeric_limits<std::size_t>::max();
    std::uint32_t best_shift = 0;
    for (std::uint32_t shift = 0; shift < 16; ++shift) {
        const std::size_t size = std::size_t(1) << shift;
        const std::size_t groups = std::min<std::size_t>((n + size - 1) / size, 16);
        const std::size_t last = std::max(n - (groups - 1) * size, size);
        if (last < best) best = last, best_shift = shift;
        if (size > n) break;
    }
    shift_ = best_shift;
    last_group_ = std::size_t(15) << best_shift;
}

// oodle0.rs Model::add, lines 64-80.
void Model::add(std::size_t slot, std::uint32_t delta) {
    const auto low = std::uint16_t(delta), high = std::uint16_t(delta >> 16);
    if (slot >= last_group_) {
        sums_[15] = std::uint16_t(sums_[15] + low);
    } else {
        std::size_t group = slot >> shift_;
        if (group & 1) {
            sums_[group] = std::uint16_t(sums_[group] + low);
            ++group;
        }
        for (std::size_t pair = group / 2; pair < 8; ++pair) {
            sums_[2 * pair] = std::uint16_t(sums_[2 * pair] + low);
            sums_[2 * pair + 1] = std::uint16_t(sums_[2 * pair + 1] + high);
        }
    }
    if (slot >= f.size()) bad("slot");
    f[slot] = std::uint16_t(f[slot] + low);
}

// oodle0.rs Model::find, lines 87-108.
std::optional<std::pair<std::size_t, std::uint16_t>> Model::find(std::uint16_t target) {
    std::size_t group = 15;
    for (std::size_t g = 0; g < 15; ++g) {
        if (target < sums_[g]) {
            group = g;
            break;
        }
    }
    const std::uint16_t start = group == 0 ? 0 : sums_[group - 1];
    for (std::size_t g = group; g < 16; ++g) sums_[g] = std::uint16_t(sums_[g] + 1);
    std::size_t slot = group == 0 ? 0 : group == 15 ? last_group_ : group << shift_;
    std::uint16_t sum = start;
    for (;;) {
        if (slot >= f.size()) return std::nullopt;
        const auto next = std::uint16_t(sum + f[slot]);
        if (target < next) return std::pair{slot, sum};
        sum = next;
        ++slot;
    }
}

std::size_t Model::group_of(std::size_t slot) const { return slot < last_group_ ? slot >> shift_ : 15; }

// oodle0.rs Model::rescale, lines 115-163: halves every count, drops the slots
// that reach 0, moves the biggest to the start of the last group, sums again.
void Model::rescale() {
    layout(count + 1);
    std::array<std::int32_t, 16> tmp{};
    f[0] >>= 1;
    tmp[group_of(0)] = f[0];
    std::uint16_t best = 0;
    std::size_t best_slot = 0, slot = 1;
    while (slot <= count) {
        bool dropped_last = false;
        while (f[slot] <= 1) {
            if (slot >= count) {
                f[slot] = 0;
                --count;
                dropped_last = true;
                break;
            }
            f[slot] = f[count];
            f[count] = 0;
            symbols[slot] = symbols[count];
            --count;
        }
        if (dropped_last) break;
        f[slot] >>= 1;
        const auto value = f[slot];
        if (value > best) best = value, best_slot = slot;
        tmp[group_of(slot)] += value;
        ++slot;
    }
    if (best != 0) {
        const std::size_t target =
            std::max<std::size_t>(count < last_group_ ? (count >> shift_) << shift_ : last_group_, 1);
        if (best_slot != target && target < f.size()) {
            const auto moved = f[best_slot], other = f[target];
            f[target] = moved;
            tmp[group_of(target)] += std::int32_t(moved) - std::int32_t(other);
            tmp[group_of(best_slot)] += std::int32_t(other) - std::int32_t(moved);
            f[best_slot] = other;
            std::swap(symbols[best_slot], symbols[target]);
        }
    }
    if (count != max_count && f[0] == 0) {
        f[0] = 2;
        tmp[group_of(0)] += 2;
    }
    std::int32_t sum = 0;
    for (std::size_t group = 0; group < 16; ++group) {
        sum = (sum + tmp[group]) & 0xffff;
        sums_[group] = std::uint16_t(sum);
    }
}

namespace {

std::uint32_t reverse_bits(std::uint32_t v) {
    std::uint32_t out = 0;
    for (int i = 0; i < 32; ++i) out = (out << 1) | ((v >> i) & 1);
    return out;
}

} // namespace

// oodle0.rs Coder::new, lines 204-212: the first 31 bits, the first one the
// most significant; the 32nd is the next bit.
Coder::Coder(std::span<const std::uint8_t> words) : words_(words) {
    const auto first = word();
    value_ = reverse_bits(first & 0x7fffffff) >> 1;
    buffer_ = first >> 31;
    left_ = 1;
}

std::uint32_t Coder::word() {
    std::uint32_t w = 0;
    if (next_ + 4 <= words_.size()) {
        w = std::uint32_t(words_[next_]) | std::uint32_t(words_[next_ + 1]) << 8 |
            std::uint32_t(words_[next_ + 2]) << 16 | std::uint32_t(words_[next_ + 3]) << 24;
    }
    next_ += 4;
    return w;
}

std::uint32_t Coder::bit() {
    if (left_ == 0) {
        const auto w = word();
        buffer_ = w >> 1;
        left_ = 31;
        return w & 1;
    }
    const auto b = buffer_ & 1;
    buffer_ >>= 1;
    --left_;
    return b;
}

// oodle0.rs Coder::narrow, lines 233-252.
bool Coder::narrow(std::uint32_t start, std::uint32_t freq, std::uint32_t total) {
    if (total == 0) return false;
    const std::uint64_t range = std::uint64_t(std::uint32_t(high_ - low_)) + 1;
    std::uint32_t high = std::uint32_t(std::uint64_t(low_) + range * (std::uint64_t(start) + freq) / total - 1);
    std::uint32_t low = std::uint32_t(std::uint64_t(low_) + range * start / total);
    while (((low ^ high) & 0x40000000) == 0) {
        low <<= 1;
        high = high << 1 | 1;
        value_ = value_ << 1 | bit();
    }
    while ((low & 0x20000000) != 0 && (high & 0x20000000) == 0) {
        low = (low & 0x1fffffff) << 1;
        high = high << 1 | 0x40000001;
        value_ = (value_ ^ 0x20000000) << 1 | bit();
    }
    low_ = low & 0x7fffffff, high_ = high & 0x7fffffff, value_ &= 0x7fffffff;
    return true;
}

// oodle0.rs Coder::target, lines 255-259.
std::optional<std::uint64_t> Coder::target(std::uint32_t total) const {
    if (high_ < low_ || value_ < low_) return std::nullopt;
    const std::uint64_t range = std::uint64_t(high_ - low_) + 1, offset = std::uint64_t(value_ - low_) + 1;
    const std::uint64_t top = std::uint64_t(total) * offset;
    if (top == 0) return std::nullopt;
    return (top - 1) / range;
}

// oodle0.rs Coder::uniform, lines 262-266. A symbol past n only comes from a
// corrupt stream (the code value left the range); refused here.
std::optional<std::uint32_t> Coder::uniform(std::uint32_t n) {
    const auto t = target(n);
    if (!t || *t >= n) return std::nullopt;
    const auto symbol = std::uint32_t(*t);
    if (!narrow(symbol, 1, n)) return std::nullopt;
    return symbol;
}

// oodle0.rs Coder::symbol, lines 269-290.
std::optional<Coder::Symbol> Coder::symbol(Model& model) {
    if (model.total() >= 0x4000) model.rescale();
    const auto t = target(model.total());
    if (!t) return std::nullopt;
    const auto found = model.find(std::uint16_t(*t));
    if (!found) return std::nullopt;
    const auto [slot, start] = *found;
    const auto freq = model.f[slot];
    if (!narrow(start, freq, (std::uint32_t(model.total()) - 1) & 0xffff)) return std::nullopt;
    model.f[slot] = std::uint16_t(model.f[slot] + 1);
    if (slot != 0) return Symbol{true, model.symbols[slot], 0};
    ++model.count;
    if (model.count > model.max_count) return std::nullopt;
    model.add(model.count, 0x20002);
    if (model.count == model.max_count) {
        const auto minus = std::uint32_t(std::uint16_t(-model.f[0]));
        model.add(0, minus << 16 | minus);
    }
    return Symbol{false, 0, model.count};
}

// oodle0.rs Coder::read, lines 293-303.
std::optional<std::uint16_t> Coder::read(Model& model, std::uint32_t n) {
    const auto got = symbol(model);
    if (!got) return std::nullopt;
    if (got->known) return got->value;
    const auto value = uniform(n);
    if (!value) return std::nullopt;
    model.symbols[got->slot] = std::uint16_t(*value);
    return std::uint16_t(*value);
}

} // namespace detail

// oodle0.rs decompress, lines 310-358: data holds three parameter sets of
// three u32, then the coded bits; the three runs end at the stops.
std::vector<std::uint8_t> decompress_oodle0(std::span<const std::uint8_t> data, std::array<std::size_t, 3> stops) {
    using detail::Model;
    if (data.size() < 40 || stops[0] > stops[1] || stops[1] > stops[2]) {
        throw std::runtime_error("gr2 oodle0: short stream");
    }
    if (stops[2] > max_section_bytes) throw std::runtime_error("gr2 oodle0: section too large");
    // Match lengths of the length classes above 60 (oodle0.rs line 307).
    constexpr std::size_t long_matches[4]{128, 192, 256, 512};
    std::vector<std::uint8_t> out;
    out.reserve(stops[2] + 512);
    detail::Coder coder(data.subspan(36));
    const auto fail = [](const char* what) { throw std::runtime_error(std::string("gr2 oodle0: ") + what); };
    for (std::size_t set = 0; set < 3; ++set) {
        const auto word = [&](std::size_t index) {
            const auto at = set * 12 + index * 4;
            return std::uint32_t(data[at]) | std::uint32_t(data[at + 1]) << 8 | std::uint32_t(data[at + 2]) << 16 |
                   std::uint32_t(data[at + 3]) << 24;
        };
        const auto p0 = word(0), p1 = word(1), p2 = word(2);
        const std::uint32_t literals = p0 & 0x1ff;
        const std::size_t distance = p0 >> 9;
        const auto low_range = std::uint32_t(std::min<std::size_t>(distance, 4));
        Model literal_model(p1 & 0x1ff);
        std::vector<Model> length_models;
        length_models.reserve(65);
        for (std::size_t c = 0; c < 65; ++c) {
            length_models.emplace_back((p2 >> (24 - 8 * std::min<std::size_t>(c / 16, 3))) & 0xff);
        }
        Model low_model(low_range);
        Model high_model(p1 >> 9);
        std::size_t klass = 0, produced = 0;
        while (out.size() < stops[set]) {
            const auto length_class = coder.read(length_models[klass], 65);
            if (!length_class || *length_class > 64) fail("length class");
            klass = *length_class;
            if (klass == 0) {
                const auto byte = coder.read(literal_model, literals);
                if (!byte) fail("literal");
                out.push_back(std::uint8_t(*byte));
                ++produced;
                continue;
            }
            const std::size_t length = klass < 0x3d ? klass + 1 : long_matches[klass - 0x3d];
            const auto low = coder.read(low_model, low_range);
            if (!low) fail("distance");
            const auto high = coder.read(high_model, std::uint32_t((std::min(distance, produced) >> 2) + 1));
            if (!high) fail("distance");
            produced += length;
            const std::size_t back = 4 * std::size_t(*high) + *low + 1;
            if (back > out.size()) fail("match before the start");
            if (out.size() + length > stops[2] + 512) fail("run past the end");
            for (std::size_t i = 0; i < length; ++i) out.push_back(out[out.size() - back]);
        }
    }
    if (out.size() != stops[2]) fail("run past the end");
    return out;
}

} // namespace ro::gr2
