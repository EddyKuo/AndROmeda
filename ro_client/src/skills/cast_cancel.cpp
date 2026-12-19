// cast_cancel.hpp: what a cancelled cast removes.
#include "skills/cast_cancel.hpp"

#include <algorithm>
#include <array>

namespace cast_cancel {

bool listed(std::string_view effect_id) {
    static constexpr std::array<std::string_view, 19> ids{"12",  "1709", "54",  "55",  "56",  "57",  "58",
                                                          "59",  "830",  "2368", "454", "60",  "513", "831",
                                                          "840", "841",  "842", "843", "845"};
    return std::ranges::find(ids, effect_id) != ids.end();
}

bool removes(const ro::EffectRow& row, const effect_order::Tag& tag, std::uint32_t caster) {
    if (!caster || tag.owner != caster) return false;
    return listed(tag.effect_id) || effect_order::cast_loop(row);
}

} // namespace cast_cancel
