// Online packet handlers: 技能、地面技能單位 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_skills_handlers().
#include "skills/cast_cancel.hpp"
#include "locale/fallback_names.hpp"
#include "net/online.hpp"
#include "skills/skill_flow.hpp"

#include <cmath>

namespace client {

using control::Json; // control (docs/2-dev/21-client/215-mcp-checklist.md MCP-04)

void Online::shout_skill(std::uint32_t source, std::uint16_t skill) {
    // Entity.js: dialog.set(SkillName + ' !!'), the chat bubble over the head.
    if (!skill_flow::shows_skill_name(skill, unit_kind(source))) return;
    // fx-family: the hero's wedding skills name the partner (family_data.hpp shout_text)
    const auto& partner = source == ticket_.login.account_id ? family.partner : std::string();
    speech[source] = {family::shout_text(skill, skill_name(skill), partner, family.protect_words()), 0};
}

void Online::register_skills_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_skills.cpp";
    RO_ONLINE_PACKET(table, zc_ack_touseskill, on_zc_ack_touseskill, here);
    RO_ONLINE_PACKET(table, zc_skill_entry5, on_zc_skill_entry5, here);
    RO_ONLINE_PACKET(table, zc_update_mapinfo, on_zc_update_mapinfo, here);
    RO_ONLINE_PACKET(table, zc_skill_disappear, on_zc_skill_disappear, here);
    RO_ONLINE_PACKET(table, zc_skillinfo_list, on_zc_skillinfo_list, here);
    RO_ONLINE_PACKET(table, zc_add_skill, on_zc_add_skill, here);
    RO_ONLINE_PACKET(table, zc_skillinfo_update2, on_zc_add_skill, here);
    RO_ONLINE_PACKET(table, zc_skillinfo_update, on_zc_add_skill, here);
    RO_ONLINE_PACKET(table, zc_skillinfo_delete, on_zc_skillinfo_delete, here);
    RO_ONLINE_PACKET(table, zc_useskill_ack, on_zc_useskill_ack, here);
    RO_ONLINE_PACKET(table, zc_notify_skill, on_zc_notify_skill, here);
    RO_ONLINE_PACKET(table, zc_use_skill, on_zc_use_skill, here);
    RO_ONLINE_PACKET(table, zc_notify_groundskill, on_zc_notify_groundskill, here);
    RO_ONLINE_PACKET(table, zc_dispel, on_zc_dispel, here);
    RO_ONLINE_PACKET(table, zc_skill_postdelay, on_zc_skill_postdelay, here);
    RO_ONLINE_PACKET(table, zc_combodelay, on_zc_combodelay, here);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_touseskill) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto failure = decode_skill_failure(packet);
    if (feed) tap().skill_refused(failure.skill, failure.cause, int(failure.btype), std::uint32_t(failure.item));
    constexpr std::uint16_t basic_skill = 1; // NV_BASIC
    casts.erase(self);
    // NV_BASIC with cause 0: btype says what the level was too low
    // for (rathena clif_skill_fail: 1 emotions, 2 sit, 3 chat room,
    // 4 party). Cause 83: an NPC is too close (chat rooms, vending).
    static constexpr const char* basic_for[]{"", "表情", "坐下", "聊天室", "隊伍", "大喊", "PK", "對齊"};
    if (failure.skill == basic_skill && failure.cause == 0) {
        const char* what = failure.btype > 0 && failure.btype < 8 ? basic_for[failure.btype] : "這個動作";
        status_ = std::string("基本技能等級不足（") + what + "）";
    } else if (failure.cause == 83) {
        status_ = "附近有 NPC，不能在這裡做";
    } else {
        status_ = skill_name(failure.skill) + "施放失敗（原因 " + std::to_string(failure.cause) + "）";
    }
    // skill-flow: Skill.js onSkillResult shows the client's own text
    // (msgstringtable row by skill, NUM and cause; 1536 with the item and
    // count). Rows twRO leaves unreadable (U+FFFD) keep the text above.
    if (const int row = skill_flow::failure_message(failure.skill, failure.btype, failure.cause);
        row > 0 && std::size_t(row) < messages.size() && !messages[std::size_t(row)].empty() &&
        messages[std::size_t(row)].find("ï¿½") == std::string::npos) {
        auto text = messages[std::size_t(row)];
        if (row == 1536 && failure.item > 0 && failure.btype > 0) {
            const auto name = item_names.find(failure.item);
            const auto item = name != item_names.end() ? name->second : fallback_names::item(failure.item);
            if (const auto at = text.find("%s"); at != std::string::npos) text.replace(at, 2, item);
            if (const auto at = text.find("%d"); at != std::string::npos) text.replace(at, 2, std::to_string(failure.btype));
        }
        status_ = std::move(text);
    }
    chat_lines.push_back({status_, ro::Rgba{255, 120, 120, 255}});
    std::cerr << status_ << '\n';
    // control (MCP-04): the server refused it (ZC_ACK_TOUSESKILL is only ever about the hero).
    control_casting_ = 0;
    control_skill_event("skill_result", failure.skill, self, true,
                        Json(Json::Object{{"ok", false}, {"cause", int(failure.cause)}, {"btype", int(failure.btype)},
                                          {"message", status_}}));
}

