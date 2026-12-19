// Minstrel / Wanderer skills. Ported from rathena src/map/skills/archer/metallicsound.cpp, reverberation.cpp,
// greatecho.cpp, severerainstorm.cpp, soundofdestruction.cpp and dominionimpulse.cpp (commit 1c33058), GPL-3.0, with:
//   skill.cpp: skill_check_pc_partner 1146-1220 and skill_check_condition_char_sub (INF2_ISCHORUS: party members of the
//   Minstrel / Wanderer line, alive and able to cast, in AREA_SIZE), WM_GREAT_ECHO's SP (20 % less per partner,
//   skill.cpp:8885-8891) and its partners paying half the SP (skill_check_pc_partner cast_flag), skill_unitsetting
//   6065-6071 (WM_SEVERE_RAINSTORM not on Land Protector), skill_unit_onplace_timer 7381-7384 (UNT_SEVERE_RAINSTORM hits
//   with WM_SEVERE_RAINSTORM_MELEE), severerainstorm.cpp (no equipment change while it runs: canequip_tick);
//   battle.cpp:1795-1796 (SC_SOUNDOFDESTRUCTION doubles the damage taken).
// The songs: circleofnaturessound.cpp, songofmana.cpp, dancewithawarg.cpp, leradsdew.cpp, unlimitedhummingvoice.cpp
//   (party songs the caster must hold), swingdance.cpp, symphonyoflovers.cpp, moonlitserenade.cpp,
//   windmillrushattack.cpp, echosong.cpp, friggssong.cpp (party songs), harmonize.cpp, voiceofsiren.cpp,
//   deepsleeplullaby.cpp, gloomyday.cpp, saturdaynightfever.cpp, melodyofsink.cpp, warcryofbeyond.cpp; their statuses in
//   status.cpp: start values 12052-12125 and 12479-12484, SC_SITDOWN_FORCE 12098-12105 and SC_SATURDAYNIGHTFEVER's
//   end 13853-13854, the ticks 14708-14713 (Voice of Siren), 14724-14731 (Saturday Night Fever), 14972-14978 (Frigg),
//   the regen 5504-5507 / 5411, max HP 3212-3215 / 3250-3251, max SP 3381-3382, STR..LUK 6757-7120, WATK 7383-7384,
//   MATK 7466-7467, CRIT 7529-7530, HIT 7595-7596, FLEE 7691-7694, DEF 7820-7821, MDEF 7960-7961, speed 8082 / 8175-8176,
//   ASPD 8325-8330 (RENEWAL_ASPD), the Symphony of Lovers element resists 4867-4870; skill_castfix_sc 10347-10354;
//   battle.cpp:2008-2011 (SC_DANCEWITHWUG long weapon hits, SC_UNLIMITEDHUMMINGVOICE magic on the attacker side).
// Coverage: WM_METALICSOUND, WM_REVERBERATION, WM_GREAT_ECHO, WM_SEVERE_RAINSTORM(_MELEE), WM_SOUND_OF_DESTRUCTION,
// WM_DOMINION_IMPULSE (dominionimpulse.cpp: sets off NPC_REVERBERATION units), NPC_REVERBERATION (its UNT_REVERBERATION
// trap: skill.cpp:7374-7378 on an enemy, 11415-11417 NPC_REVERBERATION_ATK 50 ms later), TR_SOUNDBLEND
// (archer/soundblend.cpp; SC_SOUNDBLEND hits again when it runs out, status.cpp:14009-14014), and the songs above.
// Also: Voice of Siren keeping the charmed unit from targeting its singer (battle.cpp:7917-7920, unit.cpp:3391) and its
// trap rule (skill.cpp:6744), Gloomy Day's SP cost (skill.cpp:9817-9818) and fixed cast (10362-10363), Unlimited Humming
// Voice / bNoCastCancel / bNoCastCancel2 keeping a cast going (unit.cpp:3425-3428), the SC_DEEPSLEEP / SC_VOICEOFSIREN
// tick_def2 (status.cpp:9783-9785, 9848-9851). The chorus ATK of Dance with Wug (battle.cpp:4608-4616) is 0 in Renewal
// (battle_calc_chorusbonus returns 0, battle.cpp:2860-2862), so nothing is added.
// Also: the whip / instrument bonus of the Severe Rainstorm hits (wd->miscflag & 4, never set by the unit), Reverberation
// hitting skill units (BL_CHAR|BL_SKILL), canequip_tick (pc.cpp:12032-12039, InventoryOps.Equip), Saturday Night Fever
// ending at 100 HP (status.cpp:1645-1646), UNT_REVERBERATION's HP 1 + lv (skill.cpp:6272-6273), damage (7880), break
// (12395-12404) and expiry (12311-12322), the arrow element of Reverberation and Sound Blend (modifyElement).
// Left out: SC_GLOOMYDAY_SK's val2 (rathena does not read it). The canequip_tick of GS_DESPERADO / RL_FIREDANCE /
// CG_ARROWVULCAN is set from UnitSkill (skill.cpp:5113-5116, unit.cpp:2522-2527, 3451-3456).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>The Minstrel / Wanderer sc_type values (status.hpp).</summary>
public static class MinstrelSc
{
    // status.hpp; SC_D_MACHINE = SC_AXE_STOMP + 2 leaves a gap, so SC_SOUNDBLEND is 837
    public const int SoundOfDestruction = 742, SoundBlend = 837;
    public const int SwingDance = 393, SymphonyOfLover = 394, MoonlitSerenade = 395, RushWindmill = 396, EchoSong = 397,
        Harmonize = 398, VoiceOfSiren = 399, SircleOfNature = 401, GloomyDay = 402, GloomyDaySk = 403, SongOfMana = 404,
        DanceWithWug = 405, SaturdayNightFever = 406, LeradsDew = 407, MelodyOfSink = 408, BeyondOfWarcry = 409,
        UnlimitedHummingVoice = 410, SitdownForce = 411, FriggSong = 565, DeepSleep = 400;
}

