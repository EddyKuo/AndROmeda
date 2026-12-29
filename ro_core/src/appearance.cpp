#include "ro/appearance.hpp"

#include <algorithm>
#include <array>
#include <limits>
#include <map>
#include <set>
#include <nlohmann/json.hpp>
#include <stdexcept>
#include <tuple>
#include <utility>

namespace ro {
namespace {

using Json = nlohmann::json;
enum class TableVariant { any, female, male };
using Scope = std::optional<std::uint32_t>;
using Key = std::tuple<DollSlot, TableVariant, std::uint32_t, Scope, Scope>;

// PRIM, WATERFALL, TRAIL and AREA_SPAWN rows (and a TRAIL's spawn rows):
// every number or boolean (booleans as 0 or 1, arrays as "key[0]", ...).
void read_effect_numbers(const Json& source, std::map<std::string, double>& numbers) {
    for (const auto& [key, value] : source.items()) {
        if (value.is_number()) numbers[key] = value.get<double>();
        else if (value.is_boolean()) numbers[key] = value.get<bool>() ? 1 : 0;
        else if (value.is_array()) {
            for (std::size_t i = 0; i < value.size(); ++i) {
                if (value[i].is_number()) numbers[key + "[" + std::to_string(i) + "]"] = value[i].get<double>();
            }
        }
    }
}

// A TRAIL spawn row (roBrowserLegacy Trail.js spawn: rows of the table's
// format). The table only spawns QuadHorn rows; those are read as the
// table's QuadHorn rows are.
std::optional<EffectRow> read_spawn_row(const Json& source) {
    if (source.value("type", std::string{}) != "QuadHorn") return std::nullopt;
    EffectRow row;
    row.quad_horn = true;
    read_effect_numbers(source, row.numbers);
    row.file = source.value("textureFile", std::string{});
    row.attached = source.value("attachedEntity", false);
    row.duration = int(source.value("duration", 0.0));
    row.delay = int(source.value("delayStart", 0.0));
    if (row.file.empty()) return std::nullopt;
    return row;
}

std::uint32_t id_of(const Json& id) {
    if (!id.is_number_unsigned() || id.get<std::uint64_t>() > std::numeric_limits<std::uint32_t>::max()) {
        throw std::runtime_error("Invalid appearance ID");
    }
    return id.get<std::uint32_t>();
}

DollSlot slot_of(const Json& entry) {
    constexpr std::array<std::string_view, static_cast<std::size_t>(DollSlot::count)> names{
        "body", "head", "hat_middle", "hat_top", "hat_bottom", "robe", "shield",
        "weapon", "weapon_effect", "weapon_trail"
    };
    const auto name = entry.at("slot").get<std::string>();
    for (std::size_t i = 0; i < names.size(); ++i) {
        if (name == names[i]) return static_cast<DollSlot>(i);
    }
    throw std::runtime_error("Invalid appearance slot: " + name);
}

Key key_of(const Json& entry) {
    const auto slot = slot_of(entry);
    const auto name = entry.at("variant").get<std::string>();
    TableVariant variant = TableVariant::any;
    if (name == "female") variant = TableVariant::female;
    else if (name == "male") variant = TableVariant::male;
    else if (name != "any") throw std::runtime_error("Invalid appearance variant: " + name);

    std::optional<std::uint32_t> context;
    if (entry.contains("context")) context = id_of(entry.at("context"));
    Scope job;
    if (entry.contains("job")) job = id_of(entry.at("job"));
    return {slot, variant, id_of(entry.at("id")), context, job};
}

std::string path_of(const Json& row, const char* field, std::string_view extension) {
    auto path = row.at(field).get<std::string>();
    if (!path.ends_with(extension) || path.find('\0') != std::string::npos) {
        throw std::runtime_error("Invalid appearance asset path: " + path);
    }
    return path;
}

using ScopeSet = std::set<std::pair<DollSlot, std::uint32_t>>;

// A table that has entries scoped to this body (parts) or job (palettes) for a
// slot describes a separate species set, e.g. Doram heads. Such lookups must not
// fall back to the unscoped human entries, whose anchors and colors differ.
template<class Table>
const auto& lookup(const Table& table, DollSlot slot, TableVariant variant, std::uint32_t id,
                   std::uint32_t context, const ScopeSet& scoped_contexts,
                   Scope job = {}, const ScopeSet* scoped_jobs = nullptr) {
    const bool context_only = scoped_contexts.contains({slot, context});
    const bool job_only = job && scoped_jobs && scoped_jobs->contains({slot, *job});
    for (auto scope : {std::optional{context}, std::optional<std::uint32_t>{}}) {
        if (!scope && context_only) break;
        for (auto gender : {variant, TableVariant::any}) {
            if (job) {
                const auto match = table.find({slot, gender, id, scope, job});
                if (match != table.end()) return match->second;
            }
            if (job_only) continue;
            const auto entry = table.find({slot, gender, id, scope, std::nullopt});
            if (entry != table.end()) return entry->second;
        }
    }
    throw std::runtime_error("Missing appearance mapping for slot " +
                             std::to_string(static_cast<unsigned>(slot)) + ", ID " + std::to_string(id));
}

std::vector<std::byte> read_required(const Vfs& files, const std::string& path) {
    auto bytes = files.read(path);
    if (!bytes) throw std::runtime_error("Missing appearance asset: " + path);
    return std::move(*bytes);
}

} // namespace

struct AppearanceDb::Index {
    std::map<Key, AssetPath> parts;
    std::map<Key, std::string> palettes;
    std::map<std::uint32_t, ItemAppearance> items;
    std::map<std::uint32_t, SkillInfo> skills;
    std::map<std::uint32_t, SkillTreePage> skill_tree;
    std::map<std::uint32_t, StatusEffects> status_effects;
    std::vector<Battleground> battlegrounds;
    std::map<std::uint32_t, StatusIconInfo> statuses;
    std::map<std::string, std::vector<EffectRow>> effects;
    std::map<std::uint32_t, SkillEffects> skill_effects;
    std::array<std::map<std::uint32_t, std::vector<std::string>>, 4> sound_tables;
    std::map<std::uint32_t, std::vector<std::string>> skill_units;
    std::vector<JobInfo> jobs;
    std::map<std::uint32_t, AssetPath> actors;
    std::map<std::uint32_t, std::string> actor_models; // 318-gr2.md
    ScopeSet part_contexts, palette_contexts, palette_jobs;
};

AppearanceDb::AppearanceDb(std::shared_ptr<const Index> index) : index_(std::move(index)) {}

AppearanceDb AppearanceDb::from_json(std::string_view source) try {
    const auto root = Json::parse(source);
    if (!root.is_object() || root.at("version") != 1 || !root.at("parts").is_array()) {
        throw std::runtime_error("Unsupported appearance table");
    }
    auto index = std::make_shared<Index>();
    for (const auto& entry : root.at("parts")) {
        const auto key = key_of(entry);
        if (const auto context = std::get<3>(key)) index->part_contexts.insert({std::get<0>(key), *context});
        if (!index->parts.emplace(key, AssetPath{path_of(entry, "spr", ".spr"),
                                                path_of(entry, "act", ".act")}).second) {
            throw std::runtime_error("Duplicate appearance part mapping");
        }
    }
    if (const auto found = root.find("palettes"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid appearance palette table");
        for (const auto& entry : *found) {
            const auto key = key_of(entry);
            const auto slot = std::get<0>(key);
            if (slot != DollSlot::body && slot != DollSlot::head) {
                throw std::runtime_error("Palette slot must be body or head");
            }
            if (const auto job = std::get<4>(key)) index->palette_jobs.insert({slot, *job});
            // review ro_core#4: as parts do, so a part with its own palettes
            // never falls back to the unscoped ones.
            if (const auto context = std::get<3>(key)) index->palette_contexts.insert({slot, *context});
            if (!index->palettes.emplace(key, path_of(entry, "pal", ".pal")).second) {
                throw std::runtime_error("Duplicate appearance palette mapping");
            }
        }
    }
    if (const auto found = root.find("items"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid item appearance table");
        for (const auto& entry : *found) {
            const auto id = id_of(entry.at("id"));
            ItemAppearance appearance{id_of(entry.at("view")), entry.value("name", std::string{}), {},
                                      entry.value("resource", std::string{})};
            if (const auto slots = entry.find("slots"); slots != entry.end()) {
                if (!slots->is_array()) throw std::runtime_error("Invalid item slot list");
                for (const auto& slot : *slots) appearance.equip_slots.push_back(slot_of(Json{{"slot", slot}}));
            }
            if (!id || !index->items.emplace(id, std::move(appearance)).second) {
                throw std::runtime_error("Invalid or duplicate item appearance ID");
            }
        }
    }
    if (const auto found = root.find("skills"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid skill table");
        for (const auto& entry : *found) {
            SkillInfo skill;
            skill.id = id_of(entry.at("id"));
            skill.aegis = entry.value("aegis", std::string{});
            skill.name = entry.value("name", std::string{});
            skill.max_level = entry.value("max_level", 0u);
            skill.sp = entry.value("sp", std::vector<int>{});
            skill.range = entry.value("range", std::vector<int>{});
            skill.description = entry.value("description", std::vector<std::string>{});
            // skilldescript.lub's empty line: a white "_" on the white page of the original window.
            for (auto& line : skill.description) {
                if (line == "^ffffff_^000000") line.clear();
            }
            const auto pairs = [&](const nlohmann::json& rows) {
                std::vector<std::pair<std::uint32_t, int>> out;
                for (const auto& row : rows) {
                    if (row.is_array() && row.size() >= 2) out.emplace_back(row[0].get<std::uint32_t>(), row[1].get<int>());
                }
                return out;
            };
            if (const auto needs = entry.find("needs"); needs != entry.end() && needs->is_array()) {
                skill.needs = pairs(*needs);
            }
            if (const auto jobs = entry.find("job_needs"); jobs != entry.end() && jobs->is_array()) {
                for (const auto& row : *jobs) {
                    if (row.is_array() && row.size() >= 2) skill.job_needs[row[0].get<std::uint32_t>()] = pairs(row[1]);
                }
            }
            if (!skill.id || !index->skills.emplace(skill.id, std::move(skill)).second) {
                throw std::runtime_error("Invalid or duplicate skill ID");
            }
        }
    }
    if (const auto found = root.find("status_effects"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid status effect table");
        for (const auto& entry : *found) {
            StatusEffects effects;
            effects.start = entry.value("start", std::vector<std::string>{});
            effects.loop = entry.value("loop", std::vector<std::string>{});
            if (!index->status_effects.emplace(id_of(entry.at("id")), std::move(effects)).second) {
                throw std::runtime_error("Duplicate status effect ID");
            }
        }
    }
    if (const auto found = root.find("battlegrounds"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid battleground table");
        for (const auto& entry : *found) {
            Battleground bg;
            bg.name = entry.value("name", std::string{});
            bg.display = entry.value("display", std::string{});
            bg.goal = entry.value("goal", std::string{});
            bg.picture = entry.value("picture", std::string{});
            const auto sizes = entry.value("sizes", std::vector<int>{});
            for (std::size_t i = 0; i < bg.sizes.size() && i < sizes.size(); ++i) bg.sizes[i] = sizes[i];
            const auto applies = entry.value("applies", std::vector<bool>{});
            for (std::size_t i = 0; i < bg.applies.size() && i < applies.size(); ++i) bg.applies[i] = applies[i];
            const auto condition = entry.value("condition", std::vector<int>{});
            for (std::size_t i = 0; i < bg.condition.size() && i < condition.size(); ++i) bg.condition[i] = condition[i];
            const auto rewards = entry.value("rewards", std::vector<std::string>{});
            for (std::size_t i = 0; i < bg.rewards.size() && i < rewards.size(); ++i) bg.rewards[i] = rewards[i];
            if (bg.name.empty()) throw std::runtime_error("Battleground without a name");
            index->battlegrounds.push_back(std::move(bg));
        }
    }
    if (const auto found = root.find("skill_tree"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid skill tree table");
        for (const auto& entry : *found) {
            SkillTreePage page;
            page.job = id_of(entry.at("job"));
            page.name = entry.value("name", std::string{});
            if (const auto parent = entry.find("parent"); parent != entry.end()) page.parent = id_of(*parent);
            for (const auto& cell : entry.value("slots", nlohmann::json::array())) {
                if (!cell.is_array() || cell.size() != 2) throw std::runtime_error("Invalid skill tree slot");
                page.cells[cell[0].get<int>()] = cell[1].get<std::uint32_t>();
            }
            if (!index->skill_tree.emplace(page.job, std::move(page)).second) {
                throw std::runtime_error("Duplicate skill tree job");
            }
        }
    }
    if (const auto found = root.find("statuses"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid status table");
        for (const auto& entry : *found) {
            StatusIconInfo status;
            status.id = id_of(entry.at("id"));
            status.name = entry.value("name", std::string{});
            status.debuff = entry.value("debuff", false);
            status.timed = entry.value("timed", false);
            status.description = entry.value("description", std::vector<std::string>{});
            status.icon = entry.value("icon", std::string{});
            if (!index->statuses.emplace(status.id, std::move(status)).second) {
                throw std::runtime_error("Duplicate status ID");
            }
        }
    }
    if (const auto found = root.find("effects"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid effect table");
        for (const auto& entry : *found) {
            std::vector<EffectRow> rows;
            for (const auto& source : entry.at("rows")) {
                EffectRow row;
                const auto type = source.value("type", std::string{});
                row.sprite = type == "SPR";
                row.cylinder = type == "CYLINDER";
                row.two_d = type == "2D";
                row.three_d = type == "3D" || row.two_d;
                row.quad_horn = type == "QuadHorn";
                row.prim = type == "PRIM";
                row.waterfall = type == "WATERFALL";
                row.trail = type == "TRAIL";
                row.area_spawn = type == "AREA_SPAWN";
                row.rsm = type == "RSM" || type == "RSM2";
                if (row.prim || row.waterfall || row.trail || row.area_spawn || row.rsm) {
                    read_effect_numbers(source, row.numbers);
                    row.shape = source.value(row.prim ? "prim" : "variant", std::string{});
                    if (const auto spawn = source.find("spawn"); spawn != source.end() && spawn->is_array()) {
                        for (const auto& each : *spawn) {
                            if (auto read = read_spawn_row(each)) row.spawn.push_back(std::move(*read));
                        }
                    }
                }
                // skill-hit-items: SPR and CYLINDER rows keep their fields too
                // (ro_client/src/effects/effect_row_fields.cpp reads them); render-gaps:
                // STR rows too (castLoop, renderBeforeEntities; effect_order.cpp).
                if (row.sprite || row.cylinder || type == "STR") read_effect_numbers(source, row.numbers);
                if (row.three_d || row.quad_horn) {
                    for (const auto& [key, value] : source.items()) {
                        if (value.is_number()) row.numbers[key] = value.get<double>();
                        else if (value.is_boolean()) row.numbers[key] = value.get<bool>() ? 1 : 0;
                        else if (value.is_array()) {
                            for (std::size_t i = 0; i < value.size(); ++i) {
                                if (value[i].is_number()) {
                                    row.numbers[key + "[" + std::to_string(i) + "]"] = value[i].get<double>();
                                }
                            }
                        }
                    }
                }
                row.file = source.value(row.cylinder ? "textureName" : row.quad_horn ? "textureFile" : "file", std::string{});
                row.func = source.value("func", std::string{});
                row.func_arg = source.value("arg", std::string{});
                if (type == "WAV") row.sound = source.value("wav", std::string{});
                if (row.three_d) {
                    // ThreeDEffect.js: shadowTexture, then absoluteSpriteName,
                    // then spriteName.
                    if (source.value("shadowTexture", false)) {
                        row.file = "data/sprite/shadow";
                        row.sprite_3d = true;
                        row.sprite_absolute = true;
                    } else if (auto sprite = source.value("absoluteSpriteName", std::string{}); !sprite.empty()) {
                        row.file = std::move(sprite);
                        row.sprite_3d = true;
                        row.sprite_absolute = true;
                    } else if (auto named = source.value("spriteName", std::string{}); !named.empty()) {
                        row.file = std::move(named);
                        row.sprite_3d = true;
                    }
                    if (const auto list = source.find("fileList"); list != source.end() && list->is_array()) {
                        for (const auto& name : *list) {
                            if (name.is_string()) row.file_list.push_back(name.get<std::string>());
                        }
                    }
                }
                if (row.cylinder) {
                    auto& c = row.cylinder_shape;
                    const auto number = [&](const char* key, float fallback) { return source.value(key, fallback); };
                    c.top = number("topSize", 0);
                    c.bottom = number("bottomSize", 0);
                    c.height = number("height", 0);
                    c.alpha_max = number("alphaMax", 0) > 0 ? number("alphaMax", 0) : 1;
                    c.repeat_x = number("repeatTextureX", 1);
                    c.color = {number("red", 1), number("green", 1), number("blue", 1)};
                    c.angle = {number("angleX", 0), number("angleY", 0), number("angleZ", 0)};
                    c.pos = {number("posX", 0), number("posY", 0), number("posZ", 0)};
                    c.animation = source.value("animation", 0);
                    c.blend = source.value("blendMode", 0);
                    c.total_sides = source.value("totalCircleSides", 20);
                    c.sides = source.value("circleSides", c.total_sides);
                    c.fade = source.value("fade", false);
                    c.rotate = source.value("rotate", false);
                }
                row.texture_path = source.value("texturePath", std::string{});
                if (const auto rand = source.find("rand"); rand != source.end() && rand->is_array() && rand->size() == 2) {
                    row.rand = {(*rand)[0].get<int>(), (*rand)[1].get<int>()};
                }
                row.attached = source.value("attachedEntity", false);
                row.head = source.value("head", false);
                row.repeat = source.value("repeat", false);
                row.duration = int(source.value("duration", 0.0));
                // EffectManager.spam: the first play starts delayStart ms
                // late (delayOffset only applies to repeats).
                row.delay = int(source.value("delayStart", 0.0));
                row.x_offset = float(source.value("xOffset", 0.0));
                row.y_offset = float(source.value("yOffset", 0.0));
                if (row.prim) row.file = source.value("texture", std::string{});
                if (row.area_spawn) row.file = source.value("spawnEffectId", std::string{});
                if (!row.file.empty() || !row.file_list.empty() || !row.func.empty() || !row.sound.empty() || row.waterfall ||
                    !row.spawn.empty()) {
                    rows.push_back(std::move(row));
                }
            }
            const auto& id = entry.at("id");
            const auto key = id.is_string() ? id.get<std::string>() : std::to_string(id.get<long long>());
            if (!index->effects.emplace(key, std::move(rows)).second) throw std::runtime_error("Duplicate effect ID");
        }
    }
    if (const auto found = root.find("sound_tables"); found != root.end() && found->is_object()) {
        constexpr const char* names[4]{"weapon", "weapon_hit", "job_hit", "weapon_type"};
        for (std::size_t t = 0; t < 4; ++t) {
            const auto table = found->find(names[t]);
            if (table == found->end() || !table->is_object()) continue;
            for (const auto& [key, list] : table->items()) {
                if (!list.is_array()) throw std::runtime_error("Invalid sound table");
                auto& out = index->sound_tables[t][std::uint32_t(std::stoul(key))];
                for (const auto& name : list) out.push_back(name.get<std::string>());
            }
        }
    }
    if (const auto found = root.find("skill_effects"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid skill effect table");
        for (const auto& entry : *found) {
            const auto ids = [&](const char* name) {
                std::vector<std::string> out;
                if (const auto list = entry.find(name); list != entry.end() && list->is_array()) {
                    for (const auto& value : *list) {
                        out.push_back(value.is_string() ? value.get<std::string>() : std::to_string(value.get<long long>()));
                    }
                }
                return out;
            };
            SkillEffects effects{ids("effectId"),        ids("effectIdOnCaster"), ids("hitEffectId"),
                                 ids("successEffectId"), ids("successEffectIdOnCaster"),
                                 ids("damageEffectIdOnTarget"), ids("groundEffectId"),
                                 ids("damageEffectIdOnCaster"), ids("groundEffectIdByLevel"),
                                 ids("beginCastEffectId"),       ids("castAuraEffectId"),
                                 entry.value("hideCastAura", false)};
            effects.hit_on_caster = ids("hitEffectIdOnCaster");
            effects.first_hit = ids("firstHitEffectId");
            effects.before_hit = ids("beforeHitEffectId");
            effects.before_hit_on_caster = ids("beforeHitEffectIdOnCaster");
            effects.release = ids("releaseEffectId");
            effects.success_on_caster_by_level = ids("successEffectIdOnCasterByLevel");
            effects.success_on_target_by_level = ids("successEffectIdOnTargetByLevel");
            effects.hit_once = entry.value("hitEffectOnce", false);
            effects.hide_cast_bar = entry.value("hideCastBar", false);
            effects.ground_on_caster = ids("groundEffectIdOnCaster");
            if (!index->skill_effects.emplace(id_of(entry.at("id")), std::move(effects)).second) {
                throw std::runtime_error("Duplicate skill effect ID");
            }
        }
    }
    if (const auto found = root.find("skill_units"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid skill unit table");
        for (const auto& entry : *found) {
            if (!index->skill_units
                     .emplace(id_of(entry.at("id")), entry.value("effects", std::vector<std::string>{}))
                     .second) {
                throw std::runtime_error("Duplicate skill unit ID");
            }
        }
    }
    if (const auto found = root.find("jobs"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid job table");
        for (const auto& entry : *found) {
            index->jobs.push_back({id_of(entry.at("id")), entry.value("name", std::string{}),
                                   entry.value("sprite", std::string{}), entry.value("title", std::string{})});
        }
        std::ranges::sort(index->jobs, {}, &JobInfo::id);
    }
    if (const auto found = root.find("actors"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid actor table");
        for (const auto& entry : *found) {
            if (!index->actors.emplace(id_of(entry.at("id")), AssetPath{path_of(entry, "spr", ".spr"),
                                                                        path_of(entry, "act", ".act")}).second) {
                throw std::runtime_error("Duplicate actor mapping");
            }
        }
    }
    if (const auto found = root.find("actor_models"); found != root.end()) {
        if (!found->is_array()) throw std::runtime_error("Invalid actor model table");
        for (const auto& entry : *found) {
            index->actor_models[id_of(entry.at("id"))] = path_of(entry, "model", ".gr2");
        }
    }
    return AppearanceDb(std::move(index));
} catch (const nlohmann::json::exception& error) {
    throw std::runtime_error(std::string("Invalid appearance table: ") + error.what());
}

const StatusIconInfo* AppearanceDb::status(std::uint32_t efst) const {
    const auto found = index_->statuses.find(efst);
    return found == index_->statuses.end() ? nullptr : &found->second;
}

const std::vector<EffectRow>* AppearanceDb::effect(const std::string& id) const {
    const auto found = index_->effects.find(id);
    return found == index_->effects.end() ? nullptr : &found->second;
}

const std::vector<std::string>& AppearanceDb::sounds(SoundTable table, std::uint32_t id) const {
    static const std::vector<std::string> none;
    if (!index_) return none;
    const auto& map = index_->sound_tables[static_cast<std::size_t>(table)];
    const auto found = map.find(id);
    return found == map.end() ? none : found->second;
}

std::uint32_t AppearanceDb::weapon_type(std::uint32_t view) const {
    if (const auto& real = sounds(SoundTable::weapon_type, view); !real.empty()) return std::uint32_t(std::stoul(real.front()));
    return view <= 30 ? view : 0;
}

const SkillEffects* AppearanceDb::skill_effects(std::uint32_t skill_id) const {
    const auto found = index_->skill_effects.find(skill_id);
    return found == index_->skill_effects.end() ? nullptr : &found->second;
}

const std::vector<std::string>* AppearanceDb::skill_unit_effects(std::uint32_t unit_type) const {
    const auto found = index_->skill_units.find(unit_type);
    return found == index_->skill_units.end() ? nullptr : &found->second;
}

const StatusEffects* AppearanceDb::status_effects(std::uint32_t status) const {
    const auto found = index_->status_effects.find(status);
    return found == index_->status_effects.end() ? nullptr : &found->second;
}

const std::vector<Battleground>& AppearanceDb::battlegrounds() const { return index_->battlegrounds; }

const SkillTreePage* AppearanceDb::skill_tree(std::uint32_t job) const {
    const auto found = index_->skill_tree.find(job);
    return found == index_->skill_tree.end() ? nullptr : &found->second;
}

std::vector<const SkillTreePage*> AppearanceDb::skill_tree_pages(std::uint32_t job) const {
    // The job, then the jobs it came from (JOB_INHERIT_LIST), first first.
    // A job with an empty page (no tree of its own, e.g. a baby job) gets no
    // tab but the line goes on through it (tools/datagen/build_appearance.py
    // read_skill_tree; rustnarok-client src/lua.rs SkillTrees::lineage).
    std::vector<const SkillTreePage*> pages, seen;
    std::optional<std::uint32_t> at = job;
    while (at && seen.size() < 16) {
        const auto* page = skill_tree(*at);
        if (!page || std::ranges::find(seen, page) != seen.end()) break;
        seen.push_back(page);
        if (!page->cells.empty()) pages.insert(pages.begin(), page);
        at = page->parent;
    }
    return pages;
}

const SkillInfo* AppearanceDb::skill(std::uint32_t skill_id) const {
    const auto found = index_->skills.find(skill_id);
    return found == index_->skills.end() ? nullptr : &found->second;
}

std::optional<ItemAppearance> AppearanceDb::item_appearance(std::uint32_t item_id) const {
    const auto item = index_->items.find(item_id);
    if (item == index_->items.end()) return std::nullopt;
    return item->second;
}

std::optional<DollSlot> drawn_slot(const ItemAppearance& item) {
    for (const auto slot : {DollSlot::hat_top, DollSlot::hat_middle, DollSlot::hat_bottom, DollSlot::weapon,
                            DollSlot::shield, DollSlot::robe}) {
        if (occupies(item, slot)) return slot;
    }
    return std::nullopt;
}

bool occupies(const ItemAppearance& item, DollSlot slot) {
    return std::ranges::find(item.equip_slots, slot) != item.equip_slots.end();
}

std::vector<std::pair<std::uint32_t, ItemAppearance>> AppearanceDb::items() const {
    return {index_->items.begin(), index_->items.end()};
}

const std::vector<JobInfo>& AppearanceDb::jobs() const { return index_->jobs; }

std::uint32_t AppearanceDb::highest_id(DollSlot slot) const {
    std::uint32_t result = 0;
    for (const auto& [key, path] : index_->parts) {
        if (std::get<0>(key) == slot) result = std::max(result, std::get<2>(key));
    }
    return result;
}

bool AppearanceDb::has_part(DollSlot slot, BodyVariant variant, std::uint32_t id, std::uint32_t body) const {
    const auto gender = variant == BodyVariant::male ? TableVariant::male : TableVariant::female;
    try {
        (void)lookup(index_->parts, slot, gender, id, body, index_->part_contexts);
        return true;
    } catch (const std::runtime_error&) {
        return false;
    }
}

std::optional<std::uint32_t> AppearanceDb::equip_id(DollSlot slot, std::uint32_t item_id, BodyVariant variant,
                                                    std::uint32_t body) const {
    const auto item = item_appearance(item_id);
    const auto view = item ? item->view_id : 0;
    if (slot == DollSlot::shield && item_id > 2000 && has_part(slot, variant, item_id, body)) return item_id;
    if (view != 0 && has_part(slot, variant, view, body)) return view;
    return std::nullopt;
}

ResolvedAppearance AppearanceDb::resolve(const Vfs& files, const Appearance& appearance) const {
    const auto gender = appearance.variant == BodyVariant::male ? TableVariant::male : TableVariant::female;
    ResolvedAppearance result;
    const auto body = appearance.ids[static_cast<std::size_t>(DollSlot::body)];
    if (!body) {
        throw std::invalid_argument("A body mapping is required");
    }
    for (std::size_t i = 0; i < appearance.ids.size(); ++i) {
        if (!appearance.ids[i]) continue;
        const auto id = *appearance.ids[i];
        const auto slot = static_cast<DollSlot>(i);
        if (id == 0 && slot != DollSlot::body && slot != DollSlot::head) continue;
        try {
            const auto& path = lookup(index_->parts, slot, gender, id, *body, index_->part_contexts);
            AppearanceArt art{read_spr(read_required(files, path.spr)), read_act(read_required(files, path.act))};
            const auto palette = slot == DollSlot::body ? appearance.body_palette :
                                 slot == DollSlot::head ? appearance.hair_palette : std::nullopt;
            if (palette && *palette != 0) {
                // review ro_core#5: a missing palette keeps the sprite's own
                // colours instead of dropping the head or the whole
                // character, as the official client does (roBrowserLegacy
                // docs/reference/renderer/body-palette.md "Rules": the body
                // keeps its embedded colours when the file is missing).
                try {
                    art.sprite.palette = read_pal(read_required(files, lookup(
                        index_->palettes, slot, gender, *palette, id, index_->palette_contexts, *body,
                        &index_->palette_jobs)));
                } catch (const std::runtime_error& error) {
                    result.skipped_palettes.push_back({slot, *palette, error.what()});
                }
            }
            const bool hat = slot == DollSlot::hat_top || slot == DollSlot::hat_middle || slot == DollSlot::hat_bottom;
            result.slots_[i] = ResolvedAppearance::Part{static_cast<std::uint32_t>(result.assets.size()), hat ? id : 0};
            result.assets.push_back(std::move(art));
        } catch (const std::runtime_error& error) {
            if (slot == DollSlot::body) throw;
            result.skipped.push_back({slot, id, error.what()});
        }
    }
    return result;
}

bool AppearanceDb::has_actor(std::uint32_t job) const { return index_->actors.contains(job); }

std::size_t AppearanceDb::actor_count() const { return index_->actors.size(); }

std::string AppearanceDb::actor_model(std::uint32_t job) const {
    const auto found = index_->actor_models.find(job);
    return found == index_->actor_models.end() ? std::string{} : found->second;
}

std::string AppearanceDb::actor_sprite(std::uint32_t job) const {
    const auto found = index_->actors.find(job);
    return found == index_->actors.end() ? std::string{} : found->second.spr;
}

ResolvedAppearance AppearanceDb::resolve_actor(const Vfs& files, std::uint32_t job, const std::string& act) const {
    const auto found = index_->actors.find(job);
    if (found == index_->actors.end()) throw std::runtime_error("No actor sprite for job " + std::to_string(job));
    ResolvedAppearance result;
    result.assets.push_back({read_spr(read_required(files, found->second.spr)),
                             read_act(read_required(files, act.empty() ? found->second.act : act))});
    result.slots_[static_cast<std::size_t>(DollSlot::body)] = ResolvedAppearance::Part{0, 0};
    return result;
}

ResolvedAppearance AppearanceDb::resolve_item(const Vfs& files, std::uint32_t item_id) const {
    const auto item = item_appearance(item_id);
    if (!item || item->resource_name.empty()) {
        throw std::runtime_error("No ground sprite for item " + std::to_string(item_id));
    }
    const auto stem = "data/sprite/\xec\x95\x84\xec\x9d\xb4\xed\x85\x9c/" + item->resource_name;
    ResolvedAppearance result;
    result.assets.push_back({read_spr(read_required(files, stem + ".spr")), read_act(read_required(files, stem + ".act"))});
    result.slots_[static_cast<std::size_t>(DollSlot::body)] = ResolvedAppearance::Part{0, 0};
    return result;
}

DollLayers ResolvedAppearance::layers() const {
    DollLayers result;
    for (std::size_t i = 0; i < slots_.size(); ++i) {
        if (!slots_[i]) continue;
        const auto& part = *slots_[i];
        result[i] = DollAsset{part.asset, &assets.at(part.asset).animation, part.accessory};
    }
    return result;
}

std::vector<DrawCommand> ResolvedAppearance::compose(const DollPose& pose) const {
    return compose_character(layers(), pose);
}

std::optional<ResolvedAppearance::Sounded> ResolvedAppearance::body_frame(const DollPose& pose) const {
    const auto found = ro::body_frame(layers(), pose);
    if (!found) return std::nullopt;
    Sounded out{*found, {}};
    const auto& body = slots_[static_cast<std::size_t>(DollSlot::body)];
    if (found->sound >= 0 && body && body->asset < assets.size()) {
        const auto& sounds = assets[body->asset].animation.sounds;
        if (std::size_t(found->sound) < sounds.size()) out.sound = sounds[std::size_t(found->sound)];
    }
    return out;
}

} // namespace ro
