#include <ro/appearance.hpp>

#include <chrono>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>

namespace {

void require(bool passed, const char* message) {
    if (!passed) throw std::runtime_error(message);
}

void write(const std::filesystem::path& path, const std::vector<unsigned char>& bytes) {
    std::filesystem::create_directories(path.parent_path());
    std::ofstream out(path, std::ios::binary);
    out.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
}

void put(std::vector<unsigned char>& bytes, unsigned value, unsigned size = 4) {
    for (unsigned i = 0; i < size; ++i) bytes.push_back(static_cast<unsigned char>((value >> (8 * i)) & 255));
}

// SPR 2.0 with one 1x1 indexed frame and a palette whose entry 1 is `red`.
std::vector<unsigned char> sprite(unsigned char red) {
    std::vector<unsigned char> bytes{'S', 'P', 0, 2};
    put(bytes, 1, 2); put(bytes, 0, 2);
    put(bytes, 1, 2); put(bytes, 1, 2); bytes.push_back(1);
    for (unsigned i = 0; i < 256; ++i) { bytes.push_back(i == 1 ? red : 0); put(bytes, 0, 3); }
    return bytes;
}

std::vector<unsigned char> palette(unsigned char red) {
    std::vector<unsigned char> bytes;
    for (unsigned i = 0; i < 256; ++i) { bytes.push_back(i == 1 ? red : 0); put(bytes, 0, 3); }
    return bytes;
}

// ACT 2.0 with one action, one frame and one layer.
std::vector<unsigned char> action() {
    std::vector<unsigned char> bytes{'A', 'C', 0, 2};
    put(bytes, 1, 2); bytes.resize(16);
    put(bytes, 1); bytes.resize(bytes.size() + 32); put(bytes, 1);
    put(bytes, 0); put(bytes, 0); put(bytes, 0); put(bytes, 0);
    put(bytes, 0xffffffff); put(bytes, 0x3f800000); put(bytes, 0); put(bytes, 0);
    put(bytes, 0xffffffff);
    return bytes;
}

template<class Function>
bool throws(Function function) {
    try {
        function();
    } catch (const std::runtime_error&) {
        return true;
    }
    return false;
}

void items() {
    const auto db = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "items": [{"id": 100, "view": 0}, {"id": 101, "view": 7, "name": "Fixture hat"}]
    })");
    const auto hat = db.item_appearance(101);
    const auto plain = db.item_appearance(100);
    require(hat && hat->view_id == 7 && hat->display_name == "Fixture hat" &&
            plain && plain->view_id == 0 && !db.item_appearance(102), "Incorrect item appearance lookup");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [], "items": [{"id": 101, "view": 7}, {"id": 101, "view": 8}]})")); }),
            "Duplicate item appearance ID accepted");
    const auto skilled = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "skills": [{"id": 28, "aegis": "AL_HEAL", "name": "Heal", "max_level": 2, "sp": [13, 16],
                    "range": [9, 9], "description": ["Heal", "^777777line^000000", "^ffffff_^000000"]}]
    })");
    const auto* heal = skilled.skill(28);
    require(heal && heal->aegis == "AL_HEAL" && heal->max_level == 2 && heal->sp.size() == 2 && heal->sp[1] == 16 &&
                heal->description.size() == 3 && heal->description[2].empty() && !skilled.skill(29),
            "Incorrect skill lookup");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [], "skills": [{"id": 1}, {"id": 1}]})")); }),
            "Duplicate skill ID accepted");
    const auto iconic = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "statuses": [{"id": 10, "name": "Blessing", "debuff": false, "timed": true,
                      "description": ["STR +10"], "icon": "blessing.tga"},
                     {"id": 3, "name": "Poison", "debuff": true}]
    })");
    const auto* blessing = iconic.status(10);
    const auto* poison = iconic.status(3);
    require(blessing && blessing->name == "Blessing" && blessing->timed && !blessing->debuff && poison &&
                blessing->icon == "blessing.tga" && blessing->description.size() == 1 && poison->icon.empty() &&
                poison->debuff && !poison->timed && !iconic.status(4),
            "Incorrect status lookup");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [], "statuses": [{"id": 1}, {"id": 1}]})")); }),
            "Duplicate status ID accepted");
    const auto effected = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "effects": [{"id": "49", "rows": [{"type": "STR", "file": "firehit%d", "rand": [1, 3], "attachedEntity": true}]},
                    {"id": "26", "rows": [{"type": "FUNC", "func": "BoltRain", "arg": "cold", "attachedEntity": true}]},
                    {"id": "312", "rows": [{"type": "CYLINDER", "textureName": "ring_white", "topSize": 0.95,
                                            "height": 8, "animation": 1, "blendMode": 2, "red": 0.7, "fade": true},
                                           {"type": "3D", "file": "effect/pok3.tga", "duplicate": 15, "fadeIn": true,
                                            "delayStart": 100},
                                           {"type": "QuadHorn", "textureFile": "effect/ice.tga", "height": [2.8, 3.3],
                                            "blendMode": 8}]},
                    {"id": "ef_x", "rows": [{"type": "SPR", "file": "bless", "head": true, "yOffset": -120,
                                             "duration": 1500}]}],
        "skill_effects": [{"id": 19, "hitEffectId": ["49"], "damageEffectIdOnTarget": ["31"],
                           "groundEffectIdByLevel": ["30"]},
                          {"id": 34, "effectId": ["ef_x"]}],
        "skill_units": [{"id": 126, "effects": ["315"]}],
        "status_effects": [{"id": 722, "loop": ["unlimit_loop_bottom", "unlimit_loop"]},
                           {"id": 1258, "start": ["a"], "loop": ["b"]}],
        "battlegrounds": [{"name": "Tierra Gorge", "display": "T", "sizes": [6, 6], "applies": [true, false, true],
                           "condition": [2, 80, 0], "rewards": ["w", "d", "l"], "goal": "g", "picture": "bat_a01.bmp"}],
        "skill_tree": [{"job": 0, "name": "Novice", "slots": [[0, 1], [7, 142]]},
                       {"job": 5, "name": "Merchant", "parent": 0, "slots": [[0, 36], [1, 37]]},
                       {"job": 10, "name": "Blacksmith", "parent": 5, "slots": [[3, 94]]}]
    })");
    const auto* fire = effected.effect("49");
    const auto* named = effected.effect("ef_x");
    const auto* bolt = effected.skill_effects(19);
    require(fire && fire->size() == 1 && !(*fire)[0].sprite && (*fire)[0].rand[1] == 3 && (*fire)[0].attached &&
                named && (*named)[0].sprite && (*named)[0].head && (*named)[0].y_offset == -120 &&
                (*named)[0].duration == 1500 && !effected.effect("50") && bolt && bolt->hit == std::vector<std::string>{"49"} &&
                bolt->damage_on_target.size() == 1 && bolt->ground_by_level.size() == 1 && effected.skill_effects(34)->on_target[0] == "ef_x" &&
                !effected.skill_effects(5) && effected.skill_unit_effects(126) &&
                (*effected.skill_unit_effects(126))[0] == "315" && !effected.skill_unit_effects(127),
            "Incorrect effect lookup");
    const auto* cold = effected.effect("26");
    require(cold && cold->size() == 1 && (*cold)[0].func == "BoltRain" && (*cold)[0].func_arg == "cold" &&
                (*cold)[0].attached,
            "Incorrect FUNC row");
    const auto* unlimit = effected.status_effects(722);
    require(unlimit && unlimit->start.empty() && unlimit->loop.size() == 2 && unlimit->loop[1] == "unlimit_loop" &&
                effected.status_effects(1258)->start[0] == "a" && !effected.status_effects(1),
            "Incorrect status effects");
    const auto& bgs = effected.battlegrounds();
    require(bgs.size() == 1 && bgs[0].name == "Tierra Gorge" && bgs[0].sizes[1] == 6 && bgs[0].applies[0] &&
                !bgs[0].applies[1] && bgs[0].condition[1] == 80 && bgs[0].rewards[2] == "l" &&
                bgs[0].picture == "bat_a01.bmp",
            "Incorrect battlegrounds");
    const auto pages = effected.skill_tree_pages(10);
    require(pages.size() == 3 && pages[0]->name == "Novice" && pages[0]->cells.at(7) == 142 && pages[1]->job == 5 &&
                pages[2]->cells.at(3) == 94 && effected.skill_tree_pages(4).empty() &&
                effected.skill_tree_pages(0).size() == 1,
            "Incorrect skill tree");
    const auto* ring = effected.effect("312");
    require(ring && (*ring)[0].cylinder && (*ring)[0].file == "ring_white" &&
                (*ring)[0].cylinder_shape.height == 8 && (*ring)[0].cylinder_shape.animation == 1 &&
                (*ring)[0].cylinder_shape.blend == 2 && (*ring)[0].cylinder_shape.color[0] == 0.7f &&
                (*ring)[0].cylinder_shape.color[1] == 1 && (*ring)[0].cylinder_shape.fade &&
                (*ring)[0].cylinder_shape.alpha_max == 1 && (*ring)[0].cylinder_shape.sides == 20,
            "Incorrect cylinder row");
    require((*ring)[1].three_d && (*ring)[1].file == "effect/pok3.tga" && (*ring)[1].numbers.at("duplicate") == 15 &&
                (*ring)[1].numbers.at("fadeIn") == 1 && (*ring)[1].delay == 100,
            "Incorrect 3D row");
    require((*ring)[2].quad_horn && (*ring)[2].file == "effect/ice.tga" && (*ring)[2].numbers.at("height[1]") == 3.3 &&
                (*ring)[2].numbers.at("blendMode") == 8,
            "Incorrect QuadHorn row");
    // PRIM, WATERFALL, TRAIL (with a spawn row) and AREA_SPAWN rows.
    const auto prims = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "effects": [{"id": "17", "rows": [{"type": "PRIM", "prim": "sphere", "texture": "x", "frames": 30,
                                           "color": [10, 20, 30], "spin": 3}]},
                    {"id": "349", "rows": [{"type": "WATERFALL", "variant": "dark-small", "vertical": true}]},
                    {"id": "123", "rows": [{"type": "TRAIL", "speed": 24, "stopAtTarget": true, "spawn": [
                        {"type": "QuadHorn", "textureFile": "effect/stone.bmp", "duration": 670, "height": [0.6, 1.0]},
                        {"type": "STR", "file": "skipped"}]}]},
                    {"id": "ef_f", "rows": [{"type": "AREA_SPAWN", "spawnEffectId": "ef_d", "areaByLevel": [3, 5]}]}]
    })");
    const auto& prim = (*prims.effect("17"))[0];
    const auto& fall = (*prims.effect("349"))[0];
    const auto& trail = (*prims.effect("123"))[0];
    const auto& area = (*prims.effect("ef_f"))[0];
    require(prim.prim && prim.shape == "sphere" && prim.file == "x" && prim.numbers.at("color[2]") == 30 &&
                prim.numbers.at("spin") == 3 && fall.waterfall && fall.shape == "dark-small" &&
                fall.numbers.at("vertical") == 1 && trail.trail && trail.numbers.at("stopAtTarget") == 1 &&
                trail.spawn.size() == 1 && trail.spawn[0].quad_horn && trail.spawn[0].file == "effect/stone.bmp" &&
                trail.spawn[0].duration == 670 && trail.spawn[0].numbers.at("height[1]") == 1.0 && area.area_spawn &&
                area.file == "ef_d" && area.numbers.at("areaByLevel[1]") == 5,
            "Incorrect PRIM, WATERFALL, TRAIL or AREA_SPAWN row");
    // RSM rows (RsmEffect.js): the model file as written, size among the numbers.
    const auto models = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "effects": [{"id": "ef_trap_01", "rows": [{"type": "RSM", "file": "a\\b01", "attachedEntity": true}]},
                    {"id": "ef_m", "rows": [{"type": "RSM2", "file": "event/c", "size": 2}]}]
    })");
    const auto& trap = (*models.effect("ef_trap_01"))[0];
    const auto& sized = (*models.effect("ef_m"))[0];
    require(trap.rsm && trap.file == "a\\b01" && trap.attached && !trap.prim && sized.rsm && sized.file == "event/c" &&
                sized.numbers.at("size") == 2,
            "Incorrect RSM row");
    // 3D rows with a sprite (ThreeDEffect.js): absoluteSpriteName is a full
    // path and wins over spriteName (under data/sprite/이팩트/).
    const auto sprites = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "effects": [{"id": "47", "rows": [{"type": "3D", "absoluteSpriteName": "data/sprite/a/torch_01",
                                           "spriteName": "x", "playSprite": true, "duration": 600}]},
                    {"id": "48", "rows": [{"type": "3D", "spriteName": "y"}]}]
    })");
    const auto& torch = (*sprites.effect("47"))[0];
    const auto& by_name = (*sprites.effect("48"))[0];
    require(torch.three_d && torch.sprite_3d && torch.sprite_absolute && torch.file == "data/sprite/a/torch_01" &&
                torch.numbers.at("playSprite") == 1 && by_name.sprite_3d && !by_name.sprite_absolute && by_name.file == "y",
            "Incorrect 3D sprite row");
    // shadowTexture draws data/sprite/shadow; fileList keeps its textures.
    const auto extra = ro::AppearanceDb::from_json(R"({
        "version": 1, "parts": [],
        "effects": [{"id": "22", "rows": [{"type": "3D", "shadowTexture": true, "absoluteSpriteName": "z"}]},
                    {"id": "93", "rows": [{"type": "3D", "fileList": ["effect/a.bmp", "effect/b.bmp"], "frameDelay": 10}]}]
    })");
    const auto& shadow = (*extra.effect("22"))[0];
    const auto& listed = (*extra.effect("93"))[0];
    require(shadow.sprite_3d && shadow.sprite_absolute && shadow.file == "data/sprite/shadow" &&
                listed.file_list == std::vector<std::string>{"effect/a.bmp", "effect/b.bmp"} &&
                listed.numbers.at("frameDelay") == 10,
            "Incorrect shadowTexture / fileList row");
    // Malformed JSON surfaces as std::runtime_error, not nlohmann's exception type.
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json("{")); }), "Parse error escaped");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({"version": 1, "parts": [{"id": 1}]})")); }),
            "Missing slot escaped");
}

