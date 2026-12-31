// The numbers over units that are hit or healed, with the game's own pictures:
// 숫자.spr for the digits, msg.spr / msg.act for MISS, the burst behind a
// critical and Lucky. How they move is in world/damage_number.hpp; which
// picture is which follows rustnarok-client (MIT OR Apache-2.0) src/actor.rs
// Digits::load, BURST_ACTION, LUCKY_ACTION and src/draw.rs.

#include "app/client_app.hpp"

#include <algorithm>
#include <map>

namespace client {

namespace {
constexpr const char* digits_path = "data/sprite/이팩트/숫자";
constexpr const char* message_path = "data/sprite/이팩트/msg";
constexpr const char* texture_key = "data/sprite/이팩트/숫자#sheet";
constexpr std::size_t burst_action = 2, lucky_action = 3;

} // namespace

// All pictures in one texture, so that a screen full of numbers is one draw.
static void place(const std::vector<const ro::RasterImage*>& pictures, ro::TextureImage& sheet,
                  std::vector<std::array<unsigned, 2>>& corners) {
    constexpr unsigned gap = 2;
    unsigned x = gap, y = gap, row = 0;
    sheet.width = 512;
    for (const auto* picture : pictures) {
        if (x + picture->image.width + gap > sheet.width) x = gap, y += row + gap, row = 0;
        corners.push_back({x, y});
        x += picture->image.width + gap;
        row = std::max(row, unsigned(picture->image.height));
    }
    sheet.height = y + row + gap;
    sheet.pixels.assign(std::size_t(sheet.width) * sheet.height, ro::Rgba{0, 0, 0, 0});
    for (std::size_t i = 0; i < pictures.size(); ++i) {
        const auto& from = pictures[i]->image;
        for (unsigned line = 0; line < from.height; ++line) {
            std::copy_n(from.pixels.begin() + std::ptrdiff_t(line) * from.width, from.width,
                        sheet.pixels.begin() + std::ptrdiff_t(corners[i][1] + line) * sheet.width + corners[i][0]);
        }
    }
    ro::bleed_transparent(sheet); // no dark seam when smoothed
}

static ro::RasterImage plain(const ro::Sprite& sprite, int index) {
    ro::Layer layer{{0, 0}, index, false, {255, 255, 255, 255}, 1, 1, 0, false};
    const std::vector<ro::DrawCommand> commands{{0, layer, 0, 0}};
    return ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* { return &sprite; });
}

