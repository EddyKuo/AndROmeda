// Shield looks sent as item IDs (rathena pc.cpp update_look LOOK_SHIELD,
// roBrowserLegacy EquipmentRules.js getShieldPath) and the once-only skipped
// part log.
#include "world/doll_look.hpp"

#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}

// Body 4060 is a fourth job (Cardinal) with only the Guard sprite (view 1);
// body 1 also has a sprite named after item 2189.
const char* table = R"({"version": 1,
 "parts": [
  {"slot": "body", "variant": "female", "id": 4060, "spr": "b.spr", "act": "b.act"},
  {"slot": "body", "variant": "female", "id": 1, "spr": "s.spr", "act": "s.act"},
  {"slot": "shield", "variant": "female", "id": 1, "context": 4060, "spr": "g.spr", "act": "g.act"},
  {"slot": "shield", "variant": "female", "id": 1, "context": 1, "spr": "g1.spr", "act": "g1.act"},
  {"slot": "shield", "variant": "female", "id": 2189, "context": 1, "spr": "i.spr", "act": "i.act"}],
 "items": [
  {"id": 460040, "view": 1, "name": "Glacier Guard", "slots": ["shield"]},
  {"id": 2189, "view": 3, "slots": ["shield"]},
  {"id": 28950, "view": 9},
  {"id": 1201, "view": 1, "name": "Knife", "slots": ["weapon"]}]
})";
} // namespace

int main() {
    const auto db = ro::AppearanceDb::from_json(table);
    const auto female = ro::BodyVariant::female;
    using doll_look::shield_id;
    check(shield_id(db, 0, female, 4060) == 0, "no shield -> 0");
    check(shield_id(db, 1, female, 4060) == 1, "class number 1 kept");
    check(shield_id(db, 460040, female, 4060) == 1, "460040 Glacier Guard -> Guard (ClassNum 1)");
    check(shield_id(db, 2189, female, 1) == 2189, "item with its own sprite keeps the item ID");
    check(shield_id(db, 2189, female, 4060) == 2189, "no item sprite and no view 3 sprite -> as sent");
    check(shield_id(db, 1201, female, 4060) == 0, "off-hand knife is not a shield");
    check(doll_look::is_shield(db, 28950) && doll_look::is_shield(db, 465000) && doll_look::is_shield(db, 400) &&
              !doll_look::is_shield(db, 1201) && !doll_look::is_shield(db, 13000),
          "isShield ranges");

    doll_look::SkipLog log;
    check(log.first(ro::DollSlot::shield, 460040), "first shield skip logged");
    check(!log.first(ro::DollSlot::shield, 460040), "repeat shield skip silent");
    check(log.first(ro::DollSlot::hat_middle, 460040), "same ID in another slot logged");
    check(log.first(ro::DollSlot::hat_middle, 460040, true), "palette kept apart");
    check(log.size() == 3, "three distinct entries");

    if (failures) std::fprintf(stderr, "%d failure(s)\n", failures);
    return failures ? 1 : 0;
}
