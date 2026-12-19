#pragma once

// clientfix C: where the twRO archives keep an effect file that the effect
// table (roBrowserLegacy src/DB/Effects/EffectTable.js, kRO paths) names
// elsewhere. Found with tools/testing/effect_paths_scan.py against
// assets/twro/{data,data0,event}.grf (2026-12-12): of 2458 effect files, 65
// were missing, these have the same art under another path. The others are
// listed in docs/9-archive/93-logs/935-client-fixes-2026-12-12.md (C).
//
// The client tries the table's path first and these only when it is missing,
// as roBrowserLegacy src/Renderer/EffectManager.js does with a row's
// `fallback` STR files (the first one that loads; its textures beside it).

#include <array>
#include <string>
#include <string_view>
#include <vector>

namespace effect_path_fallback {

// UTF-8 folder names (the archives' CP949 names decoded).
inline constexpr std::string_view effect_sprites = "data/sprite/\xec\x9d\xb4\xed\x8c\xa9\xed\x8a\xb8/"; // 이팩트
inline constexpr std::string_view item_sprites = "data/sprite/\xec\x95\x84\xec\x9d\xb4\xed\x85\x9c/";   // 아이템
inline constexpr std::string_view npc_sprites = "data/sprite/npc/";
inline constexpr std::string_view monster_sprites = "data/sprite/\xeb\xaa\xac\xec\x8a\xa4\xed\x84\xb0/"; // 몬스터

struct Renamed {
    std::string_view from, to;
};
// Single files moved or renamed in twRO.
inline constexpr std::array<Renamed, 3> renamed{{
    // EffectTable.js ef_s_storm 'S_STORM' (RL_S_STORM): twRO data0.grf
    // keeps it in its own folder with its textures.
    {"data/texture/effect/S_STORM.str", "data/texture/effect/rl_storm/s_storm.str"},
    // EffectTable.js 683 (EF_POK_WHITE) spells the file in CP949 bytes with
    // one byte wrong ('\xc8\x5f' where 화 is C8 AD); read as Latin-1 by
    // tools/datagen/build_appearance.py it becomes this name. twRO data0.grf
    // has 폭죽_화이트데이.spr / .act.
    {"data/sprite/\xec\x9d\xb4\xed\x8c\xa9\xed\x8a\xb8/\xc3\x86\xc3\xb8\xc3\x81\xc3\x97_\xc3\x88_\xc3\x80\xc3\x8c\xc3\x86\xc2\xae"
     "\xc2\xb5\xc2\xa5\xc3\x80\xc3\x8c",
     "data/sprite/\xec\x9d\xb4\xed\x8c\xa9\xed\x8a\xb8/\xed\x8f\xad\xec\xa3\xbd_\xed\x99\x94\xec\x9d\xb4\xed\x8a\xb8\xeb\x8d\xb0"
     "\xec\x9d\xb4"},
    // EffectTable.js 13 (EF_GLASSWALL) 'effect/safetywall' becomes
    // data/texture/effect/effect/safetywall.str; twRO has it one folder up.
    {"data/texture/effect/effect/safetywall.str", "data/texture/effect/safetywall.str"},
}};

// Other paths to try, in order, after path (a sprite stem without .spr /
// .act, or a full file path) is missing.
[[nodiscard]] inline std::vector<std::string> candidates(std::string_view path) {
    std::vector<std::string> out;
    for (const auto& r : renamed) {
        if (path == r.from) out.emplace_back(r.to);
    }
    // twRO keeps some effect sprites with the item sprites (HT_SHOCKWAVE's
    // shockwave.spr, effect 145: data0.grf data/sprite/아이템/shockwave.spr).
    if (path.starts_with(effect_sprites)) {
        out.push_back(std::string(item_sprites) + std::string(path.substr(effect_sprites.size())));
    }
    // Monster projectiles (EffectTable.js absoluteSpriteName data/sprite/npc/*_bullet,
    // 15 sprites): twRO keeps them with the monsters.
    if (path.starts_with(npc_sprites)) {
        out.push_back(std::string(monster_sprites) + std::string(path.substr(npc_sprites.size())));
    }
    return out;
}

// The folder a fallback STR's textures are read from: its own (EffectManager.js
// fallbacks: texturePath = the file's folder), as data/texture/effect/<this>.
[[nodiscard]] inline std::string str_texture_folder(std::string_view str_path) {
    constexpr std::string_view root = "data/texture/effect/";
    if (!str_path.starts_with(root)) return {};
    const auto rest = str_path.substr(root.size());
    const auto slash = rest.rfind('/');
    return slash == std::string_view::npos ? std::string() : std::string(rest.substr(0, slash + 1));
}

// Client batch 11: STR texture folders (under data/texture/effect/) to try
// when the row's own folder lacks the STR's textures, in order:
//   - the STR file's own folder: EffectTable.js ef_c_marker1 (RL_C_MARKER)
//     names RL_C_MAKER/deffender and RL_C_MAKER/cm with no texturePath, so
//     roBrowserLegacy reads data/texture/effect/ome.bmp; twRO data0.grf keeps
//     ome.bmp, bback2_2.bmp, pokjuk_d.bmp and ring_b.bmp in
//     data/texture/effect/rl_c_maker/ beside the two STRs;
//   - a folder twRO keeps the same art in: EffectTable.js
//     ef_ag_storm_cannon_cast reads stormcannon/stormcannon_cast_bottom/, where
//     twRO data0.grf has only the STR; its sto_circle_00..05.bmp are in
//     stormcannon/stormcannon_bottom/ (same names, read from both STRs).
// (twRO has no sto_glow_01.tga anywhere, the cast STR's last texture.)
struct MovedFolder {
    std::string_view from, to;
};
inline constexpr std::array<MovedFolder, 1> moved_texture_folders{{
    {"stormcannon/stormcannon_cast_bottom/", "stormcannon/stormcannon_bottom/"},
}};

[[nodiscard]] inline std::vector<std::string> texture_folders(std::string_view str_path, std::string_view folder) {
    std::vector<std::string> out;
    if (auto own = str_texture_folder(str_path); !own.empty() && own != folder) out.push_back(std::move(own));
    for (const auto& m : moved_texture_folders) {
        if (folder == m.from) out.emplace_back(m.to);
    }
    return out;
}

} // namespace effect_path_fallback