RO_ONLINE_HANDLER(Online::on_zc_skill_entry5) {
    using namespace ro::protocol;
    const auto unit = decode_skill_unit(packet);
    const bool fresh = !skill_units.contains(unit.id);
    // control (MCP-05): ground units are their own events, apart from the effects.
    if (fresh && control_log) {
        control_note("skill_unit", Json(Json::Object{{"id", unit.id}, {"unit", unit.type}, {"source", unit.creator},
                                                     {"self", unit.creator == self()},
                                                     {"cell", Json(Json::Array{int(unit.at.x), int(unit.at.y)})},
                                                     {"level", int(unit.level)}, {"visible", unit.visible}}));
    }
    skill_units[unit.id] = unit;
    if (fresh && unit.visible && db) {
        if (const auto* effects = db->skill_unit_effects(unit.type)) {
            for (const auto& id : *effects) {
                effect_events.push_back({id, 0, ro::GridPoint{unit.at.x, unit.at.y}, unit.id});
            }
        }
    }
    if (link_->trace) {
        link_->trace("skill unit " + std::to_string(unit.id) + " type " + std::to_string(unit.type) + " at (" +
                     std::to_string(unit.at.x) + ", " + std::to_string(unit.at.y) + ")");
    }
}

RO_ONLINE_HANDLER(Online::on_zc_update_mapinfo) {
    using namespace ro::protocol;
    auto change = decode_map_cell(packet);
    if (link_->trace) {
        link_->trace("cell (" + std::to_string(change.at.x) + ", " + std::to_string(change.at.y) + ") of " +
                     change.map + " -> type " + std::to_string(change.type));
    }
    cell_changes.push_back(std::move(change));
}

RO_ONLINE_HANDLER(Online::on_zc_skill_disappear) {
    using namespace ro::protocol;
    const auto id = decode_skill_unit_gone(packet);
    skill_units.erase(id);
    if (link_->trace) link_->trace("skill unit " + std::to_string(id) + " gone");
}

RO_ONLINE_HANDLER(Online::on_zc_skillinfo_list) {
    using namespace ro::protocol;
    skills_.clear();
    for (auto& skill : decode_skill_list(packet)) skills_[skill.id] = std::move(skill);
    ++skills_version_;
    if (link_->trace) link_->trace("skills: " + std::to_string(skills_.size()));
}

