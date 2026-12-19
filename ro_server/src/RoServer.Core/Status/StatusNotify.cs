// Recalculate a player and tell the client what changed. Ported from rathena
// src/map/status.cpp status_calc_bl_ (6565-6690, the BL_PC compare block) and
// the weight check in status_calc_pc_sub (3661-3670), with the values of
// clif_updatestatus (src/map/clif.cpp:3660-3850). Commit 1c33058, GPL-3.0.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

public static class StatusNotify
{
    /// <summary>status_calc_pc(sd, SCO_NONE): recompute, clamp HP/SP, send what changed.</summary>
    /// <param name="first">
    /// The first calculation after login (intif_parse_StorageReceived TABLE_INVENTORY: status_calc_pc(SCO_FIRST|SCO_FORCE),
    /// intif.cpp:3505): b_status is what pc_setnewpc left, all zero but the walk speed (pc.cpp:1455-1456), so HP
    /// and SP count as changed from 0. p.Status must still be the new player's default (StatusData, speed 150).
    /// </param>
    /// <param name="regen">status_calc_bl_main runs status_calc_regen_rate (SCB_REGEN, status.cpp:6513-6514): every
    /// status_calc_pc, and a status change whose CalcFlags have Regen or All (StatusChange.Recalc).</param>
    public static StatusData Recalc(Player p, GameData data, bool first = false, bool regen = true)
    {
        var b = p.Status;
        var bHp = first ? 0 : p.Character.Hp;
        var bSp = first ? 0 : p.Character.Sp;
        var bItemSkills = p.SkillState.ItemSkills.ToDictionary();
        // b_skill, then pc_calc_skilltree at the start of status_calc_pc (status.cpp:3767-3769): the equipment's skills are
        // gone while the tree is built (their SKILL_FLAG_TEMPORARY entries are cleared, pc.cpp:2614-2640), so they do
        // not meet another skill's requirement; the equipment scripts below give them again
        // A player whose tree was never built (pc_calc_skilltree at LoadEnd for a login here, EnterSequence.LoadEnd; rathena
        // builds it at pc_authok, pc.cpp:1980) keeps trusting its saved levels until then, as SkillTree.Check does.
        var bTree = p.SkillState.Tree.ToHashSet();
        if (p.SkillState.Calculated)
        {
            p.SkillState.ItemSkills.Clear();
            Skills.SkillTree.Calc(p, data);
        }
        var s = p.Status = data.Status.Calc(p);
        SkillsChanged(p, data, bTree, bItemSkills);
        var c = p.Character;
        c.MaxHp = s.MaxHp;
        c.MaxSp = s.MaxSp;
        if (c.Hp > s.MaxHp) c.Hp = s.MaxHp;
        if (c.Sp > s.MaxSp) c.Sp = s.MaxSp;
        var bAp = first ? 0 : c.Ap;
        c.MaxAp = s.MaxAp; // status.cpp:6494-6505: AP above the new max is cut
        if (c.Ap > s.MaxAp) c.Ap = s.MaxAp;

        // bIntravision: clif_status_load(EFST_CLAIRVOYANCE) off at the start of a calculation, on again by the bonus
        // (status.cpp:3804-3805, pc.cpp:4186-4190)
        if ((b.Bonus.Intravision || s.Bonus.Intravision) && p.Map is { } imap && data.Skills.Constants.TryGet("EFST_CLAIRVOYANCE", out var efst))
        {
            if (b.Bonus.Intravision) StatusChange.Icon(imap, p, (int)efst, false, 0, 0, 0, 0);
            if (s.Bonus.Intravision) StatusChange.Icon(imap, p, (int)efst, true, 0, 0, 0, 0);
        }
        // status_calc_weight (status.cpp:3692-3697): a new max weight is sent, then pc_updateweightstatus with sd->weight,
        // which status_calc_pc does not recount (CALCWT_MAXBONUS only): the weight from before this calculation
        if (b.MaxWeight != s.MaxWeight)
        {
            Par(p, Sp.MaxWeight, s.MaxWeight);
            WeightStatus.Update(p, data, b.Weight);
        }
        // the end of status_calc_pc_ (status.cpp:4985-4989): SC_SPRITEMABLE / SC_SOULATTACK of the learned skills start
        // before status_calc_bl_ compares and sends the changed values (live batch 49: the icons come first). Their
        // start calculates again (StatusChange.Recalc), which finds nothing changed; that newer status is compared.
        if (p.Map is { } pmap && p.OnMap && Skills.SummonerSkills.PassiveStatuses(pmap, p)) s = p.Status;
        // status_calc_bl_main after status_calc_pc_ (which ran status_calc_weight): the regen rates, SC_TENSIONRELAX
        // against the overweight flag
        if (regen) NaturalHeal.CalcRegenRate(p, data.StatusChanges);
        if (b.Str != s.Str) Couple(p, Sp.Str, c.Str, s.Str);
        if (b.Agi != s.Agi) Couple(p, Sp.Agi, c.Agi, s.Agi);
        if (b.Vit != s.Vit) Couple(p, Sp.Vit, c.Vit, s.Vit);
        if (b.Int != s.Int) Couple(p, Sp.Int, c.Int, s.Int);
        if (b.Dex != s.Dex) Couple(p, Sp.Dex, c.Dex, s.Dex);
        if (b.Luk != s.Luk) Couple(p, Sp.Luk, c.Luk, s.Luk);
        if (b.Hit != s.Hit) Par(p, Sp.Hit, s.Hit);
        if (b.Flee != s.Flee) Par(p, Sp.Flee1, s.Flee);
        if (b.Amotion != s.Amotion) Par(p, Sp.Aspd, s.Amotion);
        if (b.Speed != s.Speed) Par(p, Sp.Speed, s.Speed);
        if (b.Batk != s.Batk) Par(p, Sp.Atk1, s.LeftAtk);
        if (b.Def != s.Def) { Par(p, Sp.Def1, s.Def2); Par(p, Sp.Def2, s.Def); }
        if (b.Watk != s.Watk || b.Watk2 != s.Watk2 || b.Eatk != s.Eatk) Par(p, Sp.Atk2, s.RightAtk);
        if (b.Def2 != s.Def2) { Par(p, Sp.Def2, s.Def); Par(p, Sp.Def1, s.Def2); }
        if (b.Flee2 != s.Flee2) Par(p, Sp.Flee2, s.Flee2 / 10);
        if (b.Cri != s.Cri) Par(p, Sp.Critical, s.Cri / 10);
        if (b.MatkMax != s.MatkMax || b.MatkMin != s.MatkMin) { Par(p, Sp.Matk2, s.LeftMatk); Par(p, Sp.Matk1, s.RightMatk); }
        if (b.Mdef != s.Mdef) { Par(p, Sp.Mdef1, s.Mdef2); Par(p, Sp.Mdef2, Math.Max(s.Mdef, 0)); }
        if (b.Mdef2 != s.Mdef2) { Par(p, Sp.Mdef2, Math.Max(s.Mdef, 0)); Par(p, Sp.Mdef1, s.Mdef2); }
        if (b.Rhw.Range != s.Rhw.Range) p.Send(new ZcAttackRange { CurrentAttRange = (short)s.Rhw.Range });
        if (b.MaxHp != s.MaxHp) Par(p, Sp.MaxHp, s.MaxHp);
        if (b.MaxSp != s.MaxSp) Par(p, Sp.MaxSp, s.MaxSp);
        if (bHp != c.Hp) Par(p, Sp.Hp, c.Hp);
        if (bSp != c.Sp) Par(p, Sp.Sp_, c.Sp);
        // status.cpp:6663-6688 (RENEWAL): the trait stats, then P.ATK .. C.RATE. POW..CRT, H.PLUS and C.RATE were missing
        // until live batch 27 (rathena sent POW +1 after "@jobchange 4252").
        if (b.Pow != s.Pow) Couple(p, 219, c.Pow, s.Pow);
        if (b.Sta != s.Sta) Couple(p, 220, c.Sta, s.Sta);
        if (b.Wis != s.Wis) Couple(p, 221, c.Wis, s.Wis);
        if (b.Spl != s.Spl) Couple(p, 222, c.Spl, s.Spl);
        if (b.Con != s.Con) Couple(p, 223, c.Con, s.Con);
        if (b.Crt != s.Crt) Couple(p, 224, c.Crt, s.Crt);
        if (b.Patk != s.Patk) Par(p, 225, s.Patk);
        if (b.Smatk != s.Smatk) Par(p, 226, s.Smatk);
        if (b.Res != s.Res) Par(p, 227, s.Res);
        if (b.Mres != s.Mres) Par(p, 228, s.Mres);
        if (b.Hplus != s.Hplus) Par(p, 229, s.Hplus);
        if (b.Crate != s.Crate) Par(p, 230, s.Crate);
        if (b.MaxAp != s.MaxAp) Par(p, ApPort.SpMaxAp, s.MaxAp); // status.cpp:6688-6691
        if (bAp != c.Ap) Par(p, ApPort.SpAp, c.Ap);
        return s;
    }

