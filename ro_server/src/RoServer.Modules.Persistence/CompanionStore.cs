// The homunculus, skill_homunculus, mercenary and mercenary_owner tables (db/migrations/0004_homunculus_mercenary.sql),
// skillcooldown_mercenary (db/migrations/0019_skillcooldown_mercenary.sql)
// and the elemental table (db/migrations/0018_elemental.sql; src/char/int_elemental.cpp mapif_elemental_save /
// mapif_elemental_load / mapif_elemental_delete, map/unit.cpp unit_free BL_ELEM 4188-4204):
// rathena's inter-server calls over PostgreSQL (upstream/rathena/src/char/int_homun.cpp mapif_homunculus_save /
// mapif_homunculus_load / mapif_homunculus_delete, src/char/int_mercenary.cpp mercenary_owner_tosql /
// mercenary_owner_fromsql / mapif_mercenary_save / mapif_mercenary_load / mapif_mercenary_delete, commit 1c33058).
// A character has at most one homunculus and one mercenary, so the rows are found by char_id: a save updates the
// row of the character or inserts one, and a character without one has its rows deleted (unit_free with no
// intimacy left / mercenary_delete). The contract time is saved as what is left on it; offline time does not count.
// Written for ro_server.
using Dapper;
using Npgsql;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Modules.Persistence;

/// <summary>What a save writes for the homunculus and mercenary, copied on the map queue.</summary>
public sealed class CompanionSnapshot
{
    public int CharId { get; private init; }
    public bool Loaded { get; private init; }
    public Homunculus? Homun { get; private init; }
    public Mercenary? Merc { get; private init; }
    public MercenaryOwner Owner { get; private init; } = new();
    public ElementalPort.SaveData? Elem { get; private set; }
    private Homunculus? _liveHomun;
    private Elemental? _liveElem;
    private Mercenary? _liveMerc;

    /// <summary>Call on the player's map queue.</summary>
    public static CompanionSnapshot Capture(Player p, long now) => new()
    {
        CharId = p.CharId,
        Loaded = p.CompanionsLoaded,
        Homun = p.Homun?.CloneForSave(),
        Merc = p.Merc?.CloneForSave(now),
        Owner = p.MercOwner.Clone(),
        Elem = ElementalPort.Save(p, now),
        _liveHomun = p.Homun,
        _liveMerc = p.Merc,
        _liveElem = p.Elem,
    };

    /// <summary>The ele_id the write gave a new row.</summary>
    internal void SetEleId(int id) { if (Elem is { } e) Elem = e with { EleId = id }; }

    /// <summary>On the map queue after the save: new rows' ids go to the live units.</summary>
    public void Apply()
    {
        if (_liveHomun is { HomunId: 0 } h && Homun is { HomunId: > 0 } sh) h.HomunId = sh.HomunId;
        if (_liveMerc is { MercId: 0 } m && Merc is { MercId: > 0 } sm) m.MercId = sm.MercId;
        if (_liveElem is { EleId: 0 } e && Elem is { EleId: > 0 } se) e.EleId = se.EleId;
    }
}

public static class CompanionStore
{
    private sealed record HomRow(int HomunId, int Class, int PrevClass, string Name, short Level, long Exp, int Intimacy, short Hunger,
        int Str, int Agi, int Vit, int Int, int Dex, int Luk, int Hp, int MaxHp, int Sp, int MaxSp, short SkillPoint, bool Alive,
        bool RenameFlag, short Vaporize, bool Autofeed);

    private sealed record MerRow(int MerId, int Class, int Hp, int Sp, int KillCounter, long LifeTime);

    private sealed record EleRow(int EleId, int Class, int Mode, int Hp, int Sp, int MaxHp, int MaxSp, int Atk1, int Atk2, int Matk,
        short Aspd, short Def, short Mdef, short Flee, short Hit, long LifeTime);

    private sealed record OwnerRow(int ArchCalls, int ArchFaith, int SpearCalls, int SpearFaith, int SwordCalls, int SwordFaith);

