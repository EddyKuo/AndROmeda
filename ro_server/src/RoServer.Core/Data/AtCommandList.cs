// @commands / @charcommands: the commands a group may use, then the script-bound ones. Ported from rathena (commit 1c33058),
// GPL-3.0:
//  - src/map/atcommand.cpp:10032-10112 atcommand_commands_sub, 10117-10128 ACMD_FUNC(commands) / ACMD_FUNC(charcommands)
//  - src/map/atcommand.cpp:12149 atcommand_db = stridb_alloc(..., ATCOMMAND_LENGTH) and src/common/db.cpp:112 HASH_SIZE,
//    1057-1071 db_istring_hash, 935-939 db_istring_cmp, 1270-1330 dbit_obj_next: the iterator walks the hash buckets in
//    order and each bucket's tree in key order, so the list comes in (hash % 283, case-insensitive name) order
//  - src/map/map.hpp:281 CHATBOX_SIZE (70 + 1): a line is 70 characters, spaces after the last name included
//
// The names are rAthena's atcommand_basecommands (AtCommandNames) plus the loaded plugins' @ commands, which exist like
// rAthena's while their plugin is loaded (推論: they would be in atcommand_db, so they take their hash place).
namespace RoServer.Core.Data;

public static class AtCommandList
{
    private const int HashSize = 256 + 27; // HASH_SIZE
    private const int AtCommandLength = 50; // ATCOMMAND_LENGTH
    private const int ChatboxSize = 70 + 1; // CHATBOX_SIZE

    /// <summary>db_istring_hash(key, ATCOMMAND_LENGTH) % HASH_SIZE.</summary>
    public static int Bucket(string name)
    {
        uint hash = 0;
        for (var i = 0; i < name.Length; i++)
        {
            hash = unchecked((hash * 33 + (byte)char.ToLowerInvariant(name[i])) ^ (hash >> 24));
            if (i == AtCommandLength) break;
        }
        return (int)(hash % HashSize);
    }

    /// <summary>The order dbi_first / dbi_next give atcommand_db's names.</summary>
    public static IReadOnlyList<string> DbOrder(IEnumerable<string> names) =>
        names.OrderBy(Bucket).ThenBy(n => n.ToLowerInvariant(), StringComparer.Ordinal).ToList();

    /// <summary>
    /// The lines atcommand_commands_sub displays: msg 273, the usable commands packed ten columns apart in 70-character
    /// lines, then (with bindings) "-----------------", msg 509 and the bindings whose level (@) or level2 (#) the group
    /// level reaches, then msg 274 with the count.
    /// </summary>
    public static IReadOnlyList<string> Lines(PlayerGroupDb groups, int groupId, bool charCommands,
        IReadOnlyList<(string Command, int Level, int Level2)> bindings, Func<int, string> msg)
    {
        var lines = new List<string> { msg(273) }; // Commands available:
        var buf = new Line();
        var count = 0;
        var names = AtCommandNames.All.Concat(groups.PluginCommands.Names.Where(n => !AtCommandNames.Exists(n)));
        foreach (var name in DbOrder(names))
        {
            if (!groups.CanUseCommand(groupId, name, charCommands)) continue; // cmd->at_groups / char_groups
            buf.Add(name, lines);
            count++;
        }
        lines.Add(buf.Text);
        if (bindings.Count > 0) // atcmd_binding_count
        {
            var level = groups.Level(groupId); // pc_get_group_level
            var bound = 0;
            foreach (var (command, l1, l2) in bindings)
            {
                if (level < (charCommands ? l2 : l1)) continue;
                if (bound == 0)
                {
                    buf = new Line();
                    lines.Add("-----------------");
                    lines.Add(msg(509)); // Script-bound commands:
                }
                buf.Add(command, lines);
                bound++;
            }
            if (bound > 0) lines.Add(buf.Text); // last one
            count += bound;
        }
        lines.Add(msg(274).Replace("%d", count.ToString(System.Globalization.CultureInfo.InvariantCulture))); // %d commands found.
        return lines;
    }

    /// <summary>line_buff: CHATBOX_SIZE - 1 spaces; each name goes at cur, then cur moves on to the next multiple of ten.</summary>
    private sealed class Line
    {
        private readonly char[] _buf = new string(' ', ChatboxSize - 1).ToCharArray();
        private int _cur;

        public string Text => new(_buf);

        public void Add(string name, List<string> lines)
        {
            var slen = name.Length;
            if (slen + _cur >= ChatboxSize) // flush the text buffer if this command won't fit into it
            {
                lines.Add(Text);
                Array.Fill(_buf, ' ');
                _cur = 0;
            }
            // memcpy(cur, command, slen): a name running past the 70 characters is cut at the terminating zero
            for (var i = 0; i < slen && _cur + i < _buf.Length; i++) _buf[_cur + i] = name[i];
            _cur += slen + (10 - slen % 10);
        }
    }
}