// zc_add_skill, zc_skillinfo_update2, zc_skillinfo_update
RO_ONLINE_HANDLER(Online::on_zc_add_skill) {
    using namespace ro::protocol;
    const auto update = decode_skill_entry(packet);
    // A guild skill going up (rathena guild_skillupack also sends
    // clif_skillup); ZC_GUILD_SKILLINFO follows with the new list.
    if (update.id >= ro::protocol::guild_skill_base && update.id < ro::protocol::guild_skill_base + 100) {
        if (link_->trace) {
            link_->trace("guild skill " + std::to_string(update.id) + " level " + std::to_string(update.level));
        }
        return;
    }
    if (feed) tap().skill_level(update.id, update.level);
    auto& skill = skills_[update.id];
    const bool keep = packet_id(packet) == zc_skillinfo_update;
    const auto target = keep ? skill.target : update.target;
    const auto name = update.name.empty() ? skill.name : update.name;
    skill = update;
    skill.target = target;
    skill.name = name;
    ++skills_version_;
    if (link_->trace) {
        link_->trace(fallback_names::skill(update.id) + " level " + std::to_string(update.level) +
                     (update.upgradable ? " (+)" : ""));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_skillinfo_delete) {
    using namespace ro::protocol;
    skills_.erase(decode_skill_delete(packet));
    ++skills_version_;
}

RO_ONLINE_HANDLER(Online::on_zc_useskill_ack) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto cast = decode_skill_cast(packet);
    if (feed) tap().cast_started(cast.source, cast.skill, cast.target, {cast.at.x, cast.at.y}, cast.delay);
    if (cast.delay > 0) casts[cast.source] = {cast.skill, 0, double(cast.delay)};
    // mechanics: Entity.js onEntityCastSkill: Auto Counter has no cast
    // time; its bar runs 1000 ms and the hero is marked for the cancel.
    if (cast.skill == 61) {
        casts[cast.source] = {cast.skill, 0, 1000.0};
        if (cast.source == self) under_auto_counter = true;
    }
    // Entity.js onSkillCast: a cast at another unit marks it with
    // EF_LOCKON (effect 60) for the cast time.
    if (cast.delay > 0 && cast.target && cast.target != cast.source) {
        effect_events.push_back({"60", cast.target, {}, 0, cast.source, false, 0, 0, 1, double(cast.delay)});
    } else if (cast.delay > 0 && cast.at.x && cast.at.y) {
        // ...and a cast at a cell marks it with EF_GROUNDSAMPLE (513),
        // the skill's MagicTarget square, for the cast time.
        effect_events.push_back({"513", 0, ro::GridPoint{cast.at.x, cast.at.y}, 0, cast.source, false, 0, 0, 1,
                                 double(cast.delay), cast.skill});
    }
    // Entity.js onSkillCast: the cast aura under the caster for the cast
    // time, by the packet's element (EF_BEGINSPELL 12, ..2 54, ..3 55,
    // ..4 56, ..5 57, ..6 58, ..7 59, EF_DARKCASTING 454); none for
    // skills 5401-5507 and 6001-6006 (DB/Skills/CastAuraRule.js).
    // A skill's castAuraEffectId replaces it (a list plays each one);
    // hideCastAura drops it. EffectManager.spamSkillCast also plays the
    // skill's beginCastEffectId on the caster.
    const auto* skill_effects = db ? db->skill_effects(cast.skill) : nullptr;
    const bool no_element_aura =
        (cast.skill >= 5401 && cast.skill <= 5507) || (cast.skill >= 6001 && cast.skill <= 6006);
    const bool own_aura = skill_effects && !skill_effects->cast_aura.empty();
    const bool hide_aura = (skill_effects && skill_effects->hide_cast_aura) || (no_element_aura && !own_aura);
    if (skill_effects) {
        for (const auto& id : skill_effects->begin_cast) {
            effect_events.push_back({id, cast.source, {}, 0, cast.target, false, 0, 0, 1, double(cast.delay)});
        }
    }
    if (cast.delay > 0 && !hide_aura) {
        static constexpr const char* auras[10]{"12", "54", "57", "55", "56", "59", "58", "454", "58", "454"};
        std::vector<std::string> ids{auras[cast.element < 10 ? cast.element : 0]};
        if (own_aura) ids = skill_effects->cast_aura;
        for (const auto& id : ids) {
            effect_events.push_back({id, cast.source, {}, 0, cast.target, false, 0, 0, 1, double(cast.delay)});
        }
    }
    auto* source = body_of(cast.source, hero);
    if (auto* target = body_of(cast.target, hero); source && target && source != target) {
        source->face(target->cell);
    } else if (source && cast.at.x && cast.at.y) {
        source->face({cast.at.x, cast.at.y}); // skill-flow: Entity.js lookTo(pkt.xPos, pkt.yPos)
    }
    // skill-flow: Entity.js onEntityCastSkill: a player (Entity.TYPE_PC only;
    // "monsters don't use ACTION.SKILL animation") takes ACTION.SKILL
    // (SkillInfo ActionType, set for no skill in DB/Skills/SkillInfo.js).
    // With a cast time it stays on the first frame (play: false) until the
    // skill goes off; without one it plays, then READYFIGHT.
    // skill-motion: without a cast time, setAction({SKILL, play: true, next:
    // {READYFIGHT}}): SKILL at the ACT's speed, READYFIGHT as it ends. With
    // one the first frame is held; the JS keeps it until the next action,
    // this client stands up when the cast time is over (an open question,
    // 325-skill-motion.md §6).
    if (source && is_player(cast.source) && !source->dead() && !source->sitting) {
        constexpr std::size_t player_skill = 12; // EntityAction.js PC ACTION.SKILL
        if (cast.delay > 0) {
            source->pose(player_skill, player_skill, double(cast.delay));
        } else {
            actor_motion::Step skill;
            skill.player_action = skill.other_action = player_skill;
            source->play({skill, ready_step(cast.source)});
        }
    }
    shout_skill(cast.source, cast.skill); // skill-flow: Entity.js onEntityCastSkill
    // control (MCP-04): a cast bar, for any unit; not the request's last answer.
    if (cast.source == self) control_casting_ = cast.skill;
    control_skill_event("skill_cast", cast.skill, cast.source, false,
                        Json(Json::Object{{"target", cast.target}, {"cell", Json(Json::Array{int(cast.at.x), int(cast.at.y)})},
                                          {"delay_ms", cast.delay}}));
    if (cast.source == self) {
        status_ = "casting " + skill_name(cast.skill);
        if (link_->trace) link_->trace(status_ + " (" + std::to_string(cast.delay) + " ms)");
    }
}