    /// <summary>
    /// pc_authok -> intif_homunculus_requestinfo / intif_mercenary_request: the rows of the character, attached to the
    /// player (hom_alloc / mercenary_recv_data without the spawn; the first load end puts them on the map). Skipped
    /// when no world is given (store-only tests): nothing is marked loaded then, so no save deletes the rows.
    /// </summary>
    public static async Task LoadAsync(NpgsqlConnection c, Player p, GameWorld? world)
    {
        if (world is null) return;
        var data = world.Data;
        var cid = new { cid = p.CharId };
        if (await c.QuerySingleOrDefaultAsync<OwnerRow>(
                """
                SELECT arch_calls AS ArchCalls, arch_faith AS ArchFaith, spear_calls AS SpearCalls, spear_faith AS SpearFaith,
                       sword_calls AS SwordCalls, sword_faith AS SwordFaith
                FROM mercenary_owner WHERE char_id = @cid
                """, cid) is { } o)
            p.MercOwner = new MercenaryOwner
            {
                ArchCalls = o.ArchCalls, ArchFaith = o.ArchFaith, SpearCalls = o.SpearCalls, SpearFaith = o.SpearFaith,
                SwordCalls = o.SwordCalls, SwordFaith = o.SwordFaith,
            };
        var h = await c.QueryFirstOrDefaultAsync<HomRow>(
            """
            SELECT homun_id AS HomunId, class AS Class, prev_class AS PrevClass, name AS Name, level AS Level, exp AS Exp,
                   intimacy AS Intimacy, hunger AS Hunger, str AS Str, agi AS Agi, vit AS Vit, "int" AS Int, dex AS Dex, luk AS Luk,
                   hp AS Hp, max_hp AS MaxHp, sp AS Sp, max_sp AS MaxSp, skill_point AS SkillPoint, alive AS Alive,
                   rename_flag AS RenameFlag, vaporize AS Vaporize, autofeed AS Autofeed
            FROM homunculus WHERE char_id = @cid ORDER BY homun_id DESC
            """, cid);
        // mapif_homunculus_load + hom_recv_data: an unknown class is not loaded (hom_alloc fails on homun_search)
        if (h is not null && data.Homunculi.Search(h.Class) is { } db)
        {
            var hd = new Homunculus(world.NewUnitId(), p, db)
            {
                HomunId = h.HomunId, Class = h.Class, PrevClass = h.PrevClass, HomName = h.Name, HomLevel = h.Level, Exp = h.Exp,
                Intimacy = h.Intimacy, Hunger = h.Hunger, Str10 = h.Str, Agi10 = h.Agi, Vit10 = h.Vit, Int10 = h.Int, Dex10 = h.Dex,
                Luk10 = h.Luk, BaseMaxHp = h.MaxHp, BaseMaxSp = h.MaxSp, SkillPoints = h.SkillPoint, RenameFlag = h.RenameFlag,
                Vaporize = (HomState)h.Vaporize, Autofeed = h.Autofeed,
            };
            foreach (var (id, lv) in await c.QueryAsync<(int, short)>("SELECT id, lv FROM skill_homunculus WHERE homun_id = @hid", new { hid = h.HomunId }))
                hd.Skills[id] = lv;
            hd.SetVitals(h.Hp, h.Sp);
            HomunculusPort.Alloc(p, hd, data);
        }
        var m = await c.QueryFirstOrDefaultAsync<MerRow>(
            """
            SELECT mer_id AS MerId, class AS Class, hp AS Hp, sp AS Sp, kill_counter AS KillCounter, life_time AS LifeTime
            FROM mercenary WHERE char_id = @cid ORDER BY mer_id DESC
            """, cid);
        if (m is not null && m.LifeTime > 0 && data.Mercenaries.Get(m.Class) is { } mdb)
        {
            var md = new Mercenary(world.NewUnitId(), p, mdb) { MercId = m.MerId, KillCount = m.KillCounter, LifeTime = m.LifeTime };
            md.SetVitals(m.Hp, m.Sp);
            // mapif_mercenary_load: the skill cooldowns, only mercenary skill ids (int_mercenary.cpp:152-180)
            foreach (var (skill, tick) in await c.QueryAsync<(short Skill, long Tick)>(
                "SELECT skill, tick FROM skillcooldown_mercenary WHERE mer_id = @mid", new { mid = m.MerId }))
                if (Core.Skills.MercenarySkills.IsMercSkill(skill)) md.SavedCooldowns.Add((skill, tick));
            MercenaryPort.Attach(null, p, md, data, newContract: false, world.Clock.NowMs); // the contract clock runs on a map only
        }
        // mapif_elemental_load (char.elemental_id) + elemental_data_received
        var e = await c.QueryFirstOrDefaultAsync<EleRow>(
            """
            SELECT e.ele_id AS EleId, e.class AS Class, e.mode AS Mode, e.hp AS Hp, e.sp AS Sp, e.max_hp AS MaxHp, e.max_sp AS MaxSp,
                   e.atk1 AS Atk1, e.atk2 AS Atk2, e.matk AS Matk, e.aspd AS Aspd, e.def AS Def, e.mdef AS Mdef, e.flee AS Flee,
                   e.hit AS Hit, e.life_time AS LifeTime
            FROM elemental e JOIN "char" ch ON ch.elemental_id = e.ele_id WHERE ch.char_id = @cid
            """, cid);
        if (e is not null)
            ElementalPort.Load(p, data, world.NewUnitId(), new ElementalPort.SaveData(e.EleId, e.Class, e.Mode, e.Hp, e.Sp, e.MaxHp,
                e.MaxSp, e.Atk1, e.Atk2, e.Matk, e.Aspd, e.Def, e.Mdef, e.Flee, e.Hit, e.LifeTime));
        p.CompanionsLoaded = true;
    }

