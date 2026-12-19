#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <span>
#include <string>
#include <vector>

namespace ro {

using Rgba = std::array<std::uint8_t, 4>;
using Palette = std::array<Rgba, 256>;

struct SpriteImage {
    unsigned width, height;
    // Indexed images hold one byte per pixel; true-color images hold RGBA.
    std::vector<std::uint8_t> pixels;
};

struct Sprite {
    std::vector<SpriteImage> indexed;
    std::vector<SpriteImage> true_color;
    Palette palette{};
};

struct Point {
    std::int32_t x, y;
};

struct Layer {
    Point position;
    std::int32_t image;
    bool mirrored;
    Rgba tint;
    float scale_x, scale_y;
    std::int32_t angle;
    bool true_color;
    std::int32_t width = 0, height = 0; // ACT 2.5 bounds, zero if absent
};

struct Frame {
    std::vector<Layer> layers;
    std::vector<Point> anchors;
    std::int32_t sound = -1;
};

struct Action {
    std::vector<Frame> frames;
    float interval = 150.0f / 24.0f; // Default duration when ACT has no delay table.
};

struct Animation {
    std::vector<Action> actions;
    std::vector<std::string> sounds; // event names, cut at the first NUL
};

[[nodiscard]] Palette read_pal(std::span<const std::byte> bytes);
[[nodiscard]] Sprite read_spr(std::span<const std::byte> bytes);
[[nodiscard]] Animation read_act(std::span<const std::byte> bytes);

struct PaperdollPart {
    // Stable identifier supplied by the caller for its sprite/palette assets.
    std::uint32_t asset;
    const Frame* frame;
    bool align_to_body;
};

struct DrawCommand {
    std::uint32_t asset;
    Layer layer;
    std::int64_t x, y;
};

// Parts arrive in back-to-front order. The result retains ACT layer order.
[[nodiscard]] std::vector<DrawCommand> compose_paperdoll(
    const Frame& body, std::span<const PaperdollPart> parts);

} // namespace ro
