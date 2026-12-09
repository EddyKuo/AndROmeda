// Granny texture encoding 3: a wavelet image coder. The picture is cut into
// planes (luma, two colour differences, optional alpha), each a 4-level 9/7
// wavelet whose bands use the same arithmetic coder and adaptive models as the
// compressed sections. Pictures of 256 pixels or fewer are plain RGBA.
// Ported from rustnarok-client src/gr2/bink.rs (MIT OR Apache-2.0); the line
// numbers below are that file's. Integer arithmetic that wraps in the Rust
// release build (wrapping_* or i16 casts) is done on uint32_t here.
#include "gr2_coder.hpp"

#include "ro/gr2.hpp"

#include <algorithm>
#include <cstdlib>
#include <stdexcept>
#include <string>

namespace ro::gr2 {
namespace {

using detail::Coder;
using detail::Model;

[[noreturn]] void bad(const char* what) { throw std::runtime_error(std::string("gr2 texture: ") + what); }

std::int32_t wrap_add(std::int32_t a, std::int32_t b) { return std::int32_t(std::uint32_t(a) + std::uint32_t(b)); }
std::int32_t wrap_sub(std::int32_t a, std::int32_t b) { return std::int32_t(std::uint32_t(a) - std::uint32_t(b)); }
std::int32_t wrap_mul(std::int32_t a, std::int32_t b) { return std::int32_t(std::uint32_t(a) * std::uint32_t(b)); }

std::int64_t abs64(std::int64_t v) { return v < 0 ? -v : v; }

// The raw bit stream, least significant bit first from little-endian words
// (bink.rs struct Bits, lines 25-57).
class Bits {
public:
    explicit Bits(std::span<const std::uint8_t> data) : data_(data) {}
    // The next n (1..16) bits.
    std::uint32_t read(std::uint32_t n) {
        const std::uint32_t mask = (1u << n) - 1;
        if (left_ >= n) {
            const auto value = buffer_ & mask;
            buffer_ >>= n;
            left_ -= n;
            return value;
        }
        const auto w = word();
        const auto value = ((left_ < 32 ? w << left_ : 0) | buffer_) & mask;
        buffer_ = w >> (n - left_);
        left_ += 32 - n;
        return value;
    }

private:
    std::uint32_t word() {
        std::uint32_t w = 0;
        if (next_ + 4 <= data_.size()) {
            w = std::uint32_t(data_[next_]) | std::uint32_t(data_[next_ + 1]) << 8 |
                std::uint32_t(data_[next_ + 2]) << 16 | std::uint32_t(data_[next_ + 3]) << 24;
        }
        next_ += 4;
        return w;
    }
    std::span<const std::uint8_t> data_;
    std::size_t next_ = 0;
    std::uint32_t buffer_ = 0, left_ = 0;
};

// How many bits a number takes, at most 15: a coefficient's context (bink.rs bucket).
std::size_t bucket(std::uint32_t value) {
    std::size_t bits = 0;
    while (value) ++bits, value >>= 1;
    return std::min<std::size_t>(bits, 15);
}

// A symbol of model: a first-seen one is a plain number, raw_bits bits from the
// raw stream or, with none, a number below n from the coder (bink.rs read).
std::uint16_t read(Model& model, Coder& coder, Bits& bits, std::uint32_t n, std::uint32_t raw_bits) {
    const auto got = coder.symbol(model);
    if (!got) bad("symbol");
    if (got->known) return got->value;
    std::uint32_t symbol = 0;
    if (raw_bits > 0) symbol = bits.read(raw_bits);
    else if (const auto u = coder.uniform(n)) symbol = *u;
    else bad("symbol");
    model.symbols[got->slot] = std::uint16_t(symbol);
    return std::uint16_t(symbol);
}

// A coded value with its sign from the raw stream, times scale (bink.rs signed).
std::int32_t signed_value(std::uint16_t magnitude, Bits& bits, std::int32_t scale) {
    const auto value = wrap_mul(magnitude, scale);
    return magnitude != 0 && bits.read(1) == 1 ? wrap_sub(0, value) : value;
}

struct Plane {
    std::vector<std::int16_t> samples;
    std::int32_t at(std::size_t index) const {
        if (index >= samples.size()) bad("sample outside the plane");
        return samples[index];
    }
    void put(std::size_t index, std::int32_t value) {
        if (index >= samples.size()) bad("sample outside the plane");
        samples[index] = std::int16_t(value);
    }
    void fill(std::size_t at, std::size_t stride, std::size_t width, std::size_t height, std::int32_t value) {
        for (std::size_t y = 0; y < height; ++y)
            for (std::size_t x = 0; x < width; ++x) put(at + y * stride + x, value);
    }
};

// The lowest band: a prediction from the left and above (or their mean),
// coded as steps (bink.rs lowest, lines 111-140).
void lowest(Plane& plane, Coder& coder, Bits& bits, std::size_t at, std::size_t stride, std::size_t width,
            std::size_t height) {
    if (bits.read(1) == 1) {
        const auto value = std::int16_t(bits.read(16));
        plane.fill(at, stride, width, height, value);
        return;
    }
    const auto count = bits.read(16) + 1;
    Model model(count);
    const auto first = std::int16_t(bits.read(16));
    plane.put(at, first);
    std::int32_t current = first;
    for (std::size_t x = 1; x < width; ++x) {
        const auto step = read(model, coder, bits, count, 0);
        current = wrap_add(current, signed_value(step, bits, 1));
        plane.put(at + x, current);
    }
    for (std::size_t y = 1; y < height; ++y) {
        const auto row = at + y * stride;
        const auto above = row - stride;
        const auto step = read(model, coder, bits, count, 0);
        std::int32_t left = wrap_add(plane.at(above), signed_value(step, bits, 1));
        plane.put(row, left);
        for (std::size_t x = 1; x < width; ++x) {
            const std::int64_t sum = std::int64_t(plane.at(above + x)) + left;
            const auto predicted = std::int32_t((sum + std::int64_t(sum < 0)) >> 1);
            const auto s = read(model, coder, bits, count, 0);
            left = wrap_add(predicted, signed_value(s, bits, 1));
            plane.put(row + x, left);
        }
    }
}

enum class Step { runs, values, zeros, row_end, row_end_zeros };

// A detail band: values coded in the context of their neighbours, in
// alternating runs of coded values and zeros (bink.rs detail, lines 152-270).
void detail_band(Plane& plane, Coder& coder, Bits& bits, std::size_t at, std::size_t stride, std::size_t width,
                 std::size_t height) {
    const auto scale = std::int32_t(bits.read(16));
    if (bits.read(1) == 1) {
        const auto value = std::int32_t(bits.read(16));
        plane.fill(at, stride, width, height, wrap_mul(value, scale));
        return;
    }
    const auto max = bits.read(16);
    const auto contexts = bucket(std::uint32_t(wrap_mul(std::int32_t(max), scale))) + 1;
    std::vector<Model> models;
    models.reserve(contexts);
    for (std::size_t i = 0; i < contexts; ++i) models.emplace_back(std::size_t(max) + 1);
    Model run_model(0x40), length_model(0x100);
    const auto first_u = coder.uniform(max + 1);
    if (!first_u) bad("first value");
    const auto first = signed_value(std::uint16_t(*first_u), bits, scale);
    plane.put(at, first);
    std::size_t out = at + 1, above = at;
    std::int32_t west = first, north_west = first, north = first;
    std::size_t rows = height;
    if (stride < width) bad("stride");
    const std::size_t skip = stride - width;
    std::size_t remaining = 0, coded = 0, zeros = 0;
    Step step = Step::row_end;
    if (width != 1) {
        remaining = width - 1;
        step = Step::runs;
    }
    const auto value = [&](std::int64_t sum) {
        const auto magnitude = read(models[std::min(bucket(std::uint32_t(sum >> 2)), contexts - 1)], coder, bits,
                                    max + 1, 0);
        return signed_value(magnitude, bits, scale);
    };
    for (;;) {
        switch (step) {
        case Step::runs: {
            const auto klass = std::size_t(read(run_model, coder, bits, 0x40, 6));
            constexpr std::size_t long_runs[4]{128, 256, 512, 1024};
            if (klass >= 0x40) bad("run class");
            coded = klass < 0x3c ? klass : long_runs[klass - 0x3c];
            const auto length = std::size_t(read(length_model, coder, bits, 0x100, 8));
            constexpr std::size_t long_zeros[4]{512, 1024, 2048, 3072};
            if (length > 0xff) bad("zero run");
            zeros = length >= 0xfc ? long_zeros[length - 0xfc] + 2 : length == 0 ? 0 : length + 2;
            // A pair of empty runs would never end.
            if (coded == 0 && zeros == 0) bad("empty runs");
            step = Step::values;
            break;
        }
        case Step::values:
            if (coded == 0) {
                step = Step::zeros;
            } else if (remaining > 1) {
                const auto north_east = plane.at(above);
                const auto sum = abs64(north_east) + abs64(north_west) + abs64(north) + abs64(west);
                const auto sample = value(sum);
                plane.put(out, sample);
                west = sample;
                ++out, ++above, --remaining, --coded;
                north_west = north, north = north_east;
            } else if (remaining == 0) {
                step = Step::row_end;
            } else {
                const auto sum = abs64(2 * std::int64_t(west)) + abs64(north_west) + abs64(north);
                const auto sample = value(sum);
                plane.put(out, sample);
                ++out, --coded;
                step = Step::row_end;
            }
            break;
        case Step::zeros:
            if (zeros == 0) {
                step = Step::runs;
            } else if (zeros >= remaining) {
                zeros -= remaining;
                for (std::size_t i = 0; i < remaining; ++i) plane.put(out + i, 0);
                out += remaining;
                step = Step::row_end_zeros;
            } else {
                remaining -= zeros;
                for (std::size_t i = 0; i < zeros; ++i) plane.put(out + i, 0);
                out += zeros, above += zeros;
                north_west = plane.at(above - 2), north = plane.at(above - 1), west = 0, zeros = 0;
                step = Step::runs;
            }
            break;
        case Step::row_end:
        case Step::row_end_zeros: {
            if (--rows == 0) return;
            out += skip;
            if (out < stride) bad("row");
            above = out - stride;
            north = plane.at(above);
            remaining = width, ++above;
            north_west = north, west = north;
            step = step == Step::row_end ? Step::values : zeros == 0 ? Step::runs : Step::zeros;
            break;
        }
        }
    }
}

// Wavelet synthesis (CDF 9/7 in 16-bit fixed point), one dimension
// (bink.rs synthesize, lines 273-310).
std::vector<std::int32_t> synthesize(std::span<const std::int32_t> low, std::span<const std::int32_t> high) {
    const auto n = std::ptrdiff_t(low.size());
    const auto low_at = [&](std::ptrdiff_t i) { return low[std::size_t(i < 0 ? -i : i > n - 1 ? 2 * n - 1 - i : i)]; };
    const auto high_at = [&](std::ptrdiff_t i) {
        return high[std::size_t(i < 0 ? -i - 1 : i > n - 1 ? 2 * n - 2 - i : i)];
    };
    const auto round = [](std::int32_t v) {
        const auto t = wrap_add(v, (v >> 31) ^ 0x7fff);
        return wrap_add(t, t < 0 ? 0xffff : 0) >> 16;
    };
    std::vector<std::int32_t> out;
    out.reserve(low.size() * 2);
    for (std::ptrdiff_t k = 0; k < n; ++k) {
        std::int32_t e[4], c[5];
        for (int i = 0; i < 4; ++i) e[i] = low_at(k - 1 + i);
        for (int i = 0; i < 5; ++i) c[i] = high_at(k - 2 + i);
        const auto even = wrap_sub(wrap_sub(wrap_add(wrap_mul(0x609d, c[1] + c[2]), wrap_mul(0xc9da, e[1])),
                                            wrap_mul(0xa6b, e[0] + e[2])),
                                   wrap_mul(0x61b, c[0] + c[3]));
        const auto odd = wrap_sub(wrap_add(wrap_add(wrap_sub(wrap_mul(-0x9af, c[0] + c[4]), wrap_mul(0x1086, e[0] + e[3])),
                                                    wrap_mul(0x1c52, c[1] + c[3])),
                                           wrap_mul(0x6b08, e[1] + e[2])),
                                  wrap_mul(0xda4a, c[2]));
        out.push_back(std::int16_t(round(even)));
        out.push_back(std::int16_t(round(odd)));
    }
    return out;
}

// The two-tap synthesis of the narrow areas (bink.rs haar, lines 313-319).
std::vector<std::int32_t> haar(std::span<const std::int32_t> low, std::span<const std::int32_t> high) {
    const auto round = [](std::int32_t v) {
        const auto s = wrap_add(v, (v >> 31) ^ 1);
        return wrap_sub(s, s >> 31) >> 1;
    };
    std::vector<std::int32_t> out;
    out.reserve(low.size() * 2);
    for (std::size_t i = 0; i < low.size() && i < high.size(); ++i) {
        out.push_back(std::int16_t(round(2 * low[i] + high[i])));
        out.push_back(std::int16_t(round(2 * low[i] - high[i])));
    }
    return out;
}

// One level of the inverse transform (bink.rs inverse, lines 323-345).
void inverse(Plane& plane, std::size_t stride, std::size_t width, std::size_t height) {
    const auto half = stride / 2;
    std::vector<std::vector<std::int32_t>> rows;
    rows.reserve(height);
    std::vector<std::int32_t> row(width);
    for (std::size_t k = 0; k < height; ++k) {
        const auto base = (k / 2) * stride + (k % 2) * half;
        for (std::size_t x = 0; x < width; ++x) row[x] = plane.at(base + x);
        const std::span<const std::int32_t> all(row);
        rows.push_back(width >= 12 ? synthesize(all.first(width / 2), all.subspan(width / 2))
                                   : haar(all.first(width / 2), all.subspan(width / 2)));
    }
    std::vector<std::int32_t> low, high;
    for (std::size_t x = 0; x < width; ++x) {
        low.clear(), high.clear();
        for (std::size_t r = 0; r < rows.size(); ++r) (r % 2 ? high : low).push_back(rows[r][x]);
        const auto column = height >= 10 ? synthesize(low, high) : haar(low, high);
        for (std::size_t r = 0; 2 * r + 1 < column.size(); ++r) {
            plane.put(r * stride + x, column[2 * r]);
            plane.put(r * stride + half + x, column[2 * r + 1]);
        }
    }
}

std::uint32_t u32_at(std::span<const std::uint8_t> data, std::size_t at) {
    if (at > data.size() || data.size() - at < 4) bad("short plane");
    return std::uint32_t(data[at]) | std::uint32_t(data[at + 1]) << 8 | std::uint32_t(data[at + 2]) << 16 |
           std::uint32_t(data[at + 3]) << 24;
}

// Decodes the plane at data[at..]: its samples and where the next plane
// starts (bink.rs decode_plane, lines 348-372).
std::pair<Plane, std::size_t> decode_plane(std::span<const std::uint8_t> data, std::size_t at, std::size_t width,
                                           std::size_t height) {
    const std::size_t symbols = u32_at(data, at), raw = u32_at(data, at + 4);
    const std::size_t end = 8 + symbols + raw;
    if (at + end > data.size()) bad("plane past the end");
    Coder coder(data.subspan(at + 8, symbols));
    Bits bits(data.subspan(at + 8 + symbols, raw));
    Plane plane{std::vector<std::int16_t>(width * height, 0)};
    const std::size_t unit_w = width / 16, unit_h = height / 16;
    lowest(plane, coder, bits, 0, 16 * width, unit_w, unit_h);
    for (std::size_t level = 0; level < 4; ++level) {
        const std::size_t stride = (16 * width) >> level;
        const std::size_t w = unit_w << level, h = unit_h << level;
        for (const auto offset : {w, stride / 2, stride / 2 + w}) detail_band(plane, coder, bits, offset, stride, w, h);
    }
    for (std::size_t level = 0; level < 4; ++level) {
        inverse(plane, (16 * width) >> level, unit_w << (level + 1), unit_h << (level + 1));
    }
    return {std::move(plane), at + end};
}

} // namespace

// bink.rs decode, lines 375-412.
Image decode_texture(std::span<const std::uint8_t> pixels, std::size_t width, std::size_t height) {
    if (width == 0 || height == 0 || width > (1u << 14) || height > (1u << 14) || width * height > (1u << 24)) {
        bad("size");
    }
    if (width * height <= 256) {
        if (pixels.size() < width * height * 4) bad("short pixels");
        return {unsigned(width), unsigned(height), {pixels.begin(), pixels.begin() + std::ptrdiff_t(width * height * 4)}};
    }
    // Wavelet planes cover a whole number of 16 pixels each way.
    const std::size_t padded_w = (width + 15) & ~std::size_t(15), padded_h = (height + 15) & ~std::size_t(15);
    std::size_t at = 4;
    std::vector<Plane> planes;
    for (int index = 0; index < 4; ++index) {
        // The fourth plane, alpha, is there only when the picture has any.
        if (index == 3 && at + 8 > pixels.size()) break;
        auto [plane, next] = decode_plane(pixels, at, padded_w, padded_h);
        planes.push_back(std::move(plane));
        at = next;
    }
    if (planes.size() < 3) bad("planes");
    Image image{unsigned(width), unsigned(height), {}};
    image.rgba.reserve(width * height * 4);
    for (std::size_t y = 0; y < height; ++y) {
        for (std::size_t x = 0; x < width; ++x) {
            const auto index = y * padded_w + x;
            const std::int32_t luma = planes[0].samples[index], red_green = planes[1].samples[index],
                               blue_green = planes[2].samples[index];
            const auto green = luma - (red_green + blue_green) / 4;
            const std::int32_t alpha = planes.size() > 3 ? planes[3].samples[index] : 255;
            for (const auto v : {red_green + green, green, blue_green + green, alpha}) {
                image.rgba.push_back(std::uint8_t(std::clamp(v, 0, 255)));
            }
        }
    }
    return image;
}

} // namespace ro::gr2