    /// <summary>mapif_homunculus_save / mapif_mercenary_save / mercenary_owner_tosql inside the character save.</summary>
    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, CompanionSnapshot s)
    {
        if (!s.Loaded) return;
        var cid = s.CharId;
        if (s.Homun is { } h)
        {
            var args = new
            {
                cid, h.Class, h.PrevClass, Name = h.HomName, Level = (short)h.HomLevel, h.Exp, h.Intimacy, Hunger = (short)h.Hunger,
                Str = h.Str10, Agi = h.Agi10, Vit = h.Vit10, Int = h.Int10, Dex = h.Dex10, Luk = h.Luk10, h.Hp, MaxHp = h.BaseMaxHp, h.Sp,
                MaxSp = h.BaseMaxSp, SkillPoint = (short)h.SkillPoints, Alive = h.Hp > 0, h.RenameFlag, Vaporize = (short)h.Vaporize, h.Autofeed,
            };
            var id = await c.ExecuteScalarAsync<int?>(
                """
                UPDATE homunculus SET class = @Class, prev_class = @PrevClass, name = @Name, level = @Level, exp = @Exp, intimacy = @Intimacy,
                       hunger = @Hunger, str = @Str, agi = @Agi, vit = @Vit, "int" = @Int, dex = @Dex, luk = @Luk, hp = @Hp, max_hp = @MaxHp,
                       sp = @Sp, max_sp = @MaxSp, skill_point = @SkillPoint, alive = @Alive, rename_flag = @RenameFlag, vaporize = @Vaporize,
                       autofeed = @Autofeed
                WHERE homun_id = (SELECT max(homun_id) FROM homunculus WHERE char_id = @cid)
                RETURNING homun_id
                """, args, tx);
            id ??= await c.ExecuteScalarAsync<int>(
                """
                INSERT INTO homunculus (char_id, class, prev_class, name, level, exp, intimacy, hunger, str, agi, vit, "int", dex, luk,
                                        hp, max_hp, sp, max_sp, skill_point, alive, rename_flag, vaporize, autofeed)
                VALUES (@cid, @Class, @PrevClass, @Name, @Level, @Exp, @Intimacy, @Hunger, @Str, @Agi, @Vit, @Int, @Dex, @Luk,
                        @Hp, @MaxHp, @Sp, @MaxSp, @SkillPoint, @Alive, @RenameFlag, @Vaporize, @Autofeed)
                RETURNING homun_id
                """, args, tx);
            h.HomunId = id.Value;
            await c.ExecuteAsync("DELETE FROM homunculus WHERE char_id = @cid AND homun_id <> @hid", new { cid, hid = h.HomunId }, tx);
            await c.ExecuteAsync("DELETE FROM skill_homunculus WHERE homun_id = @hid", new { hid = h.HomunId }, tx);
            foreach (var (skill, lv) in h.Skills)
                await c.ExecuteAsync("INSERT INTO skill_homunculus (homun_id, id, lv) VALUES (@hid, @skill, @lv)",
                    new { hid = h.HomunId, skill, lv = (short)lv }, tx);
            await c.ExecuteAsync("""UPDATE "char" SET homun_id = @hid WHERE char_id = @cid""", new { cid, hid = h.HomunId }, tx);
        }
        else await c.ExecuteAsync("DELETE FROM homunculus WHERE char_id = @cid", new { cid }, tx); // char.homun_id: ON DELETE SET NULL

        if (s.Merc is { } m && m.LifeTime > 0)
        {
            var args = new { cid, Class = m.Db.Id, m.Hp, m.Sp, m.KillCount, m.LifeTime };
            var id = await c.ExecuteScalarAsync<int?>(
                """
                UPDATE mercenary SET class = @Class, hp = @Hp, sp = @Sp, kill_counter = @KillCount, life_time = @LifeTime
                WHERE mer_id = (SELECT max(mer_id) FROM mercenary WHERE char_id = @cid)
                RETURNING mer_id
                """, args, tx);
            id ??= await c.ExecuteScalarAsync<int>(
                """
                INSERT INTO mercenary (char_id, class, hp, sp, kill_counter, life_time)
                VALUES (@cid, @Class, @Hp, @Sp, @KillCount, @LifeTime) RETURNING mer_id
                """, args, tx);
            m.MercId = id.Value;
            await c.ExecuteAsync("DELETE FROM mercenary WHERE char_id = @cid AND mer_id <> @mid", new { cid, mid = m.MercId }, tx);
            // mapif_mercenary_save: rewrite the skill cooldowns (int_mercenary.cpp:94-121; skillcooldown_mercenary goes with
            // a deleted mercenary row through ON DELETE CASCADE)
            await c.ExecuteAsync("DELETE FROM skillcooldown_mercenary WHERE mer_id = @mid", new { mid = m.MercId }, tx);
            foreach (var (skill, tick) in m.SavedCooldowns)
                if (skill != 0 && tick != 0)
                    await c.ExecuteAsync("INSERT INTO skillcooldown_mercenary (mer_id, skill, tick) VALUES (@mid, @skill, @tick)",
                        new { mid = m.MercId, skill = (short)skill, tick }, tx);
        }
        else await c.ExecuteAsync("DELETE FROM mercenary WHERE char_id = @cid", new { cid }, tx);

        if (s.Elem is { } el) // elemental_save -> mapif_elemental_save
        {
            var args = new
            {
                cid, el.Class, el.Mode, el.Hp, el.Sp, el.MaxHp, el.MaxSp, el.Atk1, el.Atk2, el.Matk, Aspd = (short)el.Aspd, Def = (short)el.Def,
                Mdef = (short)el.Mdef, Flee = (short)el.Flee, Hit = (short)el.Hit, el.LifeTime,
            };
            var id = await c.ExecuteScalarAsync<int?>(
                """
                UPDATE elemental SET class = @Class, mode = @Mode, hp = @Hp, sp = @Sp, max_hp = @MaxHp, max_sp = @MaxSp, atk1 = @Atk1,
                       atk2 = @Atk2, matk = @Matk, aspd = @Aspd, def = @Def, mdef = @Mdef, flee = @Flee, hit = @Hit, life_time = @LifeTime
                WHERE ele_id = (SELECT max(ele_id) FROM elemental WHERE char_id = @cid)
                RETURNING ele_id
                """, args, tx);
            id ??= await c.ExecuteScalarAsync<int>(
                """
                INSERT INTO elemental (char_id, class, mode, hp, sp, max_hp, max_sp, atk1, atk2, matk, aspd, def, mdef, flee, hit, life_time)
                VALUES (@cid, @Class, @Mode, @Hp, @Sp, @MaxHp, @MaxSp, @Atk1, @Atk2, @Matk, @Aspd, @Def, @Mdef, @Flee, @Hit, @LifeTime)
                RETURNING ele_id
                """, args, tx);
            s.SetEleId(id.Value);
            await c.ExecuteAsync("DELETE FROM elemental WHERE char_id = @cid AND ele_id <> @eid", new { cid, eid = id.Value }, tx);
            await c.ExecuteAsync("""UPDATE "char" SET elemental_id = @eid WHERE char_id = @cid""", new { cid, eid = id.Value }, tx);
        }
        else await c.ExecuteAsync("DELETE FROM elemental WHERE char_id = @cid", new { cid }, tx); // intif_elemental_delete; ele_id: ON DELETE SET NULL

        var o = s.Owner;
        await c.ExecuteAsync(
            """
            INSERT INTO mercenary_owner (char_id, merc_id, arch_calls, arch_faith, spear_calls, spear_faith, sword_calls, sword_faith)
            VALUES (@cid, @mid, @ArchCalls, @ArchFaith, @SpearCalls, @SpearFaith, @SwordCalls, @SwordFaith)
            ON CONFLICT (char_id) DO UPDATE SET merc_id = EXCLUDED.merc_id, arch_calls = EXCLUDED.arch_calls,
                arch_faith = EXCLUDED.arch_faith, spear_calls = EXCLUDED.spear_calls, spear_faith = EXCLUDED.spear_faith,
                sword_calls = EXCLUDED.sword_calls, sword_faith = EXCLUDED.sword_faith
            """,
            new
            {
                cid, mid = s.Merc is { LifeTime: > 0 } sm ? sm.MercId : (int?)null, o.ArchCalls, o.ArchFaith, o.SpearCalls, o.SpearFaith,
                o.SwordCalls, o.SwordFaith,
            }, tx);
    }
}