void ClientApp::render_numbers() {
    if (!online || std::ranges::none_of(online->popups, [](const Popup& popup) { return popup.number.has_value(); })) return;
    if (!number_art) {
        number_art.emplace();
        auto* digits = effect_sprite(digits_path);
        auto* message = effect_sprite(message_path);
        std::vector<ro::RasterImage> own;
        own.reserve(16);
        std::vector<const ro::RasterImage*> pictures;
        std::vector<std::vector<NumberArt::Piece>*> lists;
        const auto add = [&](const ro::RasterImage* picture, std::vector<NumberArt::Piece>& list) {
            if (!picture) return;
            pictures.push_back(picture);
            lists.push_back(&list);
        };
        std::vector<NumberArt::Piece> miss;
        if (digits && digits->sprite.indexed.size() >= 10) {
            for (int i = 0; i < 10; ++i) add(&own.emplace_back(plain(digits->sprite, i)), number_art->digits);
        }
        if (message && !message->sprite.indexed.empty()) {
            add(&own.emplace_back(plain(message->sprite, 0)), miss);
            const auto& actions = message->animation.actions;
            for (const auto& [action, list] : {std::pair{burst_action, &number_art->burst}, std::pair{lucky_action, &number_art->lucky}}) {
                for (std::size_t i = 0; action < actions.size() && i < actions[action].frames.size(); ++i) {
                    add(effect_frame(*message, action, i), *list);
                }
            }
        }
        if (!pictures.empty()) {
            auto& sheet = number_art->sheet;
            std::vector<std::array<unsigned, 2>> corners;
            place(pictures, sheet, corners);
            for (std::size_t i = 0; i < pictures.size(); ++i) {
                const auto& picture = *pictures[i];
                const float w = float(picture.image.width), h = float(picture.image.height);
                const float x = float(corners[i][0]), y = float(corners[i][1]);
                lists[i]->push_back({{x / float(sheet.width), y / float(sheet.height), (x + w) / float(sheet.width),
                                      (y + h) / float(sheet.height)},
                                     -float(picture.origin_x), float(picture.origin_y), w, h});
            }
        }
        if (!miss.empty()) number_art->miss = miss.front();
        // A digit and MISS stand round their own middle.
        for (auto& piece : number_art->digits) piece.left = -piece.width / 2, piece.top = piece.height / 2;
        if (number_art->miss) number_art->miss->left = -number_art->miss->width / 2, number_art->miss->top = number_art->miss->height / 2;
    }
    // load_world makes a new renderer for every map: without this the numbers were gone after the first warp.
    if (!number_art->sheet.pixels.empty() && !world.renderer->has_texture(texture_key)) {
        world.renderer->add_texture(texture_key, number_art->sheet);
    }

    using damage_number::Kind;
    std::vector<MapRenderer::SignCorner> behind_walls, over_all;
    // Of a unit's running totals only the newest shows.
    std::map<std::uint32_t, const Popup*> newest;
    for (const auto& popup : online->popups) {
        if (popup.number != Kind::total) continue;
        auto& found = newest[popup.target];
        if (!found || popup.age_ms <= found->age_ms) found = &popup;
    }
    for (auto& popup : online->popups) {
        if (!popup.number || (popup.number == Kind::total && newest[popup.target] != &popup)) continue;
        const auto actor = online->actors().find(popup.target);
        const Character* who = popup.target == online->self()         ? &hero
                               : actor != online->actors().end() ? &actor->second.motion
                                                                 : nullptr;
        // The last blow's number goes on where its unit fell.
        if (who) popup.feet = {float(who->x), world.map->altitude.height_at(who->x, who->z).value_or(0), float(who->z)};
        if (!popup.feet) continue;
        auto& out = popup.number == Kind::heal ? behind_walls : over_all; // draw.rs number_depth_tested
        const auto put = [&](const NumberArt::Piece& piece, const damage_number::Motion& way, float middle,
                             std::array<float, 3> tint) {
            const auto eye = transform(camera.view, {(*popup.feet)[0] + popup.drift[0] * way.drift, (*popup.feet)[1] + way.height,
                                                     (*popup.feet)[2] + popup.drift[1] * way.drift, 1});
            const float size = way.scale * sprite_scale;
            const float left = eye[0] + (middle + piece.left) * size, right = left + piece.width * size;
            const float top = eye[1] + piece.top * size, bottom = top - piece.height * size;
            const float z = eye[2] + 5; // as the units' pictures (MapRenderer::billboard)
            const std::array<float, 4> color{tint[0], tint[1], tint[2], way.alpha};
            const MapRenderer::SignCorner a{{left, top, z}, {piece.uv[0], piece.uv[1]}, color},
                b{{right, top, z}, {piece.uv[2], piece.uv[1]}, color}, c{{left, bottom, z}, {piece.uv[0], piece.uv[3]}, color},
                d{{right, bottom, z}, {piece.uv[2], piece.uv[3]}, color};
            out.insert(out.end(), {a, b, c, b, d, c});
        };
        const auto way = damage_number::motion(*popup.number, popup.age_ms);
        const std::array<float, 3> tint{float(popup.color[0]) / 255, float(popup.color[1]) / 255, float(popup.color[2]) / 255};
        if (popup.number == Kind::miss) {
            if (number_art->miss) put(*number_art->miss, way, 0, tint);
            continue;
        }
        if (popup.number == Kind::lucky) {
            const auto frames = number_art->lucky.size();
            if (frames) put(number_art->lucky[std::min(std::size_t(popup.age_ms / damage_number::tick_ms), frames - 1)], way, 0, tint);
            continue;
        }
        if (popup.number == Kind::critical && !number_art->burst.empty()) {
            const auto& burst = number_art->burst;
            constexpr float dimmed = 170.0f / 255; // draw.rs: 0xAA
            put(burst[damage_number::burst_frame(popup.age_ms, burst.size())], damage_number::burst(popup.age_ms), 0,
                {dimmed, dimmed, dimmed});
        }
        if (number_art->digits.size() < 10) continue;
        const auto digits = damage_number::digits(popup.amount);
        for (std::size_t i = 0; i < digits.size(); ++i) {
            put(number_art->digits[std::size_t(digits[i])], way, damage_number::digit_middle(i, digits.size()), tint);
        }
    }
    world.renderer->draw_signs(camera.projection, behind_walls, texture_key, false);
    world.renderer->draw_signs(camera.projection, over_all, texture_key, true);
}

} // namespace client
