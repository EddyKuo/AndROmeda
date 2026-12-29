#pragma once

// The composed pictures of the dolls that many units share: monsters, NPCs and
// the things on the ground. Two hundred monsters that lie dead side by side show
// a handful of pictures; each is composed once, not once for every unit in every
// picture (0.6 ms for a dead Poring, whose layers are scaled and turned).
// tests/doll_pictures_test.cpp.

#include "render/image_key.hpp"
#include "render/recent_cache.hpp"

#include "ro/appearance.hpp"
#include "ro/sprite_raster.hpp"

#include <bit>
#include <compare>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <span>
#include <utility>
#include <vector>

class DollPictures {
public:
    using Doll = std::shared_ptr<const ro::ResolvedAppearance>;
    static constexpr std::size_t budget = 32u << 20;

    // What ro::rasterize makes of these commands (a doll's compose()). The
    // reference is good until the next trim().
    const ro::RasterImage& get(const Doll& doll, std::span<const ro::DrawCommand> commands, ro::RasterSampling sampling) {
        const Key key{doll.get(), sum(commands), int(sampling)};
        auto* known = pictures_.find(key);
        // The entry keeps its doll's address from being used again (make_shared
        // puts both in one block); expired() covers a doll made another way.
        if (known && !known->doll.expired()) return known->image;
        ++made_;
        Picture picture{doll, ro::rasterize(commands,
                                            [&](std::uint32_t asset) -> const ro::Sprite* {
                                                return asset < doll->assets.size() ? &doll->assets[asset].sprite : nullptr;
                                            },
                                            sampling)};
        if (known) return (*known = std::move(picture)).image;
        const auto weight = picture.image.image.pixels.size() * sizeof(ro::Rgba);
        return pictures_.add(key, std::move(picture), weight).image;
    }

    // Between two frames: lets go of what was not drawn for longest.
    void trim() { pictures_.trim(budget); }

    [[nodiscard]] std::size_t made() const { return made_; }
    [[nodiscard]] std::size_t size() const { return pictures_.size(); }
    [[nodiscard]] std::size_t bytes() const { return pictures_.weight(); }

private:
    struct Key {
        const void* doll;
        std::uint64_t commands;
        int sampling;
        auto operator<=>(const Key&) const = default;
    };
    struct Picture {
        std::weak_ptr<const ro::ResolvedAppearance> doll;
        ro::RasterImage image;
    };

    // Field by field: a DrawCommand has padding bytes, which say nothing.
    std::uint64_t sum(std::span<const ro::DrawCommand> commands) {
        words_.clear();
        for (const auto& c : commands) {
            const auto& l = c.layer;
            words_.insert(words_.end(), {std::int64_t(c.asset), c.x, c.y, std::int64_t(l.position.x), std::int64_t(l.position.y),
                                         std::int64_t(l.image), std::int64_t(l.mirrored) | std::int64_t(l.true_color) << 1,
                                         std::int64_t(l.tint[0]) | std::int64_t(l.tint[1]) << 8 | std::int64_t(l.tint[2]) << 16 |
                                             std::int64_t(l.tint[3]) << 24,
                                         std::int64_t(std::bit_cast<std::uint32_t>(l.scale_x)),
                                         std::int64_t(std::bit_cast<std::uint32_t>(l.scale_y)), std::int64_t(l.angle),
                                         std::int64_t(l.width), std::int64_t(l.height)});
        }
        return image_sum(words_.data(), words_.size() * sizeof(std::int64_t));
    }

    RecentCache<Key, Picture> pictures_;
    std::vector<std::int64_t> words_;
    std::size_t made_ = 0;
};