RO_ONLINE_HANDLER(Online::on_zc_notify_skill) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    // A damaging skill: the caster attacks, the target flinches.
    const auto hit = decode_skill_hit(packet);
    if (feed) {
        const auto ground = skill_units.find(hit.source); // a storm or a trap hits under its own ID
        const auto caster = ground != skill_units.end() ? ground->second.creator : 0;
        const bool area = caster || hit.action == dmg_splash || hit.action == dmg_splash_endure;
        const auto amount = std::max(hit.damage, 0); // below 0: no number (clif_skill_damage)
        tap().hit(hit.source, hit.target, amount, amount == 0, false, hit.skill, area, caster);
        if (!area) tap().skill_used(hit.source, hit.skill, hit.target, std::nullopt, true);
    }
    if (auto cast = casts.find(hit.source); cast != casts.end() && cast_cancel::ends_cast(cast->second.skill, hit.skill)) {
        if (feed) tap().cast_ended(hit.source, hit.skill, true);
        casts.erase(cast); // fx-rest: only the cast skill's own packet
    }
    auto* source = body_of(hit.source, hero);
    auto* target = body_of(hit.target, hero);
    if (source && target && source != target) source->face(target->cell);
    // skill_action.hpp: SkillAction.js by skill and unit type (Entity.js
    // leaves a dead or sitting caster alone). skill-motion: the whole option
    // and its next chain (hold rows, slices, AS_SONICBLOW's 8 swings at 30 ms
    // a frame, then READYFIGHT / IDLE at tick + holdDelay), at the ACT's speed.
    if (source && !source->dead() && !source->sitting) {
        const auto caster = caster_of(hit.source);
        // Entity.js onEntityUseSkillToAttack: attackMT capped to 1..9999.
        const auto chain = skill_action::steps(hit.skill, caster, std::clamp(int(hit.attack_motion), 1, 9999));
        if (chain && chain->front().idle) source->stand_still();
        else if (chain) source->play(*chain);
        if (link_->trace) {
            link_->trace(fallback_names::skill(hit.skill) + " action " +
                         (!chain ? std::string("kept")
                          : chain->front().idle ? std::string("idle")
                                                : std::to_string(chain->front().player_action) + " steps " +
                                                      std::to_string(chain->size())) +
                         " (unit kind " + std::to_string(int(caster.kind)) + ")"); // live-verify3: who cast it
        }
    }
    if (hit.level >= 0) shout_skill(hit.source, hit.skill); // skill-flow: onEntityUseSkillToAttack
    if (hit.skill == companion_follow::blitz_beat && hit.source != hit.target && falcon_dives.size() < 64) {
        falcon_dives.emplace_back(hit.source, hit.target);
    }
    if (hit.source != hit.target) {
        homun_ai.on_hit(hit.source, hit.target, double(SDL_GetTicks())); // homun_ai.hpp
        merc_ai.on_hit(hit.source, hit.target, double(SDL_GetTicks()));
    }
    // skill-flow: Entity.js onEntityWillBeHitSub: with damage and not
    // endure (action 4 / 9) or lucky (11), the target flinches (HURT) as
    // each hit lands, attackMT + 200 i (was: once, at once).
    const bool hurt_hit = hit.damage > 0 && hit.action != 4 && hit.action != 9 && hit.action != 11 &&
                          !(hit.source == hit.target && hit.action == 6);
    // skill-motion: each HURT at the ACT's speed, then READYFIGHT / IDLE
    // attackedMT after it (online_motion.cpp).
    if (target && hurt_hit) {
        schedule_hurts(hit.target, std::clamp(hit.attack_motion, 1, 9999), hit.attacked_motion, hit.count, false);
    }
    // Effects (roBrowserLegacy SkillEffect.js): on the caster, on the
    // target as the damage arrives, and the hit flash when it lands.
    // skill_hit_effects.hpp: Entity.js onEntityUseSkillToAttack's timing.
    if (const auto* effects = effects_of(hit.skill)) {
        queue_cues(skill_hit::damage_cues(*effects, {source != nullptr, target != nullptr, hit.source == hit.target,
                                                     hit.action, hit.damage, hit.count, hit.attack_motion}),
                   hit.source, hit.target);
    }
    // skill-flow: Entity.js addDamage: one number per hit (damage / count)
    // as it lands, and on a monster the running total in yellow; the hit
    // sound with each number (Damage.js render plays obj.soundFile). A
    // skill packet with no damage shows nothing (was: "Miss"; the JS only
    // adds numbers inside if (pkt.damage ...)).
    const bool target_player = is_player(hit.target);
    for (const auto& number : skill_flow::damage_numbers({hit.skill, hit.damage, hit.count, hit.attack_motion, hit.action,
                                                          target != nullptr, target_player, hit.source == hit.target})) {
        const bool blow = number.kind == skill_flow::Kind::damage;
        // A skill can be critical too (rathena skill.cpp skill_attack sends the
        // blow's own type); rustnarok-client game.rs show_hit draws it the same.
        const bool critical = blow && (hit.action == dmg_critical || hit.action == dmg_multi_hit_critical);
        const auto kind = critical ? damage_number::Kind::critical
                          : blow   ? damage_number::Kind::hit
                                   : damage_number::Kind::total;
        const auto color = critical ? ro::Rgba{255, 255, 0, 255} : skill_flow::color(number.kind, target_player);
        later.at(double(SDL_GetTicks()) + number.delay_ms,
                 [this, kind, color, blow, amount = number.amount, to = hit.target, from = hit.source](Character& hero_now) {
                     popups.push_back(number_over(to, kind, amount, color, hero_now));
                     if (blow) queue_hit_sound(from, to);
                 });
    }
    if (hit.source == self) control_casting_ = 0;
    control_skill_event("skill_hit", hit.skill, hit.source, true,
                        Json(Json::Object{{"target", hit.target}, {"damage", hit.damage}, {"count", int(hit.count)},
                                          {"level", int(hit.level)}, {"action", int(hit.action)}}));
    if (hit.source == self) {
        status_ = skill_name(hit.skill) + " hit for " + std::to_string(hit.damage);
        if (link_->trace) link_->trace(status_);
    }
}

