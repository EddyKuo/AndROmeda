// render/doll_pictures.hpp: units that share a doll share its composed pictures, and nothing else does.
#include "render/doll_pictures.hpp"

#include <iostream>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) std::cerr << "FAILED: " << what << '\n', ++failures;
}

ro::Sprite dots(std::uint8_t first) {
    ro::Sprite sprite;
    ro::SpriteImage image{8, 8, std::vector<std::uint8_t>(8 * 8 * 4, 255)};
    for (std::size_t i = 0; i < image.pixels.size(); i += 4) image.pixels[i] = std::uint8_t(first + i), image.pixels[i + 3] = std::uint8_t(i % 3 ? 255 : 90);
    sprite.true_color.push_back(std::move(image));
    return sprite;
}

DollPictures::Doll doll_of(std::uint8_t first) {
    ro::ResolvedAppearance doll;
    doll.assets.push_back({dots(first), {}});
    return std::make_shared<const ro::ResolvedAppearance>(std::move(doll));
}

ro::DrawCommand layer() { return {0, ro::Layer{{0, 0}, 0, false, {255, 255, 255, 255}, 1.5f, 1.5f, 30, true, 0, 0}, 0, 0}; }

ro::RasterImage alone(const DollPictures::Doll& doll, const std::vector<ro::DrawCommand>& commands, ro::RasterSampling sampling) {
    return ro::rasterize(commands, [&](std::uint32_t a) { return a < doll->assets.size() ? &doll->assets[a].sprite : nullptr; }, sampling);
}

bool same(const ro::RasterImage& a, const ro::RasterImage& b) {
    return a.origin_x == b.origin_x && a.origin_y == b.origin_y && a.image.width == b.image.width && a.image.height == b.image.height &&
           a.image.pixels == b.image.pixels;
}
} // namespace

int main() {
    using enum ro::RasterSampling;
    DollPictures pictures;
    auto poring = doll_of(10);
    const auto drops = doll_of(200);
    const std::vector<ro::DrawCommand> pose{layer(), layer()};
    const auto& first = pictures.get(poring, pose, smooth);
    check(first.image.width > 8 && same(first, alone(poring, pose, smooth)), "the picture is the one rasterize makes");
    check(&pictures.get(poring, pose, smooth) == &first && pictures.made() == 1, "the second unit gets the first one's");
    check(same(pictures.get(drops, pose, smooth), alone(drops, pose, smooth)) && pictures.made() == 2, "another doll has its own");
    check(same(pictures.get(poring, pose, nearest), alone(poring, pose, nearest)) && pictures.made() == 3, "so has the other sampling");

    // Every field of a command counts, and the order of the commands.
    std::vector<std::vector<ro::DrawCommand>> others;
    const auto with = [&](auto change) {
        auto commands = pose;
        change(commands.back());
        others.push_back(commands);
    };
    with([](auto& c) { c.x = 3; });
    with([](auto& c) { c.y = 3; });
    with([](auto& c) { c.asset = 1; });
    with([](auto& c) { c.layer.position.x = 5; });
    with([](auto& c) { c.layer.position.y = 5; });
    with([](auto& c) { c.layer.image = 1; });
    with([](auto& c) { c.layer.mirrored = true; });
    with([](auto& c) { c.layer.true_color = false; });
    for (std::size_t i = 0; i < 4; ++i) with([i](auto& c) { c.layer.tint[i] = 100; });
    with([](auto& c) { c.layer.scale_x = 2; });
    with([](auto& c) { c.layer.scale_y = 2; });
    with([](auto& c) { c.layer.angle = -30; });
    with([](auto& c) { c.layer.width = 4; });
    with([](auto& c) { c.layer.height = 4; });
    others.push_back({others[0][1], others[0][0]});
    others.push_back({pose[0]});
    others.push_back({});
    auto made = pictures.made();
    for (const auto& commands : others) {
        const bool right = same(pictures.get(poring, commands, smooth), alone(poring, commands, smooth));
        check(right && pictures.made() == ++made, "a changed command is another picture");
    }
    check(same(pictures.get(poring, pose, smooth), alone(poring, pose, smooth)) && pictures.made() == made, "the first is still there");

    // Dolls that come and go: never the picture of one that is gone.
    for (int i = 0; i < 200; ++i) {
        poring.reset();
        poring = doll_of(std::uint8_t(i));
        check(same(pictures.get(poring, pose, smooth), alone(poring, pose, smooth)), "a new doll never gets an old one's picture");
    }
    poring.reset(new ro::ResolvedAppearance(*drops)); // not in one block with its count
    for (int i = 0; i < 50; ++i) {
        ro::ResolvedAppearance next;
        next.assets.push_back({dots(std::uint8_t(i * 3)), {}});
        poring.reset();
        poring.reset(new ro::ResolvedAppearance(std::move(next)));
        check(same(pictures.get(poring, pose, smooth), alone(poring, pose, smooth)), "nor does one at the same address");
    }

    // It does not grow for ever.
    auto big = pose;
    big[0].layer.scale_x = big[0].layer.scale_y = 100;
    for (int i = 0; i < 20; ++i) {
        big[1].x = i;
        (void)pictures.get(drops, big, nearest);
    }
    check(pictures.bytes() > DollPictures::budget, "a frame's pictures all stay");
    pictures.trim();
    check(pictures.bytes() <= DollPictures::budget && pictures.size() > 0, "and the oldest go between two frames");

    if (!failures) std::cout << "doll_pictures_test ok\n";
    return failures != 0;
}
