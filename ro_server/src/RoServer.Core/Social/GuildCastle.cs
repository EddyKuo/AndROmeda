// A guild castle at run time (rathena struct guild_castle, src/common/mmo.hpp:780-823: castle_db.yml plus the
// guild_castle row) and where the rows are kept (src/char/int_guild.cpp:564-633 inter_guildcastle_tosql /
// inter_guildcastle_fromsql), commit 1c33058, GPL-3.0. Guarded by GuildService's lock.
using RoServer.Core.Data;

namespace RoServer.Core.Social;

/// <summary>mmo.hpp e_castle_data: the getcastledata / setcastledata index.</summary>
public enum CastleData
{
    None = 0, GuildId, CurrentEconomy, CurrentDefense, InvestedEconomy, InvestedDefense, NextTime, PayTime, CreateTime,
    EnabledKafra, EnabledGuardian00, Max = EnabledGuardian00 + CastleDb.MaxGuardians,
}

public sealed class GuildCastle(CastleInfo info)
{
    public CastleInfo Info { get; } = info;
    public int GuildId, Economy, Defense, TriggerE, TriggerD, NextTime, PayTime, CreateTime, VisibleC;
    /// <summary>guardian[i].visible: the only guardian state saved in guild_castle (their HP comes from status_calc_mob).</summary>
    public readonly bool[] GuardianVisible = new bool[CastleDb.MaxGuardians];
    /// <summary>guardian[i].id: the unit id of the permanent guardian spawned at index i, 0 for none (not saved).</summary>
    public readonly int[] GuardianId = new int[CastleDb.MaxGuardians];
    /// <summary>temp_guardians: unit ids of the guardians spawned without an index (0 entries are free slots).</summary>
    public readonly List<int> TempGuardians = [];

    public CastleRow Row() => new(Info.Id, GuildId, Economy, Defense, TriggerE, TriggerD, NextTime, PayTime, CreateTime, VisibleC,
        GuardianVisible.Select(v => v ? 1 : 0).ToArray());

    internal void Apply(CastleRow r)
    {
        GuildId = r.GuildId; Economy = r.Economy; Defense = r.Defense; TriggerE = r.TriggerE; TriggerD = r.TriggerD;
        NextTime = r.NextTime; PayTime = r.PayTime; CreateTime = r.CreateTime; VisibleC = r.VisibleC;
        for (var i = 0; i < GuardianVisible.Length; i++) GuardianVisible[i] = i < r.VisibleG.Length && r.VisibleG[i] != 0;
    }
}

/// <summary>A guild_castle row; GuildId 0 is a castle nobody holds.</summary>
public sealed record CastleRow(int CastleId, int GuildId, int Economy, int Defense, int TriggerE, int TriggerD, int NextTime,
    int PayTime, int CreateTime, int VisibleC, int[] VisibleG);

public interface ICastleStore
{
    /// <summary>inter_guildcastle_fromsql for every castle that has a row.</summary>
    Task<List<CastleRow>> LoadAllAsync();
    /// <summary>inter_guildcastle_tosql (REPLACE INTO).</summary>
    Task SaveAsync(CastleRow row);
}

/// <summary>In memory, for tests and servers without a database.</summary>
public sealed class MemoryCastleStore : ICastleStore
{
    private readonly object _sync = new();
    private readonly Dictionary<int, CastleRow> _rows = new();

    public IReadOnlyCollection<CastleRow> Rows { get { lock (_sync) return _rows.Values.ToList(); } }

    public Task<List<CastleRow>> LoadAllAsync()
    {
        lock (_sync) return Task.FromResult(_rows.Values.OrderBy(r => r.CastleId).ToList());
    }

    public Task SaveAsync(CastleRow row)
    {
        lock (_sync) _rows[row.CastleId] = row;
        return Task.CompletedTask;
    }
}

// Ported from rathena src/map/mob.hpp:208-215 (struct guardian_data) and src/map/status.cpp:2798-2801, 2895-2919
// (status_calc_mob flag&4) (commit 1c33058), GPL-3.0
/// <summary>md->guardian_data: a castle guardian or the castle's Emperium.</summary>
public sealed class GuardianData(GuildCastle castle, int number)
{
    /// <summary>mob_db id of the Emperium (MOBID_EMPERIUM).</summary>
    public const int EmperiumId = 1288;

    public GuildCastle Castle { get; } = castle;
    /// <summary>The guardian index 0..7; -1 for a temporary guardian, MAX_GUARDIANS for the Emperium.</summary>
    public int Number { get; } = number;
    public int GuildId { get; internal set; }
    public int EmblemId { get; internal set; }
    public string GuildName { get; internal set; } = "";
    /// <summary>Level of the owner's GD_GUARDUP.</summary>
    public int GuardupLv { get; internal set; }

    /// <summary>Permanent guardian index in range (number &gt;= 0 &amp;&amp; number &lt; MAX_GUARDIANS).</summary>
    public bool HasIndex => Number >= 0 && Number < CastleDb.MaxGuardians;

    /// <summary>
    /// status_calc_mob's flag&amp;4 part (Renewal): guardians with GD_GUARDUP and the Emperium get the castle's defense
    /// investment as HP, DEF and MDEF, guardians also GD_GUARDUP's attack and attack speed. HP is refilled.
    /// The aspd_rate change is applied to amotion / adelay as status_calc_bl does for monsters (rate / 1000).
    /// </summary>
    public static void ApplyStatus(Units.Mob md)
    {
        if (md.Guardian is not { } gd) return;
        var emperium = md.Data.Id == EmperiumId;
        if (gd.GuardupLv == 0 && !emperium) return; // flag&4 not set
        var s = md.Status;
        var gc = gd.Castle;
        if (gc.Info.Id < 24 || emperium)
        {
            s.MaxHp += 50 * (gc.Defense / 5); // RENEWAL
            s.Def += (gc.Defense + 2) / 3;
            s.Mdef += (gc.Defense + 2) / 3;
        }
        if (!emperium)
        {
            s.MaxHp += 1000 * gc.Defense;
            var bonus = 2 * gd.GuardupLv + 8;
            s.Batk += bonus;
            s.Rhw.Atk += bonus;
            s.Rhw.Atk2 += bonus;
            var aspdRate = 1000 - (2 * gd.GuardupLv + 3);
            s.Amotion = s.Amotion * aspdRate / 1000;
            s.Adelay = s.Adelay * aspdRate / 1000;
        }
        md.Hp = s.MaxHp; // status->hp = status->max_hp
    }
}