void equipment() {
    const auto db = ro::AppearanceDb::from_json(R"({
        "version": 1,
        "parts": [
            {"slot": "body", "variant": "male", "id": 1, "spr": "b.spr", "act": "b.act"},
            {"slot": "shield", "variant": "male", "id": 1, "context": 1, "spr": "g.spr", "act": "g.act"},
            {"slot": "shield", "variant": "male", "id": 2189, "context": 1, "spr": "s.spr", "act": "s.act"},
            {"slot": "weapon", "variant": "male", "id": 2, "context": 1, "spr": "w.spr", "act": "w.act"},
            {"slot": "hat_top", "variant": "male", "id": 7, "spr": "h.spr", "act": "h.act"}
        ],
        "items": [
            {"id": 1101, "view": 2, "name": "Sword", "slots": ["weapon"], "resource": "sword"},
            {"id": 2101, "view": 1, "slots": ["shield"]},
            {"id": 2189, "view": 6, "slots": ["shield"]},
            {"id": 2190, "view": 5, "slots": ["shield"]},
            {"id": 5000, "view": 7, "slots": ["hat_top", "hat_middle"]},
            {"id": 501, "view": 0}
        ],
        "jobs": [{"id": 1, "name": "SWORDMAN", "sprite": "s"}, {"id": 0, "name": "NOVICE", "sprite": "n"}]
    })");
    const auto male = ro::BodyVariant::male;
    require(db.jobs().size() == 2 && db.jobs()[0].id == 0 && db.jobs()[1].name == "SWORDMAN", "Job list");
    const auto all = db.items();
    require(all.size() == 6 && all.front().first == 501 && all.back().first == 5000, "Item list order");
    const auto hat = db.item_appearance(5000);
    require(hat && hat->equip_slots.size() == 2 && hat->equip_slots[0] == ro::DollSlot::hat_top &&
            hat->equip_slots[1] == ro::DollSlot::hat_middle && db.item_appearance(501)->equip_slots.empty(), "Item slots");
    require(db.has_part(ro::DollSlot::weapon, male, 2, 1) && !db.has_part(ro::DollSlot::weapon, male, 2, 0) &&
            !db.has_part(ro::DollSlot::weapon, ro::BodyVariant::female, 2, 1), "has_part");
    require(db.item_appearance(1101)->resource_name == "sword" && db.item_appearance(501)->resource_name.empty(),
            "Item resource name");
    const ro::ItemAppearance low_mid{1, "", {ro::DollSlot::hat_bottom, ro::DollSlot::hat_middle}, ""};
    require(ro::drawn_slot(*hat) == ro::DollSlot::hat_top && ro::drawn_slot(low_mid) == ro::DollSlot::hat_middle &&
            ro::occupies(low_mid, ro::DollSlot::hat_bottom) && !ro::occupies(low_mid, ro::DollSlot::hat_top) &&
            !ro::drawn_slot(*db.item_appearance(501)), "Headgear draws in its highest slot");
    require(db.highest_id(ro::DollSlot::shield) == 2189 && db.highest_id(ro::DollSlot::robe) == 0, "highest_id");
    require(db.equip_id(ro::DollSlot::weapon, 1101, male, 1) == 2u, "Weapon uses ClassNum");
    require(db.equip_id(ro::DollSlot::shield, 2101, male, 1) == 1u, "Shield falls back to ClassNum");
    require(db.equip_id(ro::DollSlot::shield, 2189, male, 1) == 2189u, "Shield prefers item sprite");
    require(!db.equip_id(ro::DollSlot::shield, 2190, male, 1), "Shield without sprite");
    require(db.equip_id(ro::DollSlot::hat_top, 5000, male, 1) == 7u && !db.equip_id(ro::DollSlot::hat_top, 501, male, 1),
            "Headgear uses ClassNum, view 0 draws nothing");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({"version": 1, "parts": [],
        "items": [{"id": 1, "view": 1, "slots": ["armor"]}]})")); }), "Unknown item slot accepted");
}