    /// <summary>
    /// The end of status_calc_pc (status.cpp:4968-4983): when the tree or the equipment's skills changed, each skill that
    /// went away is deleted (clif_deleteskill with skip_infoblock, PACKETVER_MAIN_NUM >= 20190807) and the whole list is
    /// sent again. A player not in its map's blocks yet (sd->prev == nullptr: the login's first calculation, a warp)
    /// gets no tree refresh; LoadEnd sends the list. The equipment part was compared before the tree part was added
    /// (view49) and keeps doing so off the map.
    /// </summary>
    private static void SkillsChanged(Player p, GameData data, HashSet<int> bTree, Dictionary<int, int> bItems)
    {
        var st = p.SkillState;
        var now = st.ItemSkills;
        var itemsChanged = bItems.Count != now.Count || !bItems.All(kv => now.TryGetValue(kv.Key, out var lv) && lv == kv.Value);
        var treeChanged = p.OnMap && !bTree.SetEquals(st.Tree);
        if (!itemsChanged && !treeChanged) return;
        IEnumerable<int> gone = bItems.Keys;
        if (treeChanged) gone = gone.Union(bTree).Order();
        foreach (var id in gone)
            if (!now.ContainsKey(id) && !st.Tree.Contains(id) && Skills.SkillTree.Check(p, id) == 0)
                Skills.SkillTree.Delete(p, data, id, skipInfoblock: true);
        Skills.SkillTree.SendList(p, data);
    }

    private static void Par(Player p, ushort id, int v) => EnterSequence.Par(p, id, v);
    private static void Couple(Player p, ushort id, int b, int total) =>
        p.Send(new ZcCouplestatus { StatusType = id, DefaultStatus = b, PlusStatus = total - b });
}
