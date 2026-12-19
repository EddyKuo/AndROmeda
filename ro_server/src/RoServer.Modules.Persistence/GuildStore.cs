// Guilds in PostgreSQL (db/migrations/0003_guilds.sql). Ported from rathena
// upstream/rathena/src/char/int_guild.cpp (commit 1c33058), GPL-3.0: inter_guild_tosql 104-333,
// inter_guild_fromsql 335-541, search_guildname 823-850, mapif_parse_BreakGuild 1420-1468,
// mapif_parse_GuildLeave's "unknown guild" branch 1316-1321.
// rathena writes the parts named by save_flag; this writes the whole guild in one transaction
// (GuildService sends a snapshot after each change).
using Dapper;
using RoServer.Core.Social;

namespace RoServer.Modules.Persistence;

public sealed class GuildStore(Db db) : IGuildStore
{
    public async Task<int> FindByNameAsync(string name)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteScalarAsync<int?>("SELECT guild_id FROM guild WHERE name = @name", new { name }) ?? 0;
    }

    public async Task<int> CreateAsync(GuildSnapshot g)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var id = await c.ExecuteScalarAsync<int?>("""
            INSERT INTO guild (name, char_id, master, guild_lv, connect_member, max_member, average_lv, exp, next_exp, skill_point, mes1, mes2, emblem_len, emblem_id, emblem_data)
            VALUES (@Name, @MasterCharId, @Master, @GuildLv, @ConnectMember, @MaxMember, @AverageLv, @Exp, @NextExp, @SkillPoint, @Mes1, @Mes2, @EmblemLen, @EmblemId, @EmblemData)
            ON CONFLICT (name) DO NOTHING
            RETURNING guild_id
            """, new
        {
            g.Name, g.MasterCharId, g.Master, g.GuildLv, g.ConnectMember, g.MaxMember, g.AverageLv, g.Exp, g.NextExp, g.SkillPoint,
            g.Mes1, g.Mes2, g.EmblemLen, g.EmblemId, EmblemData = g.EmblemLen > 0 ? g.EmblemData : null,
        }, tx);
        if (id is not { } guildId) return 0;
        await WritePartsAsync(c, tx, g with { GuildId = guildId });
        await tx.CommitAsync();
        return guildId;
    }

    public async Task SaveAsync(GuildSnapshot g)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var n = await c.ExecuteAsync("""
            UPDATE guild SET name = @Name, char_id = @MasterCharId, master = @Master, guild_lv = @GuildLv,
                connect_member = @ConnectMember, max_member = @MaxMember, average_lv = @AverageLv, exp = @Exp,
                next_exp = @NextExp, skill_point = @SkillPoint, mes1 = @Mes1, mes2 = @Mes2, emblem_len = @EmblemLen,
                emblem_id = @EmblemId, emblem_data = @EmblemData,
                last_master_change = CASE WHEN @LastLeaderChange = 0 THEN NULL ELSE to_timestamp(@LastLeaderChange) END
            WHERE guild_id = @GuildId
            """, new
        {
            g.GuildId, g.Name, g.MasterCharId, g.Master, g.GuildLv, g.ConnectMember, g.MaxMember, g.AverageLv, g.Exp, g.NextExp,
            g.SkillPoint, g.Mes1, g.Mes2, g.EmblemLen, g.EmblemId, EmblemData = g.EmblemLen > 0 ? g.EmblemData : null,
            LastLeaderChange = (double)g.LastLeaderChange,
        }, tx);
        if (n == 0) return; // broken meanwhile
        await WritePartsAsync(c, tx, g);
        await tx.CommitAsync();
    }

    private static async Task WritePartsAsync(Npgsql.NpgsqlConnection c, Npgsql.NpgsqlTransaction tx, GuildSnapshot g)
    {
        var id = g.GuildId;
        var members = g.Members.Select(m => m.CharId).ToArray();
        // inter_guild_removemember_tosql / GS_MEMBER: members who left lose the guild on their character.
        await c.ExecuteAsync("UPDATE \"char\" SET guild_id = NULL WHERE guild_id = @id AND char_id <> ALL(@members)", new { id, members }, tx);
        await c.ExecuteAsync("DELETE FROM guild_member WHERE guild_id = @id AND char_id <> ALL(@members)", new { id, members }, tx);
        foreach (var m in g.Members)
        {
            await c.ExecuteAsync("""
                INSERT INTO guild_member (guild_id, char_id, exp, position) VALUES (@id, @CharId, @Exp, @Position)
                ON CONFLICT (guild_id, char_id) DO UPDATE SET exp = EXCLUDED.exp, position = EXCLUDED.position
                """, new { id, m.CharId, m.Exp, m.Position }, tx);
        }
        await c.ExecuteAsync("UPDATE \"char\" SET guild_id = @id WHERE char_id = ANY(@members)", new { id, members }, tx);

        await c.ExecuteAsync("DELETE FROM guild_position WHERE guild_id = @id", new { id }, tx);
        for (var i = 0; i < g.Positions.Count; i++)
        {
            var p = g.Positions[i];
            await c.ExecuteAsync("INSERT INTO guild_position (guild_id, position, name, mode, exp_mode) VALUES (@id, @i, @Name, @Mode, @ExpMode)",
                new { id, i = (short)i, p.Name, p.Mode, ExpMode = (short)p.ExpMode }, tx);
        }
        await c.ExecuteAsync("DELETE FROM guild_alliance WHERE guild_id = @id", new { id }, tx);
        foreach (var a in g.Alliances)
        {
            // The other guild may be gone already (it is deleted with ON DELETE CASCADE).
            await c.ExecuteAsync("""
                INSERT INTO guild_alliance (guild_id, opposition, alliance_id, name)
                SELECT @id, @Opposition, @GuildId, @Name WHERE EXISTS (SELECT 1 FROM guild WHERE guild_id = @GuildId)
                ON CONFLICT DO NOTHING
                """, new { id, Opposition = (short)a.Opposition, a.GuildId, a.Name }, tx);
        }
        await c.ExecuteAsync("DELETE FROM guild_expulsion WHERE guild_id = @id", new { id }, tx);
        for (var i = 0; i < g.Expulsions.Count; i++)
        {
            var e = g.Expulsions[i];
            if (e.AccountId == 0) continue;
            await c.ExecuteAsync("INSERT INTO guild_expulsion (guild_id, slot, account_id, char_id, name, mes) VALUES (@id, @i, @AccountId, @CharId, @Name, @Mes)",
                new { id, i = (short)i, e.AccountId, e.CharId, e.Name, e.Mes }, tx);
        }
        await c.ExecuteAsync("DELETE FROM guild_skill WHERE guild_id = @id", new { id }, tx);
        for (var i = 0; i < g.SkillLv.Count; i++)
        {
            if (g.SkillLv[i] == 0) continue;
            await c.ExecuteAsync("INSERT INTO guild_skill (guild_id, id, lv) VALUES (@id, @skill, @lv)",
                new { id, skill = (short)(Core.Data.GuildDb.SkillBase + i), lv = (short)g.SkillLv[i] }, tx);
        }
    }

    private sealed record GuildRow(int GuildId, string Name, int? CharId, string Master, string? MasterName, short GuildLv,
        short ConnectMember, short MaxMember, short AverageLv, long Exp, long NextExp, int SkillPoint, string Mes1, string Mes2,
        int EmblemLen, int EmblemId, byte[]? EmblemData, double LastMasterChange);

    private sealed record MemberRow(int AccountId, int CharId, short Hair, short HairColor, string Sex, short Class, short BaseLevel,
        long Exp, short Position, string Name, double LastLogin);

    private sealed record PositionRow(short Position, string Name, int Mode, short ExpMode);
    private sealed record AllianceRow(short Opposition, int AllianceId, string Name);
    private sealed record ExpulsionRow(short Slot, int AccountId, int CharId, string Name, string Mes);
    private sealed record SkillRow(short Id, short Lv);

    public async Task<GuildLoad?> LoadAsync(int guildId)
    {
        await using var c = await db.OpenAsync();
        var g = await c.QuerySingleOrDefaultAsync<GuildRow>("""
            SELECT g.guild_id, g.name, g.char_id, g.master, c.name AS master_name, g.guild_lv, g.connect_member, g.max_member,
                   g.average_lv, g.exp, g.next_exp, g.skill_point, g.mes1, g.mes2, g.emblem_len, g.emblem_id, g.emblem_data,
                   COALESCE(EXTRACT(EPOCH FROM g.last_master_change), 0)::float8 AS last_master_change
            FROM guild g LEFT JOIN "char" c ON c.char_id = g.char_id WHERE g.guild_id = @guildId
            """, new { guildId });
        if (g is null) return null;
        var members = (await c.QueryAsync<MemberRow>("""
            SELECT c.account_id, m.char_id, c.hair, c.hair_color, c.sex, c.class, c.base_level, m.exp, m.position, c.name,
                   COALESCE(EXTRACT(EPOCH FROM c.last_login), 0)::float8 AS last_login
            FROM guild_member m JOIN "char" c ON c.char_id = m.char_id WHERE m.guild_id = @guildId ORDER BY m.position, m.char_id
            """, new { guildId })).ToList();
        var positions = (await c.QueryAsync<PositionRow>("SELECT position, name, mode, exp_mode FROM guild_position WHERE guild_id = @guildId", new { guildId }))
            .ToDictionary(p => (int)p.Position);
        var alliances = (await c.QueryAsync<AllianceRow>("SELECT opposition, alliance_id, name FROM guild_alliance WHERE guild_id = @guildId", new { guildId })).ToList();
        var expulsions = (await c.QueryAsync<ExpulsionRow>("SELECT slot, account_id, char_id, name, mes FROM guild_expulsion WHERE guild_id = @guildId ORDER BY slot", new { guildId })).ToList();
        var skills = (await c.QueryAsync<SkillRow>("SELECT id, lv FROM guild_skill WHERE guild_id = @guildId", new { guildId })).ToList();

        var skillLv = new int[Core.Data.GuildDb.MaxGuildSkill];
        foreach (var s in skills)
        {
            var i = s.Id - Core.Data.GuildDb.SkillBase;
            if (i >= 0 && i < skillLv.Length) skillLv[i] = s.Lv;
        }
        var snap = new GuildSnapshot(
            g.GuildId, g.Name, g.CharId, g.MasterName ?? g.Master, g.GuildLv, g.ConnectMember, g.MaxMember, g.AverageLv, g.Exp,
            g.NextExp, g.SkillPoint, g.Mes1, g.Mes2, g.EmblemLen, g.EmblemId, g.EmblemData ?? [], (long)g.LastMasterChange,
            members.Select(m => new GuildSnapshot.Member(m.AccountId, m.CharId, m.Exp, m.Position)).ToList(),
            Enumerable.Range(0, Guild.MaxPosition).Select(i => positions.TryGetValue(i, out var p)
                ? new GuildPosition { Name = p.Name, Mode = p.Mode, ExpMode = p.ExpMode }
                : new GuildPosition()).ToList(),
            alliances.Select(a => new GuildAlliance { Opposition = a.Opposition, GuildId = a.AllianceId, Name = a.Name }).ToList(),
            Enumerable.Range(0, Guild.MaxExpulsion).Select(i => expulsions.FirstOrDefault(e => e.Slot == i) is { } e
                ? new GuildExpulsion { AccountId = e.AccountId, CharId = e.CharId, Name = e.Name, Mes = e.Mes }
                : new GuildExpulsion()).ToList(),
            skillLv);
        var chars = members.Select(m => new GuildLoad.MemberChar(m.CharId, m.Name, m.Hair, m.HairColor,
            (short)(m.Sex == "F" ? 0 : 1), m.Class, m.BaseLevel, (uint)m.LastLogin)).ToList();
        return new GuildLoad(snap, chars);
    }

    public async Task DeleteAsync(int guildId)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET guild_id = NULL WHERE guild_id = @guildId", new { guildId }, tx);
        await c.ExecuteAsync("DELETE FROM item WHERE container = 3 AND guild_id = @guildId", new { guildId }, tx); // guild storage
        await c.ExecuteAsync("DELETE FROM guild WHERE guild_id = @guildId", new { guildId }, tx); // members, positions, ... cascade
        await tx.CommitAsync();
    }

    public async Task ClearCharGuildAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET guild_id = NULL WHERE char_id = @charId", new { charId });
    }
}