public static class MinstrelSkills
{
    public const int WM_LESSON = 2412, WM_METALICSOUND = 2413, WM_REVERBERATION = 2414, WM_DOMINION_IMPULSE = 2417,
        WM_SEVERE_RAINSTORM = 2418, WM_GREAT_ECHO = 2426, WM_SOUND_OF_DESTRUCTION = 2429, WM_SEVERE_RAINSTORM_MELEE = 2516;
    public const int WA_SWING_DANCE = 2350, WA_SYMPHONY_OF_LOVER = 2351, WA_MOONLIT_SERENADE = 2352, MI_RUSH_WINDMILL = 2381,
        MI_ECHOSONG = 2382, MI_HARMONIZE = 2383, WM_VOICEOFSIREN = 2420, WM_LULLABY_DEEPSLEEP = 2422, WM_SIRCLEOFNATURE = 2423,
        WM_GLOOMYDAY = 2425, WM_SONG_OF_MANA = 2427, WM_DANCE_WITH_WUG = 2428, WM_SATURDAY_NIGHT_FEVER = 2430,
        WM_LERADS_DEW = 2431, WM_MELODYOFSINK = 2432, WM_BEYOND_OF_WARCRY = 2433, WM_UNLIMITED_HUMMING_VOICE = 2434,
        WM_FRIGG_SONG = 5007;
    /// <summary>The monster skill that places the Reverberation unit Dominion Impulse sets off, and its attack.</summary>
    public const int NPC_REVERBERATION = 725, NPC_REVERBERATION_ATK = 726;
    /// <summary>Troubadour / Trouvere: Sound Blend puts SC_SOUNDBLEND on the target, which the third-job songs read.</summary>
    public const int TR_SOUNDBLEND = 5357;
    private const int ScMysticSymphony = 835;
    public const int UntReverberation = 0xda; // skill.hpp e_skill_unit_id
    private const int KN_BRANDISHSPEAR = 57, LK_SPIRALPIERCE = 397, CR_SHIELDCHARGE = 250, CR_SHIELDBOOMERANG = 251,
        PA_SHIELDCHAIN = 480, LG_SHIELDPRESS = 2310;
    /// <summary>The jobs of the MAPID_MINSTRELWANDERER line: Minstrel, Wanderer, their _T and baby jobs, Troubadour, Trouvere.</summary>
    private static readonly HashSet<int> ChorusJobs = [4068, 4069, 4075, 4076, 4104, 4105, 4263, 4264];
    private const int AreaSize = 14;

    public static void Register(Action<SkillImpl> add)
    {
        add(new MetallicSound());
        add(new ValleyOfDeath()); // WM_DEADHILLHERE (valleyofdeath.cpp)
        add(new Reverberation());
        add(new MageSkills.GroundUnit(NPC_REVERBERATION)); // a trap unit (UNT_REVERBERATION)
        add(new SoundBlend());
        add(new SplashSkillImpl(NPC_REVERBERATION_ATK));
        add(new GreatEcho());
        add(new SevereRainstorm());
        add(new SevereRainstormMelee());
        add(new SoundOfDestruction());
        add(new DominionImpulse());
        foreach (var id in new[] { WM_SIRCLEOFNATURE, WM_SONG_OF_MANA, WM_DANCE_WITH_WUG, WM_LERADS_DEW, WM_UNLIMITED_HUMMING_VOICE })
            add(new HeldPartySong(id));
        foreach (var id in new[] { WA_SWING_DANCE, WA_SYMPHONY_OF_LOVER, WA_MOONLIT_SERENADE, MI_RUSH_WINDMILL, MI_ECHOSONG })
            add(new PartySong(id));
        add(new FriggsSong());
        add(new Harmonize());
        add(new VoiceOfSiren());
        add(new DeepSleepLullaby());
        add(new GloomyDay());
        add(new SaturdayNightFever());
        add(new EnemySong(WM_MELODYOFSINK, (src, lv) => 5 + 5 * lv + Lesson(src)));
        add(new EnemySong(WM_BEYOND_OF_WARCRY, (src, lv) => 12 + 3 * lv + Lesson(src)));
    }

    private static int ScOf(MapInstance map, int skillId) => map.Data!.Skills.Get(skillId)?.Sc ?? -1;
    private static int Splash(MapInstance map, int skillId, int lv) => map.Data!.Skills.Get(skillId)!.GetSplash(lv);
    private static int JobLevel(Unit u, int fallback = 50) => u is Player p ? p.Character.JobLevel : fallback;

