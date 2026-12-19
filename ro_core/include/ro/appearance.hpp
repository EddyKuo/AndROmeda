#pragma once

#include "ro/grf.hpp"
#include "ro/paperdoll.hpp"

#include <array>
#include <map>
#include <optional>
#include <string>
#include <vector>

namespace ro {

enum class BodyVariant { female, male };

using AppearanceIds = std::array<std::optional<std::uint32_t>,
                                 static_cast<std::size_t>(DollSlot::count)>;

struct Appearance {
    BodyVariant variant;
    // ID 0 in an equipment slot (headgear, robe, shield, weapon and its effects)
    // means "nothing equipped", as rAthena sends it. Body and head IDs are used as is.
    AppearanceIds ids;
    // Palette 0 keeps the sprite's built-in colors.
    std::optional<std::uint32_t> body_palette, hair_palette;
};

struct SkippedPart {
    DollSlot slot;
    std::uint32_t id;
    std::string reason;
};

struct AppearanceArt {
    Sprite sprite;
    Animation animation;
};

struct ItemAppearance {
    std::uint32_t view_id;     // iteminfo ClassNum
    std::string display_name;
    // Slots the item is drawn in, from the server item database; empty when
    // the generator had no location for it.
    std::vector<DollSlot> equip_slots;
    // iteminfo identifiedResourceName; the inventory icon is
    // data/texture/<UI folder>/item/<resource_name>.bmp. Empty when unknown.
    std::string resource_name;
};

// The slot an item is drawn in. An item worn in several headgear slots is
// drawn only in the highest one (top, then middle, then bottom) and blanks
// the others (rathena/src/map/pc.cpp pc_set_costume_view and the normal
// headgear block before it). Otherwise the first of weapon, shield, robe.
[[nodiscard]] std::optional<DollSlot> drawn_slot(const ItemAppearance& item);
// Whether the item takes up this slot (drawn there or blanking it).
[[nodiscard]] bool occupies(const ItemAppearance& item, DollSlot slot);

// A skill from the client's skillinfoz tables (skillinfolist.lub,
// skilldescript.lub). sp and range are per level, starting at level 1.
// Effects drawn while a status is on (table "status_effects" [{id, start,
// loop}], from roBrowserLegacy src/DB/Status/StatusEffectTable.js): start
// plays each time the status starts; loop plays on the unit until it ends.
struct StatusEffects {
    std::vector<std::string> start, loop;
};

// One battleground of the queue window (table "battlegrounds" [{name,
// display, sizes, applies, condition, rewards, goal, picture}], from the
// client's entryqueue/entryqueuelist.lub EntryQueueList, in its order; the
// fields rustnarok-client src/lua.rs battlegrounds reads). name is what
// CZ_REQ_ENTRY_QUEUE_APPLY sends; applies: alone, party, guild; condition:
// EnterCondType (1 up to a level, 2 from a level, 3 a range) and its two values;
// rewards: win, draw, loss.
struct Battleground {
    std::string name, display, goal, picture;
    std::array<int, 2> sizes{};
    std::array<bool, 3> applies{};
    std::array<int, 3> condition{};
    std::array<std::string, 3> rewards;
};

// One job's page of the skill tree (table "skill_tree" [{job, name,
// parent, slots: [[slot, skill], ...]}], from skilltreeview.lub): slots on a
// grid seven wide (cells: slot -> skill); parent is the job whose page comes before it.
struct SkillTreePage {
    std::uint32_t job = 0;
    std::string name;
    std::optional<std::uint32_t> parent;
    std::map<int, std::uint32_t> cells;
};

struct SkillInfo {
    std::uint32_t id = 0;
    std::string aegis; // e.g. NV_BASIC; the icon is data/texture/<UI folder>/item/<aegis>.bmp
    std::string name;
    std::uint32_t max_level = 0;
    std::vector<int> sp, range;
    std::vector<std::string> description; // raw lines, with ^RRGGBB colour codes
    // What it needs first (skill, level): skillinfolist.lub _NeedSkillList,
    // and NeedSkillList where a job differs (job -> list).
    std::vector<std::pair<std::uint32_t, int>> needs;
    std::map<std::uint32_t, std::vector<std::pair<std::uint32_t, int>>> job_needs;
    // The job's own list when it has one, else the common one.
    [[nodiscard]] const std::vector<std::pair<std::uint32_t, int>>& needs_for(std::uint32_t job) const {
        const auto found = job_needs.find(job);
        return found == job_needs.end() ? needs : found->second;
    }
};

struct JobInfo {
    std::uint32_t id;
    std::string name;   // reference constant, e.g. SWORDMAN
    std::string sprite; // body sprite file stem (Korean in official data)
    std::string title;  // datainfo/pcjobname.lub name (English in twRO), may be empty
};

struct ResolvedAppearance {
    // A DrawCommand asset ID indexes this vector; palette overrides are already applied.
    std::vector<AppearanceArt> assets;
    // Parts other than the body that could not be resolved are left out of the
    // doll and listed here instead of failing the whole character.
    std::vector<SkippedPart> skipped;
    // Body or hair palettes that could not be loaded (id = the palette
    // number); those parts keep their own colours (review ro_core#5).
    std::vector<SkippedPart> skipped_palettes;
    [[nodiscard]] std::vector<DrawCommand> compose(const DollPose& pose) const;
    // The body frame compose draws, with its sound name ("" for none; "atk"
    // means the weapon's attack sound).
    struct Sounded {
        BodyFrame frame;
        std::string sound;
    };
    [[nodiscard]] std::optional<Sounded> body_frame(const DollPose& pose) const;

private:
    friend class AppearanceDb;
    [[nodiscard]] DollLayers layers() const;
    struct Part {
        std::uint32_t asset, accessory;
    };
    std::array<std::optional<Part>, static_cast<std::size_t>(DollSlot::count)> slots_;
};

// A status icon's title from the client's stateiconinfo.lub (table
// "statuses" [{id, name, debuff, timed, description, icon}]); id is the
// EFST value; icon is a file under data/texture/effect/.
struct StatusIconInfo {
    std::uint32_t id = 0;
    std::string name;
    bool debuff = false, timed = false;
    std::vector<std::string> description;
    std::string icon;
};

// One drawable row of a skill effect (table "effects" [{id, rows}], from
// roBrowserLegacy src/DB/Effects/EffectTable.js): an STR file under
// data/texture/effect/ (textures under texture_path there), or an SPR/ACT
// pair under data/sprite/이팩트/. "%d" in file is replaced by a number in
// rand. Times in milliseconds; offsets in pixels.
struct EffectRow {
    bool sprite = false; // SPR
    bool cylinder = false; // CYLINDER (file = textureName)
    bool three_d = false;  // 3D (file under data/texture/)
    // FUNC rows this project draws: func is the roBrowserLegacy renderer class
    // (BoltRain), arg its kind (cold, fire).
    std::string func, func_arg;
    // WAV rows: the sound under data/wav/ (without .wav; %d from rand),
    // played delay ms after the effect starts.
    std::string sound;
    bool two_d = false;     // 2D (TwoDEffect.js): a 3D row whose x/y turn with the camera
    bool sprite_3d = false; // 3D with spriteName: file is the sprite under data/sprite/이팩트/
    // 3D with absoluteSpriteName (ThreeDEffect.js, the torch of effect 47):
    // sprite_3d too, but file is the sprite's full path (without .spr/.act).
    bool sprite_absolute = false;
    // 3D with fileList: textures under data/texture/ shown in turn, one per
    // frameDelay ms (ThreeDEffect.js). With shadowTexture the row draws
    // data/sprite/shadow (sprite_3d, sprite_absolute) on the ground.
    std::vector<std::string> file_list;
    bool quad_horn = false; // QuadHorn (file = textureFile, under data/texture/); else STR
    // Drawn by ro_client/src/effects/prim_effects.cpp, every number kept in numbers:
    // PRIM (EffectPrim.js; file = texture under data/texture/effect/, shape =
    // prim: ring, sphere or quad), WATERFALL (WaterfallEffect.js; shape =
    // variant, numbers "vertical"), TRAIL (Trail.js; spawn = its rows, read
    // like the table's) and AREA_SPAWN (AreaSpawner.js; file = spawnEffectId).
    bool prim = false, waterfall = false, trail = false, area_spawn = false;
    // RSM / RSM2 (RsmEffect.js): file is the model under data/model/ (without
    // .rsm, legacy backslashes kept); numbers "size" scales it.
    bool rsm = false;
    std::string shape;
    std::vector<EffectRow> spawn;
    // 3D and QuadHorn rows: every number or boolean field of the row
    // (booleans as 0 or 1; arrays of numbers as "key[0]", "key[1]", ...),
    // read as roBrowserLegacy ThreeDEffect.js and QuadHorn.js do.
    std::map<std::string, double> numbers;
    // CYLINDER fields (roBrowserLegacy src/Renderer/Effects/Cylinder.js):
    // sizes, height and positions in cells; angles in degrees.
    struct Cylinder {
        float top = 0, bottom = 0, height = 0, alpha_max = 1, repeat_x = 1;
        std::array<float, 3> color{1, 1, 1}, angle{}, pos{};
        int animation = 0, blend = 0, total_sides = 20, sides = 20;
        bool fade = false, rotate = false;
    } cylinder_shape;
    std::string file, texture_path;
    std::array<int, 2> rand{};
    bool attached = false, head = false, repeat = false;
    int duration = 0, delay = 0;
    // xOffset / yOffset: SPR rows in pixels; ez2 STR rows in client units
    // (5 to a cell, StrEffect.js layout).
    float x_offset = 0, y_offset = 0;
};
// Effect IDs per skill (table "skill_effects" [{id, effectId: [..], ...}],
// from roBrowserLegacy src/DB/Skills/SkillEffect.js): numbers or effect names.
struct SkillEffects {
    std::vector<std::string> on_target, on_caster, hit, success, success_on_caster, damage_on_target, ground;
    // damageEffectIdOnCaster; groundEffectIdByLevel (one per level, the last
    // for higher levels: played at the cell from the ground skill packet).
    std::vector<std::string> damage_on_caster, ground_by_level;
    // beginCastEffectId (on the caster when a cast starts), castAuraEffectId
    // (in place of the element's cast aura) and hideCastAura (no aura).
    std::vector<std::string> begin_cast, cast_aura;
    bool hide_cast_aura = false;
    // skill-hit-items (EffectManager.js): hitEffectIdOnCaster and
    // firstHitEffectId (spamSkillHit, with each hit that lands; the first
    // only with hit 0), beforeHitEffectId / ...OnCaster (spamSkillBeforeHit,
    // as each hit starts), releaseEffectId (spamSkillRelease, as the damage
    // packet arrives, hit or miss), successEffectIdOnCasterByLevel /
    // ...OnTargetByLevel (spamSkillSuccess, one per level, the last for
    // higher levels).
    std::vector<std::string> hit_on_caster, first_hit, before_hit, before_hit_on_caster, release;
    std::vector<std::string> success_on_caster_by_level, success_on_target_by_level;
    // hitEffectOnce: hit effects with a packet's first hit only;
    // hideCastBar: no cast bar (Entity.js onEntityCastSkill).
    bool hit_once = false, hide_cast_bar = false;
    // groundEffectIdOnCaster (tools/datagen/build_appearance.py, from
    // rustnarok-client effects.txt "ground <skill> caster"): on the caster
    // from the ground skill packet, aimed at the cell (NC_COLDSLOWER's 791).
    std::vector<std::string> ground_on_caster;
};

class AppearanceDb {
public:
    // Schema 1: object with version, parts [{slot, variant, id, spr, act}],
    // and optional palettes [{slot, variant, id, pal}]. Variant may be "any".
    // A part context is the body ID. A palette context is the selected part ID;
    // optional palette job further distinguishes species with overlapping part IDs.
    // Optional items [{id, view, name}] map inventory IDs to client view IDs.
    // Throws std::runtime_error for malformed tables.
    static AppearanceDb from_json(std::string_view json);
    [[nodiscard]] std::optional<ItemAppearance> item_appearance(std::uint32_t item_id) const;
    // Optional skills [{id, aegis, name, max_level, sp, range, description}].
    [[nodiscard]] const SkillInfo* skill(std::uint32_t skill_id) const;
    [[nodiscard]] const SkillTreePage* skill_tree(std::uint32_t job) const;
    [[nodiscard]] const StatusEffects* status_effects(std::uint32_t status) const;
    // Optional battlegrounds (empty when the table has none).
    [[nodiscard]] const std::vector<Battleground>& battlegrounds() const;
    // The pages for a job, first the oldest ancestor (Novice) and last the
    // job itself, following parents (stops on a loop).
    [[nodiscard]] std::vector<const SkillTreePage*> skill_tree_pages(std::uint32_t job) const;
    // Optional statuses [{id, name, debuff, timed}].
    [[nodiscard]] const StatusIconInfo* status(std::uint32_t efst) const;
    // Optional effects and skill_effects (see EffectRow, SkillEffects).
    [[nodiscard]] const std::vector<EffectRow>* effect(const std::string& id) const;
    [[nodiscard]] const SkillEffects* skill_effects(std::uint32_t skill_id) const;
    // Optional sound_tables {weapon, weapon_hit, job_hit}: {"id": ["x.wav", ...]}
    // (roBrowserLegacy WeaponSoundTable.js, WeaponHitSoundTable.js,
    // JobHitSoundTable.js). Empty when missing.
    enum class SoundTable { weapon, weapon_hit, job_hit, weapon_type };
    [[nodiscard]] const std::vector<std::string>& sounds(SoundTable table, std::uint32_t id) const;
    // WeaponQueries.js getWeaponType(view, true): types 0-30 as they are,
    // special views by WeaponTypeExpansion (sound_tables.weapon_type), else 0.
    [[nodiscard]] std::uint32_t weapon_type(std::uint32_t view) const;
    // Optional skill_units [{id, effects}]: effect IDs drawn while a ground
    // skill unit of this UNT type stands (roBrowserLegacy SkillUnit.js).
    [[nodiscard]] const std::vector<std::string>* skill_unit_effects(std::uint32_t unit_type) const;
    // All items, ordered by item ID.
    [[nodiscard]] std::vector<std::pair<std::uint32_t, ItemAppearance>> items() const;
    // Jobs that have a body mapping, ordered by job ID.
    [[nodiscard]] const std::vector<JobInfo>& jobs() const;
    // Largest ID mapped for the slot on any body, or 0.
    [[nodiscard]] std::uint32_t highest_id(DollSlot slot) const;
    // Whether resolve() would find a sprite for this slot and ID on this body.
    [[nodiscard]] bool has_part(DollSlot slot, BodyVariant variant, std::uint32_t id, std::uint32_t body) const;
    // The Appearance ID that draws item_id in slot on this body, or nullopt
    // when the item has nothing to draw there. Weapons, headgear and garments
    // use the item's ClassNum; a shield first tries a sprite named after the
    // item ID, then its ClassNum (roBrowserLegacy src/DB/Items/EquipmentRules.js
    // getShieldPath, getWeaponViewID).
    [[nodiscard]] std::optional<std::uint32_t> equip_id(DollSlot slot, std::uint32_t item_id, BodyVariant variant,
                                                        std::uint32_t body) const;
    // Throws when the body cannot be resolved; other parts are skipped.
    [[nodiscard]] ResolvedAppearance resolve(const Vfs& files, const Appearance& appearance) const;

