namespace RoServer.GameApi;

/// <summary>
/// A monster's mob_db entry as rathena getmonsterinfo reads it (struct s_mob_db): Name is jname, AtkMin / AtkMax are
/// status.rhw.atk / atk2 (atk2 stays 0 for Renewal mobs, Attack2 is magic attack there), SkillRange / ChaseRange are
/// range2 / range3, Element / ElementLevel are status.def_ele / ele_lv and Mode is status.mode with the class bits.
/// </summary>
public sealed record MonsterTemplate(int Id, string Name, int Level, int MaxHp, int MaxSp, long BaseExp, long JobExp,
    int AtkMin, int AtkMax, int Def, int Mdef, int Res, int Mres, int Str, int Agi, int Vit, int Int, int Dex, int Luk,
    int Speed, int AttackRange, int SkillRange, int ChaseRange, int Size, int Race, int Element, int ElementLevel,
    int Mode, long MvpExp);
