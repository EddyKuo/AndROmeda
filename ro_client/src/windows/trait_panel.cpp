#include "windows/trait_panel.hpp"

#include "ui/ui.hpp"

#include <string>

using namespace ui;

namespace trait_panel {
namespace {

// Layout follows status_window.cpp (rows of 22 px, "+" at x 118).
constexpr int row_h = 22, rows = 6, plus_x = 118, plus_size = 16, head_h = 26, foot_h = 26;
constexpr std::array<const char*, 6> names{"POW", "STA", "WIS", "SPL", "CON", "CRT"};
// WinStatsCommon.js patk, smatk, res, mres, hplus, crate (SP_PATK..SP_CRATE).
constexpr std::array<const char*, 6> derived{"P.ATK", "S.MATK", "RES", "MRES", "H.PLUS", "C.RATE"};

std::string plus(std::int64_t value) { return value < 0 ? "- " + std::to_string(-value) : "+ " + std::to_string(value); }

} // namespace

bool known(const CharacterSheet& sheet) {
    for (std::uint16_t id = sp_pow; id <= sp_max_ap; ++id) {
        if (sheet.params.contains(id)) return true;
    }
    return false;
}

int height(const CharacterSheet& sheet) { return known(sheet) ? head_h + rows * row_h + foot_h : 0; }

void draw(ro::TextureImage& out, const TextRenderer& text, const CharacterSheet& sheet, int width, int y) {
    if (!known(sheet)) return;
    fill(out, pad, y + 2, width - 2 * pad, 1, slot_edge);
    text_left(out, text.render("特性能力值", 13, gold), pad, y + 19);
    const auto points = sheet.get(sp_trait_point);
    const int top = y + head_h;
    for (int i = 0; i < rows; ++i) {
        const auto id = std::uint16_t(sp_pow + i);
        const int ry = top + i * row_h;
        text_left(out, text.render(names[std::size_t(i)], 13, white), pad, ry + 15);
        text_left(out, text.render(std::to_string(sheet.get(id)), 13, white), 44, ry + 15);
        // WinStatsCommon.js pow2..crt2: "+N" only when not zero.
        if (const auto bonus = sheet.bonus.contains(id) ? sheet.bonus.at(id) : 0) {
            text_left(out, text.render(plus(bonus), 12, gold), 72, ry + 15);
        }
        const auto cost = sheet.get(std::uint16_t(sp_upow + i));
        // WinStatsCommon.js pow3..crt3: the "+" shows when 0 < cost <= trait points.
        const bool can = cost > 0 && cost <= points;
        fill(out, plus_x, ry + 2, plus_size, plus_size, can ? button : tab_off);
        frame(out, plus_x, ry + 2, plus_size, plus_size, slot_edge);
        text_at(out, text.render("+", 13, can ? white : dim), plus_x + plus_size / 2, ry + 16);
        text_left(out, text.render(std::to_string(cost), 11, dim), plus_x + plus_size + 6, ry + 15);
        const int dx = 176;
        text_left(out, text.render(derived[std::size_t(i)], 12, dim), dx, ry + 15);
        text_right(out, text.render(std::to_string(sheet.get(std::uint16_t(sp_patk + i))), 12, white), width - pad,
                   ry + 15);
    }
    fill(out, 166, top, 1, rows * row_h, slot_edge);
    const int foot = top + rows * row_h;
    text_left(out, text.render("特性點數", 13, dim), pad, foot + 18);
    text_left(out, text.render(std::to_string(points), 14, points > 0 ? gold : white), 78, foot + 18);
    text_right(out,
               text.render("AP " + std::to_string(sheet.get(sp_ap)) + " / " + std::to_string(sheet.get(sp_max_ap)), 12,
                           white),
               width - pad, foot + 18);
}

std::optional<std::uint16_t> plus_at(int lx, int ly, int y, const CharacterSheet& sheet) {
    if (!known(sheet)) return std::nullopt;
    const int top = y + head_h;
    if (lx < plus_x || lx >= plus_x + plus_size || ly < top) return std::nullopt;
    const int i = (ly - top) / row_h, inside = (ly - top) % row_h;
    if (i >= rows || inside < 2 || inside >= 2 + plus_size) return std::nullopt;
    const auto cost = sheet.get(std::uint16_t(sp_upow + i));
    if (cost <= 0 || cost > sheet.get(sp_trait_point)) return std::nullopt;
    return std::uint16_t(sp_pow + i);
}

std::array<int, 2> plus_centre(std::uint16_t id, int y) {
    const int i = id - sp_pow;
    return {plus_x + plus_size / 2, y + head_h + i * row_h + 2 + plus_size / 2};
}

ro::protocol::Bytes encode_trait_up(std::uint16_t id, std::int16_t amount) {
    // rathena src/map/packets.hpp PACKET_CZ_ADVANCED_STATUS_CHANGE: packetType,
    // type, amount (int16 each).
    return {0x24, 0x0b, std::uint8_t(id), std::uint8_t(id >> 8), std::uint8_t(amount), std::uint8_t(amount >> 8)};
}

} // namespace trait_panel
