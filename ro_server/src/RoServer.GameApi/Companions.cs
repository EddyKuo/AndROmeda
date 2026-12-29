// Operation groups for homunculi and mercenaries (PRD §5.4 Homunculus, Mercenary; §7 M5). Interfaces and
// values only; RoServer.Core implements them (Core/Units/HomunculusPort.cs, MercenaryPort.cs). Operations act on
// ctx.Subject's homunculus or mercenary.
namespace RoServer.GameApi;

/// <summary>rathena e_hom_state: Active on the map (or dead), Rest after vaporize (AM_REST), Morph for a mutation.</summary>
public enum HomunculusState { Active, Rest, Morph }

/// <summary>
/// A homunculus as the client's window shows it. Intimacy is 0..100000 (the window shows /100), Hunger 0..100.
/// Position is null while it is not on a map (vaporized, dead, or the owner is between maps).
/// </summary>
public sealed record HomunculusInfo(int UnitId, int HomunId, int Class, string Name, int Level, long Exp, long ExpNext,
    int Intimacy, int Hunger, int Hp, int MaxHp, int Sp, int MaxSp, HomunculusState State, bool Alive, bool Renamed,
    MapPosition? Position);

/// <summary>A mercenary under contract; LifetimeMs is what is left on the contract.</summary>
public sealed record MercenaryInfo(int UnitId, int MercId, int Class, string Name, int Level, int Hp, int MaxHp, int Sp,
    int MaxSp, int KillCount, long LifetimeMs, int Faith, int Calls, MapPosition? Position);

/// <summary>Homunculi (rathena @makehomun, @homlevel, @homevolution, @homfriendly, @homhungry, homevolution, AM_CALLHOMUN).</summary>
public interface IHomunculusApi
{
    /// <summary>The homunculus of an online character; NotFound when offline or without one.</summary>
    ApiResult<HomunculusInfo> Get(CallContext ctx, int charId);
    /// <summary>
    /// hom_create_request: a new level 1 homunculus of this class (6001..6052). InvalidArgument for a class outside
    /// HM_CLASS_BASE..HM_CLASS_MAX, NotFound for a class without a database entry, Unavailable when the subject has one.
    /// </summary>
    ApiResult<HomunculusInfo> Create(CallContext ctx, int classId);
    /// <summary>hom_call (AM_CALLHOMUN): creates a random base homunculus, or calls back a vaporized one. Unavailable otherwise.</summary>
    ApiResult<HomunculusInfo> Call(CallContext ctx);
    /// <summary>hom_vaporize(HOM_ST_REST) (AM_REST): needs 80 % HP. NotFound without an active homunculus, Unavailable below 80 %.</summary>
    ApiResult Vaporize(CallContext ctx);
    /// <summary>hom_ressurect (AM_RESURRECTHOMUN) next to the subject with hpPercent (1..100). Unavailable when it is not dead.</summary>
    ApiResult Resurrect(CallContext ctx, int hpPercent);
    /// <summary>@homlevel: gives the exp of up to levels levels (hom_levelup each). Value = levels gained.</summary>
    ApiResult<int> LevelUp(CallContext ctx, int levels);
    /// <summary>
    /// hom_evolution. checkIntimacy is the script command (homevolution): it needs homunculus_evo_intimacy_need,
    /// else the homunculus sweats. Unavailable when it cannot evolve.
    /// </summary>
    ApiResult Evolve(CallContext ctx, bool checkIntimacy);
    /// <summary>hom_gainexp (exp &gt;= 0).</summary>
    ApiResult GainExp(CallContext ctx, long exp);
    /// <summary>@homfriendly: intimacy = value (0..1000) * 100.</summary>
    ApiResult SetIntimacy(CallContext ctx, int value);
    /// <summary>addhomintimacy: adds delta to the intimacy (0..100000, negative takes away). NotFound without a homunculus.</summary>
    ApiResult AddIntimacy(CallContext ctx, int delta);
    /// <summary>@homhungry: hunger = value (0..100).</summary>
    ApiResult SetHunger(CallContext ctx, int value);
}

/// <summary>Mercenaries (rathena mercenary_create, mercenary_delete, CZ_MER_COMMAND).</summary>
public interface IMercenaryApi
{
    /// <summary>The mercenary of an online character; NotFound when offline or without one.</summary>
    ApiResult<MercenaryInfo> Get(CallContext ctx, int charId);
    /// <summary>
    /// mercenary_create: a contract of lifetimeMs with mercenary classId. NotFound for an unknown class, Unavailable when
    /// the subject already has a mercenary, InvalidArgument for lifetimeMs &lt;= 0.
    /// </summary>
    ApiResult<MercenaryInfo> Create(CallContext ctx, int classId, int lifetimeMs);
    /// <summary>
    /// mercenary_delete with reply 0 (contract over, +1 faith), 1 (killed, -1 faith), 2 (dismissed) or 3 (ran away).
    /// NotFound without a mercenary.
    /// </summary>
    ApiResult Dismiss(CallContext ctx, int reply);
    /// <summary>mercenary_heal: status_heal of the subject's mercenary. NotFound without one.</summary>
    ApiResult Heal(CallContext ctx, int hp, int sp);
}
