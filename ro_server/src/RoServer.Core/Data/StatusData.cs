// struct status_data plus the map_session_data fields battle needs (rathena src/map/status.hpp, pc.hpp; commit 1c33058,
// GPL-3.0). Status/StatusCalcPort.cs fills it the way status_calc_pc_sub does (see the notes there). Moved out of
// StatusCalcPort.cs (Wave 4) so Data, whose MobData.Status is a StatusData, does not depend on Status.
namespace RoServer.Core.Data;

public sealed class WeaponStatus
{
    public int Atk, Atk2, Matk, Range, WeaponLevel;
    /// <summary>weapon_atk.ele (e_element); neutral unless a script bonus or a forged weapon sets it.</summary>
    public int Ele;
    /// <summary>weapon_data.overrefine (refine.yml RandomBonus / 100) and star (forged weapons).</summary>
    public int Overrefine, Star;
    /// <summary>weapon_data.atkmods[SZ_SMALL, SZ_MEDIUM, SZ_BIG] from size_fix.yml.</summary>
    public int[] AtkMods = [100, 100, 100];
    /// <summary>True when sd->equip_index[EQI_HAND_*] holds an item (weapon or shield).</summary>
    public bool Equipped;
}

/// <summary>struct status_data plus the map_session_data fields battle needs.</summary>
public sealed class StatusData
{
    public int Str, Agi, Vit, Int, Dex, Luk;
    public int Batk, Watk, Watk2, Eatk;
    public WeaponStatus Rhw = new(), Lhw = new();
    public int MatkMin, MatkMax;
    public int Def, Def2, Mdef, Mdef2;
    public int Hit, Flee, Flee2, Cri;
    public int Amotion, Adelay, Dmotion;
    public int MaxHp, MaxSp;
    public int Speed = 150;
    public int Size = 1; // SZ_MEDIUM
    /// <summary>e_race (RC_PLAYER_HUMAN 10 for players), def_ele (e_element) and ele_lv.</summary>
    public int Race, DefEle, EleLv = 1;
    /// <summary>sd->bonus.arrow_atk: ATK of the equipped ammo; AmmoIsCannonball for battle_calc_equip_attack.</summary>
    public int ArrowAtk;
    public bool AmmoIsCannonball;
    public int Patk, Smatk, Res, Mres, Hplus, Crate;
    /// <summary>status_data.max_ap (status.cpp:4373-4379); the current AP lives in CharacterRow.Ap.</summary>
    public int MaxAp;
    /// <summary>The trait stats POW, STA, WIS, SPL, CON, CRT (status_data pow .. crt).</summary>
    public int Pow, Sta, Wis, Spl, Con, Crt;
    public int Weight, MaxWeight;
    /// <summary>sd->status.weapon, weapontype1/2 (W_*).</summary>
    public int Weapon, WeaponType1, WeaponType2;
    public bool HasShield;
    /// <summary>status_base_matk_min: the left MATK number in the status window.</summary>
    public int BaseMatkMin;
    /// <summary>The map_session_data bonus fields filled by item scripts (BonusPort).</summary>
    public BonusState Bonus = new();

    // clientside display (pc.hpp:1239-1253, RENEWAL)
    public int LeftAtk => Batk;
    public int RightAtk => Watk + Watk2 + Eatk;
    public int LeftMatk => BaseMatkMin;
    public int RightMatk => Rhw.Matk + Lhw.Matk + Bonus.Ematk;
}
