// CommandRegistry (918-code-review-and-refactor-plan.md §4.3 axis C 1): a second adapter for a name is refused unless the
// override is asked for, and run_func's lookup by C_FUNC id gives the same adapter and name as the lookup by name.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class CommandRegistryTests
{
    private sealed class Fake(params string[] names) : IScriptCommand
    {
        public IReadOnlyList<string> Names { get; } = names;
        public bool Run(ScriptState st) => true;
    }

    [Fact]
    public void SameNameOverwriteIsRefusedUnlessAskedFor()
    {
        var r = new CommandRegistry();
        var first = new Fake("foo", "bar");
        r.Add(first);
        r.Add(first); // the same adapter again: nothing changes
        var e = Assert.Throws<InvalidOperationException>(() => r.Add(new Fake("baz", "bar")));
        Assert.Contains("'bar'", e.Message);
        Assert.Same(first, r.Find("bar"));
        Assert.False(r.IsAdapted("baz")); // refused as a whole

        var second = new Fake("bar");
        r.Add(second, replace: true);
        Assert.Same(second, r.Find("bar"));
        Assert.Same(first, r.Find("foo"));
    }

    [Fact]
    public void DefaultAndItemRegistriesHaveNoUnintendedOverrides()
    {
        // CreateDefault adds every adapter of RoServer.Scripting.Commands without replace: two adapters claiming one
        // name would throw here
        var all = CommandRegistry.CreateDefault();
        var item = ItemScriptRunner.CreateRegistry();
        Assert.IsType<ItemStubs.ItemScStart>(item.Find("sc_start")); // the one intended override
        Assert.IsNotType<ItemStubs.ItemScStart>(all.Find("sc_start"));
    }

    [Fact]
    public void ResolveByFuncIdMatchesFindByName()
    {
        var table = new StringTable();
        var r = new CommandRegistry();
        var cmd = new Fake("mes");
        r.Add(cmd);
        var mes = table.Add("mes");
        var other = table.Add("not_adapted");
        Assert.Same(cmd, r.Resolve(table, mes).Command);
        Assert.Equal("mes", r.Resolve(table, mes).Name);
        Assert.Same(r.Resolve(table, mes), r.Resolve(table, mes)); // cached
        Assert.Null(r.Resolve(table, other).Command);

        // adding an adapter drops the cache
        var late = new Fake("not_adapted");
        r.Add(late);
        Assert.Same(late, r.Resolve(table, other).Command);
    }
}