    /// <summary>Circle of Nature's Sound, Song of Mana, Dance with Wug, Lerad's Dew, Unlimited Humming Voice: the singer
    /// starts the song, then the party members around get it while the singer still has it.</summary>
    public sealed class HeldPartySong(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = ScOf(map, SkillId);
            if ((flag & 1) != 0)
            {
                if (src.Sc.Has(type)) StatusChange.ScStart2(map, src, target, type, 100, lv, Lesson(src), UnitSkill.Time(map, SkillId, lv));
                return;
            }
            if (src is not Player sd) return;
            if (StatusChange.ScStart2(map, src, target, type, 100, lv, Lesson(src), UnitSkill.Time(map, SkillId, lv)))
                PriestSkills.ForEachPartyMember(map, sd, Splash(map, SkillId, lv),
                    m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>Swing Dance, Symphony of Lovers, Moonlit Serenade, Windmill Rush, Echo Song: everyone in the singer's party
    /// around, the singer included; a monster or a player without a party only sings for the target. Lesson is
    /// skill_get_max(WM_LESSON) = 10 for monsters.</summary>
    public sealed class PartySong(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = ScOf(map, SkillId);
            var lesson = src is Player ? Lesson(src) : 10;
            if (src is not Player sd || sd.Character.PartyId is not > 0 || (flag & 1) != 0)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                StatusChange.ScStart2(map, src, target, type, 100, lv, lesson, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, Splash(map, SkillId, lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
            StatusChange.ScStart2(map, src, target, type, 100, lv, lesson, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>WM_FRIGG_SONG: the target, or the singer's party around.</summary>
    public sealed class FriggsSong() : SkillImpl(WM_FRIGG_SONG)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || sd.Character.PartyId is not > 0 || (flag & 1) != 0)
            {
                var ok = StatusChange.ScStart1(map, src, target, MinstrelSc.FriggSong, 100, lv, UnitSkill.Time(map, SkillId, lv));
                UnitSkill.NoDamage(map, target, target, SkillId, lv, ok);
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, Splash(map, SkillId, lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    /// <summary>MI_HARMONIZE: both the singer and the target lose stats.</summary>
    public sealed class Harmonize() : SkillImpl(MI_HARMONIZE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var duration = UnitSkill.Time(map, SkillId, lv);
            if (src != target)
                UnitSkill.NoDamage(map, src, src, SkillId, lv, StatusChange.ScStart1(map, src, src, MinstrelSc.Harmonize, 100, lv, duration));
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart1(map, src, target, MinstrelSc.Harmonize, 100, lv, duration));
        }
    }

    /// <summary>WM_VOICEOFSIREN: charms everyone around (BCT_ALL | BCT_WOS); val2 is the singer.</summary>
    public sealed class VoiceOfSiren() : SkillImpl(WM_VOICEOFSIREN)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var rate = lv * 6 + (src is Player ? Lesson(src) : 1) * 2 + JobLevel(src) / 2;
            var duration = UnitSkill.Time(map, SkillId, lv);
            var f = flag | SkillFlag.BctAll | SkillFlag.BctWos | 1;
            SkillAttack.ForEachInRange(map, src, Splash(map, SkillId, lv), src, f,
                t => StatusChange.ScStart2(map, src, t, MinstrelSc.VoiceOfSiren, rate, lv, src.Id, duration));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>WM_LULLABY_DEEPSLEEP: Deep Sleep on the enemies around the target; the duration loses the target's
    /// (base INT * 50 + level * 50) ms.</summary>
    public sealed class DeepSleepLullaby() : SkillImpl(WM_LULLABY_DEEPSLEEP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var rate = 4 * lv + Lesson(src) * 2 + SkillHelpers.Level(src) / 15 + (src is Player ? JobLevel(src) / 5 : 0);
                var baseInt = target switch { Player tp => tp.Character.Int, Mob tm => tm.Data.Status.Int, _ => Combat.StatusOf(target).Int };
                var duration = UnitSkill.Time(map, SkillId, lv) - (baseInt * 50 + SkillHelpers.Level(target) * 50);
                StatusChange.ScStart1(map, src, target, SorcererSc.DeepSleep, rate, lv, duration);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, Splash(map, SkillId, lv), src, f, t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
        }
    }

    /// <summary>WM_GLOOMYDAY: SC_GLOOMYDAY_SK on players who know a spear or shield skill, else SC_GLOOMYDAY.</summary>
    public sealed class GloomyDay() : SkillImpl(WM_GLOOMYDAY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var duration = UnitSkill.Time(map, SkillId, lv);
            if (target is Player d && (SkillTree.Check(d, KN_BRANDISHSPEAR) > 0 || SkillTree.Check(d, LK_SPIRALPIERCE) > 0
                || SkillTree.Check(d, CR_SHIELDCHARGE) > 0 || SkillTree.Check(d, CR_SHIELDBOOMERANG) > 0
                || SkillTree.Check(d, PA_SHIELDCHAIN) > 0 || SkillTree.Check(d, LG_SHIELDPRESS) > 0))
            {
                StatusChange.ScStart1(map, src, target, MinstrelSc.GloomyDaySk, 100, lv, duration);
                return;
            }
            StatusChange.ScStart1(map, src, target, MinstrelSc.GloomyDay, 100, lv, duration);
        }
    }

    /// <summary>WM_SATURDAY_NIGHT_FEVER: players only, after a chance roll on the singer.</summary>
    public sealed class SaturdayNightFever() : SkillImpl(WM_SATURDAY_NIGHT_FEVER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, MinstrelSc.SaturdayNightFever, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            if (src is not Player sd) return;
            if (map.Random.Next(100) >= sd.Status.Int / 6 + sd.Character.JobLevel / 5 + lv * 4 + Lesson(sd)) return;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, Splash(map, SkillId, lv), src, f, t =>
            {
                if (t is Player) UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f);
            });
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>WM_MELODYOFSINK, WM_BEYOND_OF_WARCRY: the enemy players around, after a chance roll.</summary>
    public sealed class EnemySong(int skillId, Func<Unit, int, int> chance) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            if (map.Random.Next(100) >= chance(src, lv)) return;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, Splash(map, SkillId, lv), src, f, t =>
            {
                if (t is Player) UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f);
            });
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    private static int Lesson(Unit u) => u is Player p ? SkillTree.Check(p, WM_LESSON) : 0;