RO_ONLINE_HANDLER(Online::on_zc_use_skill) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto used = decode_skill_used(packet);
    if (feed) tap().skill_used(used.source, used.skill, used.target, std::nullopt, used.ok);
    // combo-window: a Taekwon kick made ready (combo_window.hpp).
    if (const auto kick = combo_window::kick_of_stance(used.skill); kick && used.source == self && used.target == self) {
        hero_combo = {double(SDL_GetTicks()), 0, kick};
    }
    if (auto cast = casts.find(used.source); cast != casts.end() && cast_cancel::ends_cast(cast->second.skill, used.skill)) {
        if (feed) tap().cast_ended(used.source, used.skill, true);
        casts.erase(cast); // fx-rest: only the cast skill's own packet
    }
    auto* source = body_of(used.source, hero);
    auto* target = body_of(used.target, hero);
    shout_skill(used.source, used.skill); // skill-flow: Entity.js onEntityUseSkill
    // skill-flow: Entity.js onEntityUseSkill: the caster plays the skill's
    // action (SkillAction.js by skill, else DEFAULT SKILL / DEFAULT_MONK /
    // DEFAULT_DORAM; skill_action.hpp) unless dead or sitting, and turns to
    // the target (was: no action, so buffs and heals showed no motion).
    // skill-motion: ZC_USE_SKILL has no attackMT, so holdDelay is 400.
    if (source && !source->dead() && !source->sitting) {
        const auto chain = skill_action::steps(used.skill, caster_of(used.source), 0);
        if (chain && chain->front().idle) source->stand_still();
        else if (chain) source->play(*chain);
    }
    if (source && target && source != target) source->face(target->cell);
    // A skill cast on a ground skill unit (TargetType Trap: HT_REMOVETRAP,
    // HT_SPRINGTRAP): rathena sends ZC_USE_SKILL with the trap's unit ID as
    // the target before it removes or springs the trap (skills/archer
    // removetrap.cpp, springtrap.cpp: clif_skill_nodamage first). A trap is
    // no entity in roBrowserLegacy, so its Entity.js check drops the effect;
    // rustnarok-client effects.txt lines 389 / 391 play 100 / 111 for these
    // skills, at the trap's cell here.
    if (const auto trap = skill_units.find(used.target); !target && trap != skill_units.end()) {
        if (const auto* effects = effects_of(used.skill)) {
            const ro::GridPoint cell{trap->second.at.x, trap->second.at.y};
            queue_effects(effects->on_target, 0, cell, used.source);
            if (used.ok) queue_effects(effects->success, 0, cell, used.source);
        }
    }
    // Entity.js: the effects only when the target is in sight (if (dstEntity)).
    if (const auto* effects = target ? effects_of(used.skill) : nullptr) {
        queue_effects(effects->on_target, used.target, {}, used.source);
        queue_effects(effects->on_caster, used.source, {}, used.target);
        if (used.ok) {
            queue_effects(effects->success, used.target, {}, used.source);
            queue_effects(effects->success_on_caster, used.source, {}, used.target);
            for (const auto& pick : skill_hit::success_by_level(*effects, used.level)) {
                queue_effects({pick.id}, pick.on_caster ? used.source : used.target, {},
                              pick.on_caster ? used.target : used.source);
            }
        }
    }
    // rathena reports a heal's amount in the level field (skills/acolyte
    // heal.cpp, highnessheal.cpp, coluceoheal.cpp). skill-flow: Entity.js
    // onEntityUseSkill adds it as a green HEAL number for AL_HEAL,
    // AB_HIGHNESSHEAL and AB_CHEAL (whatever the result) and plays
    // _heal_effect.wav at the target (was: AL_HEAL only, "+" text).
    if (target && skill_flow::heal_in_level(used.skill)) {
        if (used.level >= 0) {
            popups.push_back(number_over(used.target, damage_number::Kind::heal, used.level,
                                         skill_flow::color(skill_flow::Kind::heal, false), hero));
        }
        sound_events.push_back({"_heal_effect.wav", used.target});
    }
    if (used.source == self) control_casting_ = 0;
    control_skill_event("skill_result", used.skill, used.source, true,
                        Json(Json::Object{{"ok", used.ok}, {"target", used.target}, {"level", used.level}}));
    if (used.source == self) {
        status_ = used.ok ? "used " + skill_name(used.skill) : skill_name(used.skill) + " failed";
        if (link_->trace) link_->trace(status_);
    }
}

