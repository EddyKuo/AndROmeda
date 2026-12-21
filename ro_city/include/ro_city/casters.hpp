#pragma once

#include "ro_city/city.hpp"

#include <cstdint>
#include <vector>

namespace ro_city {

// One character's outline that throws a shadow: its place, its edges from the
// feet in world units, and where its picture lies on the sheet.
struct Caster {
    Vec3 feet{};
    float left = 0, right = 0, top = 0, bottom = 0;
    float u0 = 0, u1 = 0; // 0..1
    float v0 = 0, v1 = 0; // pixels: the sheet still grows
};

// The outlines of all characters of a frame, side by side on one sheet.
class Casters {
public:
    static constexpr int width = 1024, most_height = 2048;

    void clear();
    // An RGBA picture whose feet are at pixel (origin_x, origin_y); scale is
    // world units a pixel. Left out when it does not fit.
    void add(const Vec3& feet, const std::uint8_t* rgba, int w, int h, int origin_x, int origin_y, float scale);

    [[nodiscard]] const std::vector<Caster>& all() const { return casters_; }
    [[nodiscard]] const std::vector<std::uint8_t>& sheet() const { return sheet_; } // a byte of alpha a pixel
    [[nodiscard]] int height() const { return int(sheet_.size() / width); }

private:
    std::vector<Caster> casters_;
    std::vector<std::uint8_t> sheet_;
    int x_ = 0, y_ = 0, row_ = 0; // the next free place, and the row's height
};

} // namespace ro_city
