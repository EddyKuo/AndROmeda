// A plugin's skill hook (IPluginContext.HookSkill, code review §5 Wave 3) as the SkillImpl that SkillHooks puts in front
// of the built-in class (Core/Skills/SkillHooks.cs). The three effect entry points (skill_castend_nodamage_id,
// skill_castend_damage_id, skill_castend_pos2) run the plugin's Before, then the built-in effect unless Before took it,
// then After. Every other SkillImpl member answers what the built-in class answers, so the checks, cast times, damage
// and consumption of the skill stay as they are. A skill without a built-in class gets the base SkillImpl's answers
// (no-ops), and ContentSetup.CheckSkillHook refuses the trap target skills whose class the core asks for
// (Skills/UnitSkill.cs:1119). Written for ro_server.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Skills;

public sealed class PluginSkillImpl(int skillId, SkillImpl? builtIn, SkillHook hook) : SkillImpl(skillId)
{
    private static readonly Caller PluginCaller = new(CallerKind.Content);

    /// <summary>The class the hook wraps (null: the skill has no built-in class).</summary>
    public SkillImpl? BuiltIn { get; } = builtIn;

    private SkillCast Cast(MapInstance map, Unit src, int targetId, int x, int y, int lv, int flag)
    {
        var charId = src is Player p ? p.CharId : 0;
        return new SkillCast(SkillId, lv, src.Id, charId, targetId, x, y, map.Name, flag, new CallContext(PluginCaller, charId));
    }

    private void Around(SkillCast cast, Action builtIn)
    {
        if (hook.Before?.Invoke(cast) != true) builtIn();
        hook.After?.Invoke(cast);
    }

    public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
        Around(Cast(map, src, target.Id, target.X, target.Y, lv, flag), () => BuiltIn?.CastEndNoDamageId(map, src, target, lv, tick, flag));

    public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
        Around(Cast(map, src, target.Id, target.X, target.Y, lv, flag), () => BuiltIn?.CastEndDamageId(map, src, target, lv, tick, flag));

    public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
        Around(Cast(map, src, 0, x, y, lv, flag), () => BuiltIn?.CastEndPos2(map, src, x, y, lv, tick, flag));

    // ---------------------------------------------------------------- everything else: the built-in class's answer

    public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
        BuiltIn?.CalculateSkillRatio(src, target, lv, ref ratio, mflag);

    public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
        BuiltIn?.ModifyHitRate(src, target, lv, ref hitRate);

    public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
        BuiltIn?.ApplyAdditionalEffects(map, src, target, lv, tick, attackType, dmgLv);

    public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => BuiltIn?.ModifyDamageData(d, src, target, lv);

    public override void ApplyCounterAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, ref int attackType) =>
        BuiltIn?.ApplyCounterAdditionalEffects(map, src, target, lv, tick, ref attackType);

    public override bool CheckCastBegin(MapInstance map, Player p, int lv) => BuiltIn?.CheckCastBegin(map, p, lv) ?? true;

    public override SkillFail? CheckTarget(Unit src, Unit target) => BuiltIn?.CheckTarget(src, target);

    public override bool CheckCastEnd(MapInstance map, Player p, int lv) => BuiltIn?.CheckCastEnd(map, p, lv) ?? true;

    public override bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv) => BuiltIn?.CheckCastEndPos(map, p, x, y, lv) ?? true;

    public override bool CheckUseTarget(MapInstance map, Unit src, Unit target, int lv) => BuiltIn?.CheckUseTarget(map, src, target, lv) ?? true;

    public override void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime) =>
        BuiltIn?.BeforeCast(map, src, target, lv, ref casttime);

    public override bool NoConsumeRequirement => BuiltIn?.NoConsumeRequirement ?? false;

    public override bool SkipConsume(Unit src) => BuiltIn?.SkipConsume(src) ?? NoConsumeRequirement;

    public override bool UnknownInRathena => BuiltIn?.UnknownInRathena ?? false;

    public override bool AmmoAtGroupDelete => BuiltIn?.AmmoAtGroupDelete ?? false;
}
