#pragma once

#include "ro/sprite_raster.hpp"

#include <cstdint>
#include <filesystem>
#include <iosfwd>
#include <optional>
#include <unordered_map>

// Element icons over monsters' heads (339-mob-elements.md). This client's own
// feature: neither the original client nor roBrowserLegacy draws them, so the
// pictures are drawn here (twRO's GRF has no element icons).
namespace mob_elements {

// rathena src/map/map.hpp e_element (ELE_NEUTRAL 0 .. ELE_UNDEAD 9).
inline constexpr int element_count = 10;

struct Element {
    int element = 0; // e_element
    int level = 1;   // 1..4
    bool operator==(const Element&) const = default;
};

// mob_element_db.tsv (tools/datagen/build_mob_elements.py): the element a
// monster spawns with. A server does not tell the client when a skill changes
// it (NPC_CHANGEWATER ...), so the icon keeps showing the original one.
class Table {
public:
    std::size_t load(const std::filesystem::path& path);
    std::size_t read(std::istream& in); // skips comments and lines that are not valid
    [[nodiscard]] std::optional<Element> find(std::uint32_t monster) const;
    [[nodiscard]] std::size_t size() const { return by_monster_.size(); }

private:
    std::unordered_map<std::uint32_t, Element> by_monster_;
};

// Logical pixels: a round badge with one dot per element level under it.
inline constexpr unsigned icon_w = 16, icon_h = 21;

// The badge, its origin in the middle of the lower edge. `scale` is
// ui_scale::current(): above 1 the image carries a copy at that size
// (TextureImage::detail), as the text does.
[[nodiscard]] ro::RasterImage icon(Element element, float scale = 1);

} // namespace mob_elements