ro::Appearance character(std::uint32_t body) {
    ro::Appearance appearance{ro::BodyVariant::male, {}, {}, {}};
    appearance.ids[static_cast<std::size_t>(ro::DollSlot::body)] = body;
    return appearance;
}

void resolve(const std::filesystem::path& root) {
    write(root / "body.spr", sprite(10)); write(root / "body.act", action());
    write(root / "head.spr", sprite(20)); write(root / "head.act", action());
    write(root / "doram_head.spr", sprite(30)); write(root / "doram_head.act", action());
    write(root / "head_3.pal", palette(40));
    write(root / "doram_head_3.pal", palette(50));
    ro::Vfs files;
    files.mount_directory(root);
    // Body 0 is human; body 4218 is Doram with its own (context-scoped) head 1.
    // Human head 2 and its palette are unscoped; the Doram palette is job-scoped.
    const auto db = ro::AppearanceDb::from_json(R"({"version": 1,
        "parts": [
          {"slot": "body", "variant": "any", "id": 0, "spr": "body.spr", "act": "body.act"},
          {"slot": "body", "variant": "any", "id": 4218, "spr": "body.spr", "act": "body.act"},
          {"slot": "head", "variant": "any", "id": 2, "spr": "head.spr", "act": "head.act"},
          {"slot": "head", "variant": "any", "id": 1, "context": 4218, "spr": "doram_head.spr", "act": "doram_head.act"}
        ],
        "palettes": [
          {"slot": "head", "variant": "any", "context": 2, "id": 3, "pal": "head_3.pal"},
          {"slot": "head", "variant": "any", "context": 1, "id": 3, "job": 4218, "pal": "doram_head_3.pal"}
        ]})");
    const auto head = static_cast<std::size_t>(ro::DollSlot::head);
    const auto hat = static_cast<std::size_t>(ro::DollSlot::hat_top);

    // Palette 0 keeps the built-in colors; equipment ID 0 means empty.
    auto human = character(0);
    human.ids[head] = 2;
    human.ids[hat] = 0;
    human.hair_palette = 0;
    auto resolved = db.resolve(files, human);
    require(resolved.assets.size() == 2 && resolved.skipped.empty(), "Palette 0 or empty slot mishandled");
    require(resolved.assets[1].sprite.palette[1][0] == 20, "Palette 0 replaced the built-in palette");
    human.hair_palette = 3;
    resolved = db.resolve(files, human);
    require(resolved.assets[1].sprite.palette[1][0] == 40, "Hair palette not applied");

    // A part without a mapping is skipped and reported; the body still resolves.
    human.ids[hat] = 999;
    resolved = db.resolve(files, human);
    require(resolved.assets.size() == 2 && resolved.skipped.size() == 1 &&
            resolved.skipped[0].slot == ro::DollSlot::hat_top && resolved.skipped[0].id == 999,
            "Missing part was not skipped");
    require(!resolved.compose({}).empty(), "Resolved doll draws nothing");

    // The Doram body never borrows the human head set or human palettes.
    auto doram = character(4218);
    doram.ids[head] = 2;
    resolved = db.resolve(files, doram);
    require(resolved.assets.size() == 1 && resolved.skipped.size() == 1, "Doram fell back to a human head");
    doram.ids[head] = 1;
    doram.hair_palette = 3;
    resolved = db.resolve(files, doram);
    require(resolved.assets.size() == 2 && resolved.assets[1].sprite.palette[1][0] == 50,
            "Doram head or palette resolved incorrectly");

    // review ro_core#5: a palette without a mapping keeps the part and its
    // own colours (head and body), and is reported.
    human.ids[hat] = 0;
    human.hair_palette = 9;
    human.body_palette = 8;
    resolved = db.resolve(files, human);
    require(resolved.assets.size() == 2 && resolved.skipped.empty() && resolved.skipped_palettes.size() == 2 &&
                resolved.assets[0].sprite.palette[1][0] == 10 && resolved.assets[1].sprite.palette[1][0] == 20,
            "Missing palette dropped the part");

    // review ro_core#4: a head with palettes of its own (context 2) does not
    // borrow an unscoped palette of the same number.
    const auto scoped = ro::AppearanceDb::from_json(R"({"version": 1,
        "parts": [
          {"slot": "body", "variant": "any", "id": 0, "spr": "body.spr", "act": "body.act"},
          {"slot": "head", "variant": "any", "id": 2, "spr": "head.spr", "act": "head.act"},
          {"slot": "head", "variant": "any", "id": 4, "spr": "head.spr", "act": "head.act"}
        ],
        "palettes": [
          {"slot": "head", "variant": "any", "context": 2, "id": 3, "pal": "head_3.pal"},
          {"slot": "head", "variant": "any", "id": 5, "pal": "doram_head_3.pal"}
        ]})");
    auto plain = character(0);
    plain.ids[head] = 2;
    plain.hair_palette = 5;
    resolved = scoped.resolve(files, plain);
    require(resolved.assets.size() == 2 && resolved.assets[1].sprite.palette[1][0] == 20 &&
                resolved.skipped_palettes.size() == 1,
            "Context-scoped head used an unscoped palette");
    plain.ids[head] = 4; // no palettes of its own: the unscoped one applies
    resolved = scoped.resolve(files, plain);
    require(resolved.assets[1].sprite.palette[1][0] == 50 && resolved.skipped_palettes.empty(),
            "Unscoped palette not applied");

    // The body stays mandatory.
    require(throws([&] { static_cast<void>(db.resolve(files, character(7))); }), "Unknown body accepted");

    // NPCs and monsters: a body-only doll from the actor table.
    const auto actors = ro::AppearanceDb::from_json(R"({"version": 1, "parts": [],
        "actors": [{"id": 1002, "spr": "body.spr", "act": "body.act"}]})");
    require(actors.has_actor(1002) && !actors.has_actor(1003) && actors.actor_count() == 1, "Actor lookup");
    const auto poring = actors.resolve_actor(files, 1002);
    require(poring.assets.size() == 1 && !poring.compose({}).empty(), "Actor doll draws nothing");
    require(throws([&] { static_cast<void>(actors.resolve_actor(files, 1003)); }), "Unknown actor accepted");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({"version": 1, "parts": [],
        "actors": [{"id": 1, "spr": "a.spr", "act": "a.act"}, {"id": 1, "spr": "b.spr", "act": "b.act"}]})")); }),
            "Duplicate actor accepted");
    // 318-gr2.md: jobs drawn as a Granny model.
    const auto models = ro::AppearanceDb::from_json(R"({"version": 1, "parts": [],
        "actor_models": [{"id": 722, "model": "data/model/3dmob/guildflag90_1.gr2"}]})");
    require(models.actor_model(722) == "data/model/3dmob/guildflag90_1.gr2" && models.actor_model(1002).empty() &&
                actors.actor_model(722).empty(),
            "Actor model lookup");
    require(throws([] { static_cast<void>(ro::AppearanceDb::from_json(R"({"version": 1, "parts": [],
        "actor_models": [{"id": 1, "model": "a.spr"}]})")); }),
            "Actor model without .gr2 accepted");

    // Items on the ground: data/sprite/<item folder>/<resource>.spr.
    const auto folder = root / "data" / "sprite" / std::filesystem::path(u8"\uc544\uc774\ud15c");
    std::filesystem::create_directories(folder);
    write(folder / "apple.spr", sprite(60));
    write(folder / "apple.act", action());
    ro::Vfs with_items;
    with_items.mount_directory(root);
    const auto items = ro::AppearanceDb::from_json(R"({"version": 1, "parts": [], "items": [
        {"id": 512, "view": 0, "name": "Apple", "resource": "apple"},
        {"id": 513, "view": 0, "name": "Banana", "resource": "banana"},
        {"id": 514, "view": 0, "name": "Grape"}]})");
    const auto apple = items.resolve_item(with_items, 512);
    require(apple.assets.size() == 1 && !apple.compose({}).empty(), "Item doll draws nothing");
    require(throws([&] { static_cast<void>(items.resolve_item(with_items, 513)); }), "Missing item sprite accepted");
    require(throws([&] { static_cast<void>(items.resolve_item(with_items, 514)); }), "Item without resource accepted");
    require(throws([&] { static_cast<void>(items.resolve_item(with_items, 999)); }), "Unknown item accepted");
}

} // namespace

void weapon_types() {
    const auto db = ro::AppearanceDb::from_json(R"({"version":1,"parts":[],"sound_tables":{
        "weapon_type":{"31":["1"]},"weapon":{"1":["attack_short_sword.wav"]},"job_hit":{"0":["player_clothes.wav"]}}})");
    using Table = ro::AppearanceDb::SoundTable;
    require(db.weapon_type(31) == 1 && db.weapon_type(4) == 4 && db.weapon_type(99) == 0, "weapon type");
    require(db.sounds(Table::weapon, 1).size() == 1 && db.sounds(Table::job_hit, 0).front() == "player_clothes.wav" &&
                db.sounds(Table::weapon_hit, 1).empty(),
            "sound tables");
}

int main() try {
    items();
    weapon_types();
    equipment();
    const auto tick = std::chrono::steady_clock::now().time_since_epoch().count();
    const auto root = std::filesystem::temp_directory_path() / ("ro_appearance_test_" + std::to_string(tick));
    try {
        resolve(root);
    } catch (...) {
        std::filesystem::remove_all(root);
        throw;
    }
    std::filesystem::remove_all(root);
    std::cout << "appearance item, palette, fallback and skip checks passed\n";
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
