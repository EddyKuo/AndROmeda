#include "ro_city/casters.hpp"

#include <algorithm>

namespace ro_city {

void Casters::clear() {
    casters_.clear();
    sheet_.clear();
    x_ = y_ = row_ = 0;
}

void Casters::add(const Vec3& feet, const std::uint8_t* rgba, int w, int h, int origin_x, int origin_y, float scale) {
    constexpr int gap = 2; // so that neighbours do not show at the edges
    if (w <= 0 || h <= 0 || w + gap > width) return;
    int x = x_, y = y_, row = row_;
    if (x + w + gap > width) x = 0, y += row, row = 0;
    if (y + h + gap > most_height) return;
    row = std::max(row, h + gap);
    if (const auto needed = std::size_t(width) * std::size_t(y + row); sheet_.size() < needed) sheet_.resize(needed);
    for (int r = 0; r < h; ++r) {
        auto* out = &sheet_[std::size_t(width) * std::size_t(y + r) + std::size_t(x)];
        const auto* in = rgba + std::size_t(r) * std::size_t(w) * 4;
        for (int c = 0; c < w; ++c) out[c] = in[c * 4 + 3];
    }
    Caster caster;
    caster.feet = feet;
    caster.left = float(-origin_x) * scale, caster.right = float(w - origin_x) * scale;
    caster.top = float(origin_y) * scale, caster.bottom = float(origin_y - h) * scale;
    caster.u0 = float(x) / width, caster.u1 = float(x + w) / width;
    caster.v0 = float(y), caster.v1 = float(y + h);
    casters_.push_back(caster);
    x_ = x + w + gap, y_ = y, row_ = row;
}

} // namespace ro_city