RO_ONLINE_HANDLER(Online::on_zc_notify_groundskill) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto ground = decode_ground_skill(packet);
    if (feed) tap().skill_used(ground.source, ground.skill, 0, game_api::FeedCell{ground.at.x, ground.at.y}, true);
    if (auto cast = casts.find(ground.source); cast != casts.end() && cast_cancel::ends_cast(cast->second.skill, ground.skill)) {
        if (feed) tap().cast_ended(ground.source, ground.skill, true);
        casts.erase(cast); // fx-rest: only the cast skill's own packet
    }
    // skill-targets: roBrowserLegacy src/Engine/MapEngine/Skill.js
    // onSkillToGround, the relocation skills: Snap (MO_BODYRELOCATION 264,
    // players only) holds ATTACK's first frame, Shadow Leap (NJ_SHADOWJUMP
    // 529) and Fallen Angel (RL_FALLEN_ANGEL 2564) hold SKILL's, Lope
    // (SU_LOPE 5023) plays SKILL; a monster's SKILL is -1, IDLE
    // (EntityAction.js). skill-motion: each pose starts with
    // entity.fastMoveTo(x, y, 15), and lasts as long as that move: at its end
    // EntityWalk.js (the walk's last step) sets IDLE. fastMoveTo goes in a
    // straight line, max(1, hypot(dx, dy) x 15) ms, and does nothing (no
    // pose) when the unit is on the cell already (was: 600 ms, a guess).
    if (auto* body = body_of(ground.source, hero); body && !body->dead() && is_player(ground.source)) {
        constexpr std::size_t skill_motion = 12; // ACTION.SKILL
        const double dx = double(ground.at.x) - double(body->cell.x), dy = double(ground.at.y) - double(body->cell.y);
        const double move_ms = std::max(1.0, std::hypot(dx, dy) * 15.0);
        actor_motion::Step pose, stand;
        stand.idle = true;
        stand.cut = move_ms;
        pose.play = false;
        bool posed = true;
        switch (ground.skill) {
        case 264: pose.player_action = pose.other_action = player_attack_action(ground.source); break;
        case 529:
        case 2564: pose.player_action = pose.other_action = skill_motion; break;
        case 5023: pose.player_action = pose.other_action = skill_motion, pose.play = true; break;
        default: posed = false; break;
        }
        if (posed && (dx || dy)) body->play({pose, stand});
    }
    if (const auto* effects = effects_of(ground.skill)) {
        // groundEffectId belongs to the skill unit (ZC_SKILL_ENTRY), not
        // drawn yet; groundEffectIdByLevel plays here at the cell.
        if (const auto& by_level = effects->ground_by_level; !by_level.empty()) {
            const auto index = std::clamp<std::size_t>(std::size_t(std::max<int>(ground.level, 1)), 1, by_level.size()) - 1;
            queue_effects({by_level[index]}, 0, ro::GridPoint{ground.at.x, ground.at.y});
        }
        // live-verify2: EffectManager.spamSkill (Skill.js onSkillToGround) also
        // plays effectId with ownerAID = the caster and position = the cell
        // (MH_LAVA_SLIDE 964, MH_VOLCANIC_ASH 975): start at the cell, rows
        // with attachedEntity follow the caster.
        for (const auto& id : effects->on_target) {
            EffectEvent event{id, ground.source, ro::GridPoint{ground.at.x, ground.at.y}};
            event.spot = std::array<float, 2>{float((ground.at.x + 0.5) * cell_size), float((ground.at.y + 0.5) * cell_size)};
            effect_events.push_back(std::move(event));
        }
        queue_effects(effects->on_caster, ground.source);
        // rustnarok-client events.rs MapEvent::GroundSkill (Who::Caster):
        // on the caster, aimed at the cell (NC_COLDSLOWER's 791 snowflakes).
        for (const auto& id : effects->ground_on_caster) {
            EffectEvent event{id, ground.source};
            event.aim = ro::GridPoint{ground.at.x, ground.at.y};
            effect_events.push_back(std::move(event));
        }
    }
    if (ground.source == self) control_casting_ = 0;
    control_skill_event("skill_result", ground.skill, ground.source, true,
                        Json(Json::Object{{"ok", true}, {"cell", Json(Json::Array{int(ground.at.x), int(ground.at.y)})},
                                          {"level", int(ground.level)}}));
    if (ground.source == self) {
        status_ = "used " + skill_name(ground.skill) + " at (" + std::to_string(ground.at.x) + ", " +
                  std::to_string(ground.at.y) + ")";
        if (link_->trace) link_->trace(status_);
    }
}

