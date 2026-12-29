// The Skill service of the Game API (ISkillApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.SkillsGm.cs:
// GM command operations of the Skill group (GameApi/Skills.Gm.cs, PRD M6-4).
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/atcommand.cpp:3819-3855 ACMD_FUNC(questskill), 1166-1197 ACMD_FUNC(resetcooltime), 1092-1121 ACMD_FUNC(option),
//     5007-5090 ACMD_FUNC(mount_peco), 10131-10141 ACMD_FUNC(mount2), 1429-1455 ACMD_FUNC(healap),
//     3910-3927 ACMD_FUNC(spiritball), 3929-3946 ACMD_FUNC(soulball);
//   src/map/skill.cpp:13937-13945 skill_blockpc_clear, 13991-13999 skill_blockhomun_clear;
//   src/map/pc.cpp:984-1002 pc_addsoulball, 1010-1028 pc_delsoulball; src/map/clif.cpp:4962-4977 clif_soulball.
// The MATK of the soul spheres (status.cpp:6274-6278) is in Status/StatusCalcPort.cs; SC_SOULENERGY (CalcFlags Matk)
// recalculates it when pc_addsoulball / pc_delsoulball start or end the status. Both live in Core as
// Skills/SoulReaperSkills.cs SoulBalls, shared by the GM command, Soul Reaper and Soul Ascetic.
// @mount refuses a disguised player first (atcommand.cpp:5011-5014, msg 212). Left out:
// skill_blockmerc_clear (mercenaries have no skill layer and so no skill cooldowns to clear).
//
// From GameApiImpl.Skills.cs:
// Skill operations (GameApi/Skills.cs): job changes, learned skills and status changes. Rules: Skills/SkillTree.cs,
// Status/StatusChange.cs; this file checks the caller and runs on the subject's map queue (P3).
//
// From GameApiImpl.Items.cs:
// The Status and Skill groups of the Game API (PRD §5.4, §6.4 S4, §7 M2-2): item scripts add
// bonuses through Status.AddModifier while status_calc_pc runs them, consumables heal through
// Status.ItemHeal / PercentHeal and cast item skills through Skill.ItemSkill (Skills/SkillItems.cs). The rules are in
// Status/BonusPort.cs, Status/StatusCalcPort.cs and Items/ItemUse.cs.
using RoServer.Core.Items;
using RoServer.Core.Primitives;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Api;

internal sealed partial class SkillApiService : ApiServiceBase, ISkillApi
{
    internal SkillApiService(GameApiFacade api) : base(api) { }

    private const int MadoRobot = 0, MadoSuit = 2; // e_mado_type (pc.hpp)