    /// <summary>skill_check_pc_partner for INF2_ISCHORUS skills: the party's Minstrels / Wanderers around (the caster not counted).</summary>
    public static List<Player> ChorusPartners(MapInstance map, Player sd, int range = AreaSize)
    {
        if (map.Data?.Battle.Get("player_skill_partner_check", 1) == 0) return Enumerable.Repeat(sd, 12).ToList(); // MAX_PARTY
        if (sd.Character.PartyId is not > 0) return [];
        return map.Units.OfType<Player>().Where(t => t != sd && !t.IsDead && t.Character.PartyId == sd.Character.PartyId
            && ChorusJobs.Contains(t.Character.Class) && Math.Abs(t.X - sd.X) <= range && Math.Abs(t.Y - sd.Y) <= range
            && t.Sc.CantCast == 0).Take(12).ToList();
    }

    public sealed class MetallicSound() : SkillImpl(WM_METALICSOUND)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 120 * lv + 60 * (src.Unit is Player ? Lesson(src.Unit) : 1);
            if (target.Unit.Sc.Has(Sc.Sleep)) ratio += 100;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (target.Unit.Sc.Has(MinstrelSc.SoundBlend)) ratio += ratio * 50 / 100;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.End(map, target, MinstrelSc.SoundBlend);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    public sealed class Reverberation() : SkillImpl(WM_REVERBERATION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 700 + 300 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (target.Unit.Sc.Has(MinstrelSc.SoundBlend)) ratio += ratio * 50 / 100;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.End(map, target, MinstrelSc.SoundBlend);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), src, src, target, SkillId, lv, tick, flag);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, sk.GetSplash(lv), src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f),
                skillUnits: true); // BL_CHAR|BL_SKILL (reverberation.cpp:39)
        }
    }

    /// <summary>TR_SOUNDBLEND (archer/soundblend.cpp): a magic hit now and SC_SOUNDBLEND, which hits again when it runs out
    /// (status.cpp:14009-14014); the arrow element is MinstrelSkills.Element.</summary>
    public sealed class SoundBlend() : SkillImpl(TR_SOUNDBLEND)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            CastEndDamageId(map, src, target, lv, tick, 0);
            if (target.IsDead) return;
            StatusChange.Start(map, src, target, MinstrelSc.SoundBlend, 10000, lv, src.Id, 0, 0, UnitSkill.Time(map, SkillId, lv), ScStart.None);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 120 * lv + 5 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc.Has(ScMysticSymphony) == true)
            {
                ratio += ratio;
                if (target.Status.Race is RcFish or RcDemihuman) ratio += ratio * 50 / 100;
            }
        }
    }

    /// <summary>status_change_end of SC_SOUNDBLEND by its timer: the singer's Sound Blend hits once more (status.cpp:14009-14014).</summary>
    public static void TimedOut(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != MinstrelSc.SoundBlend || map.Find(e.Val2) is not { IsDead: false } src || src.Map != map || bl.IsDead) return;
        UnitSkill.CastEndDamageId(map, src, bl, TR_SOUNDBLEND, e.Val1, now, SkillFlag.Level | SkillFlag.Animation);
    }

    public sealed class GreatEcho() : SkillImpl(WM_GREAT_ECHO)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 250 + 500 * lv;
            if (src.Unit is Player sd && sd.Map is { } map)
            {
                ratio += Lesson(sd) * 50;
                if (ChorusPartners(map, sd).Count > 0) ratio *= 2;
            }
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            // skill_check_pc_partner(cast_flag 1): every partner pays half the SP
            if (src is Player sd)
            {
                var sp = map.Data.Skills.Get(SkillId)!.Require.Sp[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1] / 2;
                foreach (var t in ChorusPartners(map, sd).Where(t => t != sd).Distinct()) StatusChange.Charge(map, t, 0, sp);
            }
        }
    }

    /// <summary>skill_check_condition_castend (skill.cpp:8885-8891): Great Echo costs 20 % less SP per partner.</summary>
    public static int SpCost(MapInstance map, Player sd, int skillId, int sp)
    {
        if (skillId != WM_GREAT_ECHO) return sp;
        var count = ChorusPartners(map, sd).Count;
        return count > 0 ? sp - sp * 20 * count / 100 : sp;
    }

    public sealed class SevereRainstorm() : SkillImpl(WM_SEVERE_RAINSTORM)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (map.Cells.HasCell(x, y, MapCells.CellLandProtector)) return; // skill.cpp:6065-6071
            if (src is Player sd) SetCanEquipTick(sd, tick + UnitSkill.Time(map, SkillId, lv)); // no equipment change while it runs
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }

        /// <summary>severerainstorm.cpp:18: flag |= 1, the ammo goes when the group is deleted.</summary>
        public override bool AmmoAtGroupDelete => true;
    }

    public sealed class SevereRainstormMelee() : WeaponSkillImpl(WM_SEVERE_RAINSTORM_MELEE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv + (src.Status.Dex / 300 + src.Status.Agi / 200);
            if ((mflag & 4) != 0) ratio += 20 * lv; // whip / instrument (wd->miscflag & 4; the unit's skill_attack passes 0)
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>WM_SOUND_OF_DESTRUCTION: enemy players around take double damage for a while.</summary>
    public sealed class SoundOfDestruction() : SkillImpl(WM_SOUND_OF_DESTRUCTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                if (target is Player)
                    StatusChange.ScStart1(map, src, target, MinstrelSc.SoundOfDestruction, 100, lv, Lesson(src) * 500 + UnitSkill.Time(map, SkillId, lv));
                return;
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => { if (bl is Player) UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f); });
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>WM_DOMINION_IMPULSE: sets off the NPC_REVERBERATION units in the area (skill_active_reverberation,
    /// dominionimpulse.cpp:15-38).</summary>
    public sealed class DominionImpulse() : SkillImpl(WM_DOMINION_IMPULSE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var g in SkillUnits.Groups(map).Where(g => g.SkillId == NPC_REVERBERATION).ToList())
                foreach (var u in g.Units.Where(u => u.Alive && Math.Abs(u.X - x) <= i && Math.Abs(u.Y - y) <= i).ToList())
                    SetOffReverberation(map, g, u, tick, 0);
        }
    }

    /// <summary>A Reverberation unit goes off: UNT_USED_TRAPS look, skill_trap_splash around it (each target gets an
    /// NPC_REVERBERATION_ATK 50 ms later, skill.cpp:11415-11417), and the group ends after <paramref name="keep"/> ms.</summary>
    // Ported from rathena src/map/skill.cpp:7374-7378, 11415-11417 and dominionimpulse.cpp:27-37 (commit 1c33058), GPL-3.0
    public static void SetOffReverberation(MapInstance map, SkillUnitGroup g, SkillUnitCell u, long tick, int keep)
    {
        if (g.UnitId != UntReverberation) return;
        foreach (var c in g.Units.Where(c => c.Alive))
            map.SendArea(c.X, c.Y, new RoServer.Protocol.ZcSpriteChange2 { Aid = (uint)c.Id, Type = 0, Val = SkillUnits.UntUsedTraps });
        g.UnitId = SkillUnits.UntUsedTraps;
        g.Limit = tick - g.Tick + keep;
        if (map.Find(g.SrcId) is not { } ss || map.Data!.Skills.Get(g.SkillId) is not { } sk) return;
        var splash = sk.GetSplash(g.SkillLv);
        var flag = SkillUnits.TargetFlag(sk);
        var lv = g.SkillLv;
        foreach (var t in map.UnitsInRange(u.X, u.Y, splash).Where(t => !t.IsDead && t is Player or Mob or Companion
                     && Math.Max(Math.Abs(t.X - u.X), Math.Abs(t.Y - u.Y)) <= splash).ToList())
        {
            if (!SkillAttack.CheckTarget(ss, t, flag)) continue;
            var tid = t.Id;
            map.Actor.AddTimer(tick + 50, now =>
            {
                if (ss.Map == map && !ss.IsDead && map.Find(tid) is { IsDead: false } bl)
                    UnitSkill.CastEndDamageId(map, ss, bl, NPC_REVERBERATION_ATK, lv, now, 0);
            });
        }
    }

    private sealed class EquipTick { public long Tick; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, EquipTick> CanEquip = new();

    /// <summary>sd->canequip_tick (severerainstorm.cpp:20): equipment cannot be changed before this tick.</summary>
    public static void SetCanEquipTick(Player sd, long tick) => CanEquip.GetOrCreateValue(sd).Tick = tick;

    /// <summary>pc_equipitem (pc.cpp:12032-12039): DIFF_TICK(sd->canequip_tick, gettick()) > 0 refuses the item.</summary>
    public static bool EquipLocked(Player sd) => sd.Map is { } map && CanEquip.TryGetValue(sd, out var e) && e.Tick > map.Now;

    /// <summary>status_damage (status.cpp:1645-1646): SC_SATURDAYNIGHTFEVER ends at 100 HP or less.</summary>
    public static void AfterDamage(MapInstance map, Unit target)
    {
        if (!target.Sc.Empty && target.Sc.Has(MinstrelSc.SaturdayNightFever) && !target.IsDead && Combat.Hp(target) <= 100)
            StatusChange.End(map, target, MinstrelSc.SaturdayNightFever);
    }

    /// <summary>modifyElement of reverberation.cpp:45-50 and soundblend.cpp:40-45: a player's hit takes sd->bonus.arrow_ele.</summary>
    public static int Element(BattleUnit src, int skillId, int ele) =>
        (skillId is WM_REVERBERATION or TR_SOUNDBLEND || TroubadourSkills.ArrowElement(skillId)) && src.Player is { } sd ? StatusCalcPort.BonusOf(sd).ArrowEle : ele;

    /// <summary>skill_unit_timer, a Reverberation running out (skill.cpp:12311-12322): a cell knocked to 0 HP goes quietly,
    /// a live one goes off and the group stays 1 s as a used trap.</summary>
    public static bool ReverberationExpired(MapInstance map, SkillUnitGroup g, long tick)
    {
        if (g.UnitId != UntReverberation) return false;
        foreach (var u in g.Units.Where(u => u.Alive && u.Val1 <= 0).ToList()) SkillUnits.DelUnit(map, g, u);
        if (g.Units.FirstOrDefault(u => u.Alive) is { } live)
        {
            SetOffReverberation(map, g, live, tick, 1000);
            return true;
        }
        SkillUnits.DelGroup(map, g);
        return true;
    }

    /// <summary>skill_unit_timer (skill.cpp:12395-12404): a Reverberation broken by damage goes off.</summary>
    public static bool ReverberationBroken(MapInstance map, SkillUnitGroup g, long tick)
    {
        if (g.UnitId != UntReverberation || g.Units.FirstOrDefault(u => u.Alive && u.Val1 <= 0) is not { } u) return false;
        SetOffReverberation(map, g, u, tick, 1000);
        return true;
    }

    // ---- units and battle ----

    /// <summary>battle_check_target (battle.cpp:7917-7920) and unit_can_attack (unit.cpp:3391): a unit charmed by Voice of
    /// Siren cannot target or attack the singer (val2).</summary>
    public static bool SirenCharmed(Unit src, Unit target) =>
        target is Player && !src.Sc.Empty && src.Sc.Get(MinstrelSc.VoiceOfSiren) is { } e && e.Val2 == target.Id;

    /// <summary>skill_unit_onplace_timer (skill.cpp:6744): a trap does not go off on the singer who charmed its owner.</summary>
    public static bool SirenSparesTrap(Unit ss, Unit bl, SkillData sk) =>
        !ss.Sc.Empty && ss.Sc.Get(MinstrelSc.VoiceOfSiren) is { } e && e.Val2 == bl.Id && sk.Inf2.Contains("IsTrap");

    /// <summary>skill_unit_onplace_timer UNT_SEVERE_RAINSTORM (skill.cpp:7381-7384).</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        if (g.UnitId == UntReverberation) // skill.cpp:7374-7378: an enemy steps on it
        {
            if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) > 0) SetOffReverberation(map, g, u, tick, 1000);
            return true;
        }
        if (g.SkillId != WM_SEVERE_RAINSTORM) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) > 0 && SkillUnits.Hit(map, g, bl, tick))
            SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, WM_SEVERE_RAINSTORM_MELEE, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    // ---- song statuses ----

    /// <summary>status_change_start values (status.cpp:12052-12125, 12479-12484). val2 is the Lesson level.</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4,
        long tick, ref int tickTime)
    {
        switch (type)
        {
            case MinstrelSc.SwingDance: val3 = 3 * val1 + val2; break;
            case MinstrelSc.SymphonyOfLover: val3 = 2 * val1 + val2 + JobLevel(bl) / 4; break;
            case MinstrelSc.MoonlitSerenade or MinstrelSc.RushWindmill: val3 = 4 + val1 * 3 + val2 + JobLevel(bl) / 5; break;
            case MinstrelSc.EchoSong: val3 = 6 * val1 + val2 + JobLevel(bl) / 4; break;
            case MinstrelSc.Harmonize: val2 = 5 + 5 * val1; break;
            case MinstrelSc.SircleOfNature: val2 = 50 * val1; break;
            case MinstrelSc.SongOfMana:
                SkillHelpers.Heal(map, bl, 0, Combat.StatusOf(bl).MaxSp * (val1 <= 2 ? 10 : val1 <= 4 ? 15 : 20) / 100);
                val3 = 50 * val1;
                break;
            case MinstrelSc.SaturdayNightFever:
                if (val4 == 0) val4 = UnitSkill.Time2(map, WM_SATURDAY_NIGHT_FEVER, val1);
                if (val4 == 0) val4 = 3000;
                val3 = (int)(tick / val4);
                tickTime = val4;
                break;
            case MinstrelSc.GloomyDay:
                val2 = 20 + 5 * val1;
                val3 = 15 + 5 * val1;
                if (bl is Player && map.Random.Next(100) < val1) val4 = 1; // half the walk speed (riding is not dropped here)
                break;
            case MinstrelSc.GloomyDaySk:
                val2 = 15 + map.Random.Next(Math.Max(1, (bl is Player gp ? SkillTree.Check(gp, WM_LESSON) * 5 : 0) + val1 * 10));
                break;
            case MinstrelSc.SitdownForce:
                if (bl is Player sp && !Sitting.IsSitting(sp))
                {
                    Sitting.SetSit(map, sp);
                    Sitting.SkillSit(map, sp, true);
                    Sitting.NotifySit(map, sp);
                }
                break;
            case MinstrelSc.DanceWithWug: val3 = 5 * val1; val4 = 20 + 10 * val1; break;
            case MinstrelSc.LeradsDew: val3 = 2 + 3 * val1 + Math.Min(3 * val2, 25); break;
            case MinstrelSc.MelodyOfSink: val2 = 10 * val1; val3 = 2 + 2 * val1; break;
            case MinstrelSc.BeyondOfWarcry: val2 = 10 + 10 * val1; val3 = 4 * val1; break;
            case MinstrelSc.UnlimitedHummingVoice: val3 = 4 * val1 + Math.Min(3 * val2, 15); break;
            case MinstrelSc.FriggSong:
                val2 = 5 * val1;
                val3 = 80 + 20 * val1;
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
            case MinstrelSc.VoiceOfSiren: // status.cpp:11166-11168 (interval 2250, 9583-9584)
                tickTime = 2250;
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
                break;
        }
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case MinstrelSc.SaturdayNightFever: // status.cpp:14724-14731: 1 % HP / SP drain
                if (--e.Val3 >= 0)
                {
                    var curSp = bl is Player sp ? sp.Character.Sp : 0;
                    if (!StatusChange.Charge(map, bl, (int)(Combat.Hp(bl) / 100), curSp / 100)) return 0;
                    return e.Val4;
                }
                return 0;
            case MinstrelSc.FriggSong: // status.cpp:14972-14978
                if (--e.Val4 >= 0)
                {
                    SkillHelpers.Heal(map, bl, e.Val3, 0);
                    return 1000;
                }
                return 0;
            case MinstrelSc.VoiceOfSiren: // status.cpp:14710-14713 (ET_THROB), then the interval rule
                if (e.Val4 >= 0) map.SendArea(bl.X, bl.Y, new RoServer.Protocol.ZcEmotion { Gid = bl.Id, Type = 3 /* ET_THROB (clif.hpp:267) */ });
                if (e.Val4 >= 100)
                {
                    var next = Math.Min(e.Val4, 2250);
                    e.Val4 -= 2250;
                    return next;
                }
                return 0;
        }
        return null;
    }

    /// <summary>status_change_end (status.cpp:13853-13854): Saturday Night Fever leaves the sit-down for its time2.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == MinstrelSc.SaturdayNightFever)
            StatusChange.ScStart1(map, bl, bl, MinstrelSc.SitdownForce, 100, e.Val1, UnitSkill.Time2(map, WM_SATURDAY_NIGHT_FEVER, e.Val1));
    }

    private static int Val(StatusChanges sc, int type, int which) => sc.Get(type) is { } e
        ? which switch { 1 => e.Val1, 2 => e.Val2, 3 => e.Val3, _ => e.Val4 }
        : 0;

    /// <summary>status_calc_str..luk (status.cpp:6757-7120).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (Val(sc, MinstrelSc.Harmonize, 2) is var h and > 0) { s.Str -= h; s.Agi -= h; s.Vit -= h; s.Int -= h; s.Dex -= h; s.Luk -= h; }
        s.Str -= Val(sc, MinstrelSc.BeyondOfWarcry, 2);
        s.Int -= Val(sc, MinstrelSc.MelodyOfSink, 2);
    }

    /// <summary>The end of the derived calc: DEF (7820), MDEF (7960), HIT (7595), FLEE (7691-7694).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        s.Def += Val(sc, MinstrelSc.EchoSong, 3);
        if (sc.Get(MinstrelSc.SymphonyOfLover) is { } sol) s.Mdef += s.Mdef * sol.Val3 / 100;
        if (sc.Get(MinstrelSc.SaturdayNightFever) is { } snf)
        {
            s.Hit -= 50 + 50 * snf.Val1;
            s.Flee -= 20 + 30 * snf.Val1;
        }
        if (sc.Get(MinstrelSc.GloomyDay) is { } gd) s.Flee -= s.Flee * gd.Val2 / 100;
    }

    public static int Watk(StatusChanges sc) => Val(sc, MinstrelSc.RushWindmill, 3);
    public static int Matk(StatusChanges sc) => Val(sc, MinstrelSc.MoonlitSerenade, 3);
    public static int Critical(StatusChanges sc) => Val(sc, MinstrelSc.BeyondOfWarcry, 3);
    public static int MaxHpRate(StatusChanges sc) =>
        Val(sc, MinstrelSc.FriggSong, 2) + Val(sc, MinstrelSc.LeradsDew, 3) - Val(sc, MinstrelSc.BeyondOfWarcry, 3);
    public static int MaxSpRate(StatusChanges sc) => -Val(sc, MinstrelSc.MelodyOfSink, 3);
    public static int RegenHp(StatusChanges sc) => Val(sc, MinstrelSc.SircleOfNature, 2);
    public static int RegenSp(StatusChanges sc) => Val(sc, MinstrelSc.SongOfMana, 3);

    /// <summary>pc_bonus subele (status.cpp:4867-4870): Symphony of Lovers resists ghost and holy.</summary>
    public static void SubEle(StatusChanges sc, int[] subEle)
    {
        if (sc.Get(MinstrelSc.SymphonyOfLover) is not { } sol) return;
        subEle[8] += sol.Val1 * 3; // ELE_GHOST
        subEle[6] += sol.Val1 * 3; // ELE_HOLY
    }

    /// <summary>skill_castfix_sc fixcast_r (skill.cpp:10347-10354): SC_DANCEWITHWUG's val4, SC_SWINGDANCE lv * 6.</summary>
    /// <summary>status_get_sc_def tick_def2 (status.cpp:9783-9785, 9848-9851): SC_DEEPSLEEP INT * 25 + level * 50 (the
    /// current INT stands in for the base status), SC_VOICEOFSIREN level * 100 + job level * 200 (1 for non-players).</summary>
    public static int TickDef2(Unit bl, int type, StatusData status) => type switch
    {
        MinstrelSc.DeepSleep => status.Int * 25 + Combat.Side(bl).Level * 50,
        MinstrelSc.VoiceOfSiren => Combat.Side(bl).Level * 100 + JobLevel(bl, 1) * 200,
        _ => 0,
    };

    /// <summary>skill_get_requirement (skill.cpp:9817-9818): under Gloomy Day every skill costs 10 % SP more per level of the skill used.</summary>
    public static int GloomyDaySp(StatusChanges sc, int lv, int sp) => !sc.Empty && sc.Has(MinstrelSc.GloomyDay) ? sp + sp * (lv * 10) / 100 : sp;

    /// <summary>skill_castfix_sc (skill.cpp:10362-10363): Gloomy Day adds 500 ms of fixed cast per level; for players the
    /// level was replaced by their WL_RADIUS level a few lines above (10345), as in rathena.</summary>
    public static int GloomyDayFixedCast(StatusChanges sc, int lv) => sc.Has(MinstrelSc.GloomyDay) ? lv * 500 : 0;

    /// <summary>unit_skillcastcancel type&amp;2 (unit.cpp:3425-3428): bNoCastCancel2 always, SC_UNLIMITEDHUMMINGVOICE or
    /// bNoCastCancel outside GvG and Battleground maps keep a cast from being interrupted.</summary>
    public static bool NoCastCancel(MapInstance map, Unit u)
    {
        if (u is not Player sd) return false;
        var b = sd.Status?.Bonus;
        if (b?.NoCastCancel2 == true) return true;
        if (!(sd.Sc.Has(MinstrelSc.UnlimitedHummingVoice) || b?.NoCastCancel == true)) return false;
        if (map.World is not { } w) return true;
        return !WoeBattle.FlagGvg2(w, map.Name) && !w.MapFlags.On(map.Name, MapFlags.Battleground);
    }

    public static int FixcastRate(StatusChanges sc, int lv) =>
        Math.Max(Val(sc, MinstrelSc.DanceWithWug, 4), sc.Has(MinstrelSc.SwingDance) ? lv * 6 : 0);

    /// <summary>status_calc_speed haste (status.cpp:8175-8176): SC_SWINGDANCE's val3.</summary>
    public static int Haste(StatusChanges sc) => Val(sc, MinstrelSc.SwingDance, 3);

    /// <summary>status_calc_speed slow (status.cpp:8082): Gloomy Day with val4 halves the speed.</summary>
    public static int Slow(StatusChanges sc) => sc.Get(MinstrelSc.GloomyDay) is { Val4: not 0 } ? 50 : 0;

    /// <summary>status_calc_aspd (RENEWAL_ASPD, status.cpp:8325-8330).</summary>
    public static int AspdBonus(StatusChanges sc) =>
        Val(sc, MinstrelSc.SwingDance, 3) + Val(sc, MinstrelSc.DanceWithWug, 3) - Val(sc, MinstrelSc.GloomyDay, 3);

    /// <summary>battle_calc_damage on the attacker (battle.cpp:2008-2011).</summary>
    public static long SourceDamage(StatusChanges sc, long damage, int flag)
    {
        if (sc.Get(MinstrelSc.DanceWithWug) is { } wug && (flag & (BfLong | BfWeapon)) == (BfLong | BfWeapon))
            damage += damage * wug.Val1 / 100;
        if (sc.Get(MinstrelSc.UnlimitedHummingVoice) is { } uhv && (flag & BfMagic) != 0)
            damage += damage * uhv.Val3 / 100;
        return damage;
    }

    /// <summary>battle_calc_damage (battle.cpp:1795-1796): SC_SOUNDOFDESTRUCTION doubles the damage taken.</summary>
    public static long TargetDamage(Unit target, long damage) => target.Sc.Has(MinstrelSc.SoundOfDestruction) ? damage * 2 : damage;

    public const int WM_DEADHILLHERE = 2421;

    /// <summary>
    /// WM_DEADHILLHERE (valleyofdeath.cpp:12-27): a dead player stands up with HP equal to its SP (at least 1) and loses
    /// (60 - 10 * level) % of that SP; pc_revive(sd, true, true) only sends HP / SP and stands it up (pc.cpp:10149-10163).
    /// It may target the dead (skill.cpp:4398-4410).
    /// </summary>
    public sealed class ValleyOfDeath() : SkillImpl(WM_DEADHILLHERE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Player tp) return;
            var c = tp.Character;
            if (!tp.IsDead && c.Hp != 0) return; // status_isdead
            c.Hp = Math.Max(c.Sp, 1);
            c.Sp -= c.Sp * (60 - 10 * lv) / 100;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            tp.IsDead = false; // pc_setstand
            EnterSequence.Par(tp, Sp.Hp, c.Hp);
            EnterSequence.Par(tp, Sp.Sp_, c.Sp);
            Battle.WarpInvincibility.Set(map, tp); // pc_revive: pc_setinvincibletimer (pc.cpp:10155)
            if (tp.OnMap && tp.Map == map) GuildActiveSkills.RefreshAuras(map, tp);
            Combat.Resurrection(map, tp); // clif_resurrection
        }
    }
}