RO_ONLINE_HANDLER(Online::on_zc_dispel) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto caster = decode_dispel(packet);
    if (feed) {
        const auto cast = casts.find(caster);
        tap().cast_ended(caster, cast != casts.end() ? cast->second.skill : 0, false);
    }
    casts.erase(caster);
    // control (MCP-04): the cast was cancelled; ZC_DISPEL names no skill,
    // so only the hero's own cast (control_casting_) can be named.
    if (caster == self && control_casting_) {
        control_skill_event("skill_cancel", control_casting_, caster, true, Json(Json::Object{}));
        control_casting_ = 0;
    } else if (caster != self && control_log) {
        control_note("skill_cancel", Json(Json::Object{{"source", caster}, {"self", false}, {"attribution", "other"}}));
    }
    // mechanics: Entity.js onEntityCastCancel plays EF_AUTOCOUNTER (131)
    // on the hero when its Auto Counter ends this way (SkillEffect.js
    // KN_AUTOCOUNTER: "hardcoded in onEntityCastCancel").
    if (caster == self && under_auto_counter) {
        if (hp_ > 0) effect_events.push_back({"131", self, {}});
        under_auto_counter = false;
    }
    cast_cancels.push_back(caster); // cast_cancel.hpp: the main loop drops its cast effects
}

RO_ONLINE_HANDLER(Online::on_zc_skill_postdelay) {
    using namespace ro::protocol;
    const auto delay = decode_skill_delay(packet);
    // rathena clif_skill_cooldown (sent to the caster only); 0 lifts it.
    cooldowns.skill(delay.skill, double(delay.delay), double(SDL_GetTicks()));
    if (link_->trace) {
        link_->trace("skill delay " + std::to_string(delay.skill) + " " + std::to_string(delay.delay) + " ms");
    }
}

// combo-window: rathena skill.cpp skill_combo -> clif_combo_delay sends it to
// the area; only the hero's own window is kept (combo_window.hpp says why
// nothing is drawn).
RO_ONLINE_HANDLER(Online::on_zc_combodelay) {
    using namespace ro::protocol;
    const auto combo = decode_combo_delay(packet);
    if (combo.unit != ticket_.login.account_id) return;
    hero_combo = {double(SDL_GetTicks()), double(combo.delay), 0};
    if (link_->trace) link_->trace("combo window " + std::to_string(combo.delay) + " ms");
}

} // namespace client
