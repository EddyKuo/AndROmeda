// s_random_opt_group::apply, moved out of Data/RandomOptionDb.cs so Data does not depend on Items. Ported from
// rathena src/map/itemdb.cpp:4652-4737 (commit 1c33058), GPL-3.0.
using RoServer.Core.Data;

namespace RoServer.Core.Items;

public static class RandomOptionApply
{
    private static int Value(IRandom rnd, int min, int max) => min > max ? rnd.Between(max, min) : rnd.Between(min, max); // rnd_value swaps
    private static T Pick<T>(IRandom rnd, List<T> list) => list[rnd.Between(0, list.Count - 1)];                        // util::vector_random
    private static bool Chance(IRandom rnd, int chance) => rnd.Between(1, 10000) <= chance;                              // rnd_chance(chance, 10000)

    /// <summary>s_random_opt_group::apply: replaces the item's options.</summary>
    public static void Apply(this RandomOptionGroup g, InventoryItem item, IRandom rnd)
    {
        const int MaxOptions = RandomOptionGroup.MaxOptions;
        var opts = new ItemOption[MaxOptions];
        for (var i = 0; i < MaxOptions; i++) opts[i] = new ItemOption();
        void Sub(ItemOption o, RandomOptionGroupEntry e)
        {
            o.Id = (short)e.Id;
            o.Value = (short)Value(rnd, e.MinValue, e.MaxValue);
            o.Param = (byte)e.Param;
        }

        // Must options: rathena loops i < slots.size() and reads slots[i] (operator[] creates an empty slot when the
        // numbering has a gap, which also grows size(), so every listed slot is reached; vector_random on the empty
        // slot is undefined there, here the gap stays empty).
        var lastSlot = g.Slots.Count == 0 ? -1 : g.Slots.Keys.Max();
        for (var i = 0; i <= lastSlot && i < MaxOptions; i++)
        {
            if (!g.Slots.TryGetValue(i, out var slot) || slot.Count == 0) continue;
            for (int j = 0, max = slot.Count * 3; j < max; j++)
            {
                var option = Pick(rnd, slot);
                if (Chance(rnd, option.Chance)) { Sub(opts[i], option); break; }
            }
            if (opts[i].Id == 0) Sub(opts[i], Pick(rnd, slot)); // no entry won: assign one without the chance check
        }

        if (g.MaxRandom > 0 && g.RandomOptions.Count > 0)
            for (var i = 0; i < Math.Min(g.MaxRandom, MaxOptions); i++)
            {
                if (opts[i].Id > 0) continue;
                var option = Pick(rnd, g.RandomOptions);
                if (Chance(rnd, option.Chance)) Sub(opts[i], option);
            }

        // Fix any gaps, the client cannot handle this
        for (var i = 0; i < MaxOptions; i++)
        {
            if (opts[i].Id != 0) continue;
            var j = i + 1;
            while (j < MaxOptions && opts[j].Id == 0) j++;
            if (j >= MaxOptions) break;
            (opts[i], opts[j]) = (opts[j], new ItemOption());
        }

        var used = 0;
        while (used < MaxOptions && opts[used].Id != 0) used++;
        item.Options = opts[..used];
    }
}