    // NPCs, monsters, homunculi and mercenaries: one body sprite per job ID
    // (table "actors" [{id, spr, act}], from the client's jobname.lub).
    [[nodiscard]] bool has_actor(std::uint32_t job) const;
    // A body-only doll for the actor; throws when it has no mapping or the
    // files cannot be read. act: an animation to use instead of the actor's own
    // (a pet with its accessory on; same .spr).
    [[nodiscard]] ResolvedAppearance resolve_actor(const Vfs& files, std::uint32_t job,
                                                   const std::string& act = {}) const;
    [[nodiscard]] std::size_t actor_count() const;
    // The actor's body sprite path ("" when unknown); final-polish uses its
    // file name as roBrowserLegacy MonsterTable.js's name for pet talk.
    [[nodiscard]] std::string actor_sprite(std::uint32_t job) const;
    // The Granny model (data/model/3dmob/*.gr2) of a job drawn as one, from
    // table "actor_models" [{id, model}] (jobname.lub names ending in .gr2);
    // "" when the job has none or the table predates it (318-gr2.md).
    [[nodiscard]] std::string actor_model(std::uint32_t job) const;

    // An item lying on the ground: a body-only doll from
    // data/sprite/아이템/<resource>.spr/.act, the item's
    // identifiedResourceName (roBrowserLegacy src/DB/Items/ItemDatabase.js
    // getItemPath, src/Renderer/ItemObject.js). Unidentified items use another
    // name the table does not keep, so they are drawn as identified. Throws
    // when the item has no resource name or the files cannot be read.
    [[nodiscard]] ResolvedAppearance resolve_item(const Vfs& files, std::uint32_t item_id) const;

private:
    struct AssetPath {
        std::string spr, act;
    };
    struct Index;
    explicit AppearanceDb(std::shared_ptr<const Index> index);
    std::shared_ptr<const Index> index_;
};

} // namespace ro