    public ApiResult LearnQuestSkill(CallContext ctx, int skillId)
    {
        if (Denied(ctx, "Skill.LearnQuestSkill")) return ResultCode.NotPermitted;
        if (_world.Data.Skills.Get(skillId) is not { } s) return ResultCode.NotFound; // msg 198
        if (!s.Inf2.Contains("IsQuest")) return ResultCode.InvalidArgument; // msg 197
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (SkillTree.Check(p, skillId) > 0) return ResultCode.Unavailable; // msg 196
            // pc_skill(sd, skill_id, 1, ADDSKILL_PERMANENT)
            p.Skills[skillId] = 1;
            p.SkillState.Tree.Add(skillId); // status.skill[idx].id = skill_id (pc.cpp:5453-5455)
            SkillTree.Calc(p, _world.Data);
            StatusNotify.Recalc(p, _world.Data);
            SkillTree.SendList(p, _world.Data);
            return ApiResult.Success;
        });
    }

    public ApiResult<IReadOnlyList<string>> ResetCooldowns(CallContext ctx)
    {
        if (Denied(ctx, "Skill.ResetCooldowns")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            var data = _world.Data;
            var now = p.OnMap && p.Map is { } m ? m.Now : 0;
            var display = data.Battle.Get("display_status_timers", 1) != 0;
            var names = new List<string>();
            // sd->scd holds only running cooldowns (skill_blockpc_end erases its entry); here an entry stays until it is
            // overwritten, so the ones already over are skipped. rathena walks an unordered map; this goes by skill id.
            void Clear(Dictionary<int, long> scd)
            {
                foreach (var (skill, until) in scd.OrderBy(e => e.Key))
                {
                    if (until <= now) continue;
                    names.Add(data.Skills.Get(skill)?.Name ?? skill.ToString());
                    if (display) p.Send(new ZcSkillPostdelay { SkillId = (ushort)skill, DelayTm = 0 }); // clif_skill_cooldown(sd, id, 0)
                }
                scd.Clear();
            }
            Clear(p.SkillState.Cooldowns);
            if (p.Homun is { IsActive: true } hd) Clear(hd.SkillCooldowns); // hom_is_active: skill_blockhomun_clear
            if (p.Merc is { } md) Clear(md.SkillCooldowns); // skill_blockmerc_clear (atcommand.cpp:1188-1195)
            return ApiResult<IReadOnlyList<string>>.Success(names);
        });
    }

    public ApiResult SetOptionBits(CallContext ctx, int opt1, int opt2, int option)
    {
        if (Denied(ctx, "Skill.SetOptionBits")) return ResultCode.NotPermitted;
        if (opt1 < 0 || opt2 < 0 || option < 0) return ResultCode.InvalidArgument; // msg 921
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            p.Sc.Opt1 = opt1;
            p.Sc.Opt2 = opt2;
            ScriptUnits.SetOption(p, _world.Data, option); // pc_setoption sends clif_changeoption with opt1 / opt2
            return ApiResult.Success;
        });
    }

    /// <summary>clif_displaymessage(sd->fd, ...): the lines go to the subject's own client, now.</summary>
    private static void SubjectNotice(Player p, string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var line in text.Split('\n'))
            if (line.Length > 0) RoServer.Core.World.EnterSequence.DisplayMessage(p, line);
    }

    public ApiResult<ClassMount> ToggleClassMount(CallContext ctx, int variant, Func<ClassMount, string?>? notice = null)
    {
        if (Denied(ctx, "Skill.ToggleClassMount")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            void Say(ClassMount outcome) => SubjectNotice(p, notice?.Invoke(outcome)); // before the change (atcommand.cpp:5023-5067)
            if (p.Disguise != 0) return new ApiResult<ClassMount>(ResultCode.Unavailable, ClassMount.Disguised); // sd->disguise
            var data = _world.Data;
            int Lv(string name) => data.Skills.IdOf(name) is var id and > 0 ? SkillTree.Check(p, id) : 0;
            bool Third(string mapId) => data.Jobs.Get(p.Character.Class) is { } job && data.Jobs.IsJob(job.MapId, 0xffff, mapId);
            var option = p.Character.Option;
            if (Third("RUNE_KNIGHT") && Lv("RK_DRAGONTRAINING") > 0)
            {
                if ((option & UnitOption.OptionDragon) == 0)
                {
                    var dragon = variant switch
                    {
                        2 => 0x00800000, 3 => 0x01000000, 4 => 0x02000000, 5 => 0x04000000, // OPTION_DRAGON2..5
                        _ => UnitOption.OptionDragon1,
                    };
                    Say(ClassMount.DragonOn);
                    ScriptUnits.SetOption(p, data, option | dragon);
                    return ApiResult<ClassMount>.Success(ClassMount.DragonOn);
                }
                Say(ClassMount.DragonOff);
                ScriptUnits.SetOption(p, data, option & ~UnitOption.OptionDragon);
                return ApiResult<ClassMount>.Success(ClassMount.DragonOff);
            }
            var falcon = (option & UnitOption.OptionFalcon) != 0;
            if (Third("RANGER") && Lv("RA_WUGRIDER") > 0
                && (!falcon || Lv("WH_HAWK_M") > 0 || data.Battle.Get("warg_can_falcon", 0) != 0))
            {
                if ((option & UnitOption.OptionWugRider) == 0)
                {
                    Say(ClassMount.WargOn);
                    ScriptUnits.SetOption(p, data, option | UnitOption.OptionWugRider);
                    return ApiResult<ClassMount>.Success(ClassMount.WargOn);
                }
                Say(ClassMount.WargOff);
                ScriptUnits.SetOption(p, data, option & ~UnitOption.OptionWugRider);
                return ApiResult<ClassMount>.Success(ClassMount.WargOff);
            }
            if (Third("MECHANIC"))
            {
                if ((option & UnitOption.OptionMadogear) == 0)
                {
                    var type = variant is MadoRobot or MadoSuit ? variant : MadoRobot;
                    Say(ClassMount.MadogearOn);
                    ScriptUnits.SetMadogear(p, data, true, type);
                    return ApiResult<ClassMount>.Success(ClassMount.MadogearOn);
                }
                Say(ClassMount.MadogearOff);
                ScriptUnits.SetMadogear(p, data, false, 0);
                return ApiResult<ClassMount>.Success(ClassMount.MadogearOff);
            }
            if ((option & UnitOption.OptionRiding) == 0) // if actually no peco
            {
                if (Lv("KN_RIDING") <= 0) return new ApiResult<ClassMount>(ResultCode.Unavailable, ClassMount.NoRidingSkill);
                ScriptUnits.SetOption(p, data, option | UnitOption.OptionRiding);
                return ApiResult<ClassMount>.Success(ClassMount.PecoOn);
            }
            ScriptUnits.SetOption(p, data, option & ~UnitOption.OptionRiding);
            return ApiResult<ClassMount>.Success(ClassMount.PecoOff);
        });
    }

    public ApiResult<bool> ToggleCashMount(CallContext ctx, Func<bool, string?>? notice = null)
    {
        if (Denied(ctx, "Skill.ToggleCashMount")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var allRiding = _world.Data.StatusChanges.IdOf("SC_ALL_RIDING");
        if (allRiding < 0) return ResultCode.Unavailable;
        return OnMapSync(p, () =>
        {
            if (!p.OnMap || p.Map is not { } map) return new ApiResult<bool>(ResultCode.Unavailable, false);
            if (!p.Sc.Has(allRiding))
            {
                SubjectNotice(p, notice?.Invoke(true)); // msg 1362, 1363 before sc_start (atcommand.cpp:10132-10135)
                StatusChange.Start(map, null, p, allRiding, 10000, 1, StatusChange.Infinite); // sc_start(.., 10000, 1, INFINITE_TICK)
                return ApiResult<bool>.Success(true);
            }
            SubjectNotice(p, notice?.Invoke(false)); // msg 1362, 1364 before status_change_end (atcommand.cpp:10132, 10137-10138)
            StatusChange.End(map, p, allRiding);
            return ApiResult<bool>.Success(false);
        });
    }

    // Ported from rathena src/map/script.cpp:22869-22896 (BUILDIN_FUNC(setmounting)) (commit 1c33058), GPL-3.0
    public ApiResult<bool> SetMounting(CallContext ctx)
    {
        if (Denied(ctx, "Skill.SetMounting")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var data = _world.Data;
        var allRiding = data.StatusChanges.IdOf("SC_ALL_RIDING");
        if (allRiding < 0) return ResultCode.Unavailable;
        return OnMapSync(p, () =>
        {
            if (!p.OnMap || p.Map is not { } map) return new ApiResult<bool>(ResultCode.Unavailable, false);
            if ((p.Character.Option & (UnitOption.OptionWugRider | UnitOption.OptionRiding | UnitOption.OptionDragon | UnitOption.OptionMadogear)) != 0)
            {
                p.Send(new ZcMsg { MsgId = MsiFailedRidingOverlapped }); // can't mount with one of these
                return ApiResult<bool>.Success(false);
            }
            // SC_HIDING, SC__INVISIBILITY, SC__SHADOWFORM, SC_SUHIDE already disable item usage
            if (MountBlockers.Any(n => data.StatusChanges.IdOf(n) is var sc and >= 0 && p.Sc.Has(sc))) return ApiResult<bool>.Success(false);
            if (p.Sc.Has(allRiding)) StatusChange.End(map, p, allRiding); // release mount
            else StatusChange.Start(map, null, p, allRiding, 10000, 1, StatusChange.Infinite); // mount
            return ApiResult<bool>.Success(true); // in both cases, return 1
        });
    }

    private const ushort MsiFailedRidingOverlapped = 1931; // MSI_FAIELD_RIDING_OVERLAPPED (clif.hpp:625)
    private static readonly string[] MountBlockers =
        ["SC_CLOAKING", "SC_CHASEWALK", "SC_CLOAKINGEXCEED", "SC_CAMOUFLAGE", "SC_STEALTHFIELD", "SC__FEINTBOMB"];

    public ApiResult<bool> HealAp(CallContext ctx, int ap)
    {
        if (Denied(ctx, "Skill.HealAp")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (ap == int.MinValue) ap++; // overflow check
        return OnMapSync(p, () =>
        {
            if (ap == 0) return ApiResult<bool>.Success(ApPort.Heal(p, p.Character.MaxAp) > 0); // status_percent_heal(sd, 0, 0, 100)
            if (ap > 0) return ApiResult<bool>.Success(ApPort.Heal(p, ap) > 0);
            ApPort.Zap(p, -ap); // status_damage(nullptr, sd, 0, 0, -ap, ...)
            return ApiResult<bool>.Success(true);
        });
    }

    public ApiResult SetSpiritBalls(CallContext ctx, int number)
    {
        if (Denied(ctx, "Skill.SetSpiritBalls")) return ResultCode.NotPermitted;
        if (number is < 0 or > SpiritBalls.Max) return ResultCode.InvalidArgument; // msg 1028
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (!p.OnMap || p.Map is not { } map) return ResultCode.Unavailable;
            if (p.SkillState.SpiritBall > 0) SpiritBalls.Del(map, p, p.SkillState.SpiritBall, silent: true); // pc_delspiritball(sd, n, 1)
            p.SkillState.SpiritBall = number; // no timers: the spheres stay, like rathena's @spiritball
            SpiritBalls.Send(map, p); // clif_spiritball(sd)
            return ApiResult.Success;
        });
    }

    public ApiResult SetSoulBalls(CallContext ctx, int number)
    {
        if (Denied(ctx, "Skill.SetSoulBalls")) return ResultCode.NotPermitted;
        if (number is < 0 or > SoulBalls.Max) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (!p.OnMap || p.Map is not { } map) return ResultCode.Unavailable;
            if (p.SkillState.SoulBall > 0) SoulBalls.Del(map, p, p.SkillState.SoulBall, silent: true); // pc_delsoulball(sd, n, true)
            SoulBalls.Add(map, p, number); // pc_addsoulball (Skills/SoulReaperSkills.cs)
            return ApiResult.Success;
        });
    }

    public ApiResult<bool> IsGroundSkill(CallContext ctx, int skillId)
    {
        if (Denied(ctx, "Skill.IsGroundSkill")) return ResultCode.NotPermitted;
        if (_world.Data.Skills.Get(skillId) is not { } s) return ResultCode.NotFound;
        return ApiResult<bool>.Success((s.Inf & 0x02) != 0); // INF_GROUND_SKILL (skill.hpp e_skill_inf)
    }

    public ApiResult<IReadOnlyList<SkillEntry>> GetSkills(CallContext ctx)
    {
        if (Denied(ctx, "Skill.GetSkills")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            var data = _world.Data;
            if (!p.SkillState.Calculated) SkillTree.Calc(p, data);
            IReadOnlyList<SkillEntry> list = p.SkillState.Tree.Order()
                .Where(id => data.Skills.Get(id) is not null)
                .Select(id => new SkillEntry(id, data.Skills.Get(id)!.Name, p.Skills.GetValueOrDefault(id),
                    data.SkillTree.MaxLevel(id, p.Character.Class, data.Skills)))
                .ToList();
            return ApiResult<IReadOnlyList<SkillEntry>>.Success(list);
        });
    }

    public ApiResult JobChange(CallContext ctx, int job, int upper = -1)
    {
        if (Denied(ctx, "Skill.JobChange")) return ResultCode.NotPermitted;
        if (upper is < -1 or > 2 || _world.Data.Jobs.Get(job) is null) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
            SkillTree.JobChange(p.OnMap ? p.Map : null, p, _world.Data, job, upper) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult SetSkill(CallContext ctx, int skillId, int level)
    {
        if (Denied(ctx, "Skill.SetSkill")) return ResultCode.NotPermitted;
        if (_world.Data.Skills.Get(skillId) is not { } s || level < 0 || level > s.MaxLevel) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            // pc_skill(sd, id, lv, ADDSKILL_PERMANENT): set the level, recalc the tree and status; level 0 removes the
            // skill (clif_deleteskill), else the list is sent again
            if (level == 0) { p.Skills.Remove(skillId); p.SkillState.Tree.Remove(skillId); }
            else { p.Skills[skillId] = level; p.SkillState.Tree.Add(skillId); } // status.skill[idx].id (pc.cpp:5453-5462)
            SkillTree.Calc(p, _world.Data);
            StatusNotify.Recalc(p, _world.Data);
            if (level == 0) SkillTree.Delete(p, _world.Data, skillId);
            else SkillTree.SendList(p, _world.Data);
            return ApiResult.Success;
        });
    }

    public ApiResult AddTemporarySkill(CallContext ctx, int skillId, int level, bool addLevel)
    {
        if (Denied(ctx, "Skill.AddTemporarySkill")) return ResultCode.NotPermitted;
        if (_world.Data.Skills.Get(skillId) is null || level < 1) return ResultCode.InvalidArgument;
        if ((ctx.Subject == 0 ? null : StatusCalcPort.Calculating(ctx.Subject)) is not { } p) return ResultCode.Unavailable;
        SkillTree.AddItemSkill(p, skillId, level, addLevel); // on the map queue already: status_calc_pc runs there
        return ApiResult.Success;
    }

    public ApiResult<bool> StartStatus(CallContext ctx, int type, int durationMs, int val1, int val2 = 0, int val3 = 0, int val4 = 0,
        int rate = 10000, int flag = 0)
    {
        if (Denied(ctx, "Skill.StartStatus")) return ResultCode.NotPermitted;
        if (_world.Data.StatusChanges.Get(type) is not { } scdb) return ResultCode.InvalidArgument;
        // An equipment script run by status_calc_pc: starting a status there would recalculate inside the calculation
        if (ctx.Subject != 0 && StatusCalcPort.Calculating(ctx.Subject) is not null) return ResultCode.Unavailable;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (!p.OnMap || p.Map is not { } map) return ApiResult<bool>.Success(false);
            long tick = durationMs;
            // buildin_sc_start: no duration given, take it from the status's skill
            if (tick == 0 && val1 > 0 && scdb.Skill > 0) tick = UnitSkill.Time(map, scdb.Skill, val1);
            var ok = StatusChange.Start(map, p, p, type, Math.Min(rate, 10000), val1, val2, val3, val4, tick, (ScStart)flag);
            return ApiResult<bool>.Success(ok);
        });
    }

    public ApiResult<bool> EndStatus(CallContext ctx, int type)
    {
        if (Denied(ctx, "Skill.EndStatus")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
            p.OnMap && p.Map is { } map ? ApiResult<bool>.Success(StatusChange.End(map, p, type)) : ApiResult<bool>.Success(false));
    }

    public ApiResult<int> AddSkillPoints(CallContext ctx, int points)
    {
        if (Denied(ctx, "Skill.AddSkillPoints")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
            SkillTree.AddSkillPoints(p, points) ? ApiResult<int>.Success(p.Character.SkillPoint) : new ApiResult<int>(ResultCode.Unavailable, p.Character.SkillPoint));
    }

    public ApiResult AllSkills(CallContext ctx)
    {
        if (Denied(ctx, "Skill.AllSkills")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => { SkillTree.AllSkillUp(p, _world.Data); return ApiResult.Success; });
    }

    public ApiResult<int> ResetSkills(CallContext ctx)
    {
        if (Denied(ctx, "Skill.ResetSkills")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => ApiResult<int>.Success(SkillTree.ResetSkill(p.OnMap ? p.Map : null, p, _world.Data)));
    }

    public ApiResult<IReadOnlyList<StatusEntry>> GetStatuses(CallContext ctx)
    {
        if (Denied(ctx, "Skill.GetStatuses")) return ResultCode.NotPermitted;
        static ApiResult<IReadOnlyList<StatusEntry>> List(Player p)
        {
            var now = p.Map?.Now ?? 0;
            IReadOnlyList<StatusEntry> list = p.Sc.All
                .Select(e => new StatusEntry(e.Type, e.Val1, e.Val2, e.Val3, e.Val4, e.EndTick == long.MaxValue ? -1 : Math.Max(0, e.EndTick - now)))
                .ToList();
            return ApiResult<IReadOnlyList<StatusEntry>>.Success(list);
        }
        // getstatus in the script of a status or an item, run by the calculation on this thread: the player may be between
        // two maps then, so nothing is asked of a map
        if (ctx.Subject != 0 && StatusCalcPort.Calculating(ctx.Subject) is { } calculating) return List(calculating);
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => List(p));
    }

    public ApiResult ItemSkill(CallContext ctx, string skill, int level, bool keepRequirement = false)
    {
        if (Denied(ctx, "Skill.ItemSkill")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // skill_name2id, or a number that skill_get_index knows (buildin_itemskill)
        var id = int.TryParse(skill, out var n) ? n : _world.Data.Skills.IdOf(skill);
        if (_world.Data.Skills.Get(id) is null) return ResultCode.NotFound;
        return OnMapSync(p, () => p.Map is { } map
            ? Skills.SkillItems.Start(map, p, id, level, keepRequirement) ? ApiResult.Success : ResultCode.NotFound
            : ResultCode.Unavailable);
    }
}
