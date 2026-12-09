#include "ro/sprite.hpp"

#include <algorithm>
#include <bit>
#include <stdexcept>
#include <string>
#include <utility>

namespace ro {
namespace {

class Reader {
public:
    explicit Reader(std::span<const std::byte> bytes) : bytes_(bytes) {}

    std::span<const std::byte> take(std::size_t size) {
        if (size > bytes_.size()) throw std::runtime_error("Truncated sprite resource");
        const auto result = bytes_.first(size);
        bytes_ = bytes_.subspan(size);
        return result;
    }
    std::uint8_t u8() { return std::to_integer<std::uint8_t>(take(1).front()); }
    std::uint32_t number(unsigned size) {
        std::uint32_t value = 0;
        const auto bytes = take(size);
        for (unsigned i = 0; i < size; ++i) {
            value |= std::to_integer<std::uint32_t>(bytes[i]) << (8 * i);
        }
        return value;
    }
    unsigned u16() { return number(2); }
    std::int32_t i32() { return std::bit_cast<std::int32_t>(number(4)); }
    float f32() { return std::bit_cast<float>(number(4)); }
    Point point() { return {i32(), i32()}; }
    Rgba color() { return {u8(), u8(), u8(), u8()}; }
    std::size_t remaining() const { return bytes_.size(); }
    std::size_t count(std::size_t minimum) {
        const auto value = number(4);
        if (value > bytes_.size() / minimum) throw std::runtime_error("Invalid ACT count");
        return value;
    }

private:
    std::span<const std::byte> bytes_;
};

unsigned version(Reader& reader, char a, char b) {
    if (reader.u8() != a || reader.u8() != b) throw std::runtime_error("Invalid sprite signature");
    const auto minor = reader.u8();
    if (minor > 9) throw std::runtime_error("Invalid sprite version");
    return reader.u8() * 10 + minor;
}

SpriteImage image_header(Reader& reader) {
    SpriteImage image{reader.u16(), reader.u16(), {}};
    if (image.width == 65535 && image.height == 65535) {
        image.width = image.height = 0;
    }
    if (static_cast<std::size_t>(image.width) * image.height > 16 * 1024 * 1024) {
        throw std::runtime_error("SPR frame is too large");
    }
    return image;
}

} // namespace

Palette read_pal(std::span<const std::byte> bytes) {
    if (bytes.size() != 1024) throw std::runtime_error("PAL must contain exactly 256 colors");
    Reader input(bytes);
    Palette palette;
    for (auto& color : palette) {
        color = input.color();
        color[3] = 255;
    }
    palette[0][3] = 0;
    return palette;
}

Sprite read_spr(std::span<const std::byte> bytes) {
    Reader input(bytes);
    const auto ver = version(input, 'S', 'P');
    if (ver != 11 && ver != 20 && ver != 21) throw std::runtime_error("Unsupported SPR version");
    const auto indexed_count = input.u16();
    const auto rgba_count = ver >= 20 ? input.u16() : 0;
    // Frame headers declare their size independently of the payload, so cap the
    // total decoded area relative to the input to bound allocations.
    const std::size_t pixel_budget = std::size_t{16} * 1024 * 1024 + bytes.size() * 256;
    std::size_t decoded = 0;
    const auto charge = [&](std::size_t pixels) {
        decoded += pixels;
        if (decoded > pixel_budget) throw std::runtime_error("SPR frames exceed the decode budget");
    };
    Sprite result;
    for (unsigned i = 0; i < indexed_count; ++i) {
        auto image = image_header(input);
        const auto pixels = static_cast<std::size_t>(image.width) * image.height;
        charge(pixels);
        if (ver >= 21) {
            // Matches roBrowserLegacy Sprite.js readIndexedImageRLE: "00 n" expands to
            // n zeros, "00 00" to two zeros, writes past the frame are dropped and
            // pixels the stream never reaches stay 0 (transparent).
            image.pixels.assign(pixels, 0);
            std::size_t out = 0;
            const auto put = [&](std::uint8_t value) {
                if (out < pixels) image.pixels[out] = value;
                ++out;
            };
            const auto data = input.take(input.u16());
            for (std::size_t j = 0; j < data.size(); ++j) {
                const auto index = std::to_integer<std::uint8_t>(data[j]);
                put(index);
                if (index || ++j == data.size()) continue;
                const auto count = std::to_integer<std::uint8_t>(data[j]);
                if (!count) {
                    put(0);
                } else {
                    for (unsigned k = 1; k < count && out < pixels; ++k) put(0);
                }
            }
        } else {
            const auto data = input.take(pixels);
            image.pixels.reserve(pixels);
            for (const auto pixel : data) image.pixels.push_back(std::to_integer<std::uint8_t>(pixel));
        }
        result.indexed.push_back(std::move(image));
    }
    for (unsigned i = 0; i < rgba_count; ++i) {
        auto image = image_header(input);
        const auto pixels = static_cast<std::size_t>(image.width) * image.height;
        charge(pixels);
        Reader abgr(input.take(pixels * 4));
        // True-color rows are stored bottom-up (roBrowserLegacy Sprite.js flips Y).
        image.pixels.resize(pixels * 4);
        for (std::size_t y = 0; y < image.height; ++y) {
            auto* row = image.pixels.data() + (image.height - 1 - y) * image.width * 4;
            for (std::size_t x = 0; x < image.width; ++x) {
                const auto color = abgr.color();
                std::copy(color.rbegin(), color.rend(), row + x * 4);
            }
        }
        result.true_color.push_back(std::move(image));
    }
    // roBrowserLegacy reads the palette from the last 1024 bytes of the file.
    if (input.remaining() >= 1024) {
        result.palette = read_pal(bytes.last(1024));
    } else if (indexed_count) {
        throw std::runtime_error("Truncated sprite resource");
    }
    return result;
}

Animation read_act(std::span<const std::byte> bytes) {
    Reader input(bytes);
    const auto ver = version(input, 'A', 'C');
    if (ver < 20 || ver > 25) throw std::runtime_error("Unsupported ACT version");
    const auto actions = input.u16();
    input.take(10);

    Animation result;
    for (unsigned i = 0; i < actions; ++i) {
        Action action;
        const auto frames = input.count(40);
        for (std::size_t j = 0; j < frames; ++j) {
            Frame frame;
            input.take(32);
            const auto layers = input.count(32);
            for (std::size_t k = 0; k < layers; ++k) {
                Layer layer{input.point(), input.i32(), input.i32() != 0, input.color(),
                            input.f32(), 1, 0, false};
                layer.scale_y = ver >= 24 ? input.f32() : layer.scale_x;
                layer.angle = input.i32();
                layer.true_color = input.i32() != 0;
                if (ver >= 25) {
                    layer.width = input.i32();
                    layer.height = input.i32();
                }
                frame.layers.push_back(layer);
            }
            frame.sound = input.i32();
            if (ver >= 23) {
                const auto anchors = input.count(16);
                for (std::size_t k = 0; k < anchors; ++k) {
                    input.take(4);
                    frame.anchors.push_back(input.point());
                    input.take(4);
                }
            }
            action.frames.push_back(std::move(frame));
        }
        result.actions.push_back(std::move(action));
    }
    if (ver >= 21) {
        const auto sounds = input.count(40);
        for (std::size_t i = 0; i < sounds; ++i) {
            std::string name;
            for (const auto byte : input.take(40)) {
                if (byte == std::byte{0}) break;
                name.push_back(std::to_integer<char>(byte));
            }
            result.sounds.push_back(std::move(name));
        }
    }
    if (ver >= 22) {
        for (auto& action : result.actions) action.interval = input.f32();
    }
    return result;
}

std::vector<DrawCommand> compose_paperdoll(const Frame& body, std::span<const PaperdollPart> parts) {
    std::vector<DrawCommand> commands;
    for (const auto& part : parts) {
        if (!part.frame) continue;
        const auto& frame = *part.frame;
        std::int64_t dx = 0, dy = 0;
        if (part.align_to_body && !body.anchors.empty() && !frame.anchors.empty()) {
            dx = std::int64_t(body.anchors.front().x) - frame.anchors.front().x;
            dy = std::int64_t(body.anchors.front().y) - frame.anchors.front().y;
        }
        for (const auto& layer : frame.layers) {
            if (layer.image < 0) continue;
            commands.push_back({part.asset, layer, layer.position.x + dx, layer.position.y + dy});
        }
    }
    return commands;
}

} // namespace ro
