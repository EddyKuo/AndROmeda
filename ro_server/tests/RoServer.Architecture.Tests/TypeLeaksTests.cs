// The leak check itself finds a forbidden type behind generic arguments and arrays (a check that sees only the outer
// type would pass List<Forbidden> and Task<Forbidden[]>).
namespace RoServer.Architecture.Tests;

public sealed class TypeLeaksTests
{
    public sealed class Hidden;

    public sealed class Sample
    {
        public List<Hidden> Plain() => [];
        public Task<Hidden[]> Nested() => Task.FromResult(Array.Empty<Hidden>());
        public Func<int, Dictionary<string, Hidden?>>? Field;
        public event Action<Hidden>? Happened;
        public int Fine(string s) => s.Length + (Happened is null ? 0 : 1);
    }

    [Fact]
    public void GenericArgumentsArraysFieldsAndEventsAreSearched()
    {
        var leaks = TypeLeaks.Find([typeof(Sample)], publicOnly: true, ns => ns == typeof(Hidden).Namespace);
        Assert.Contains($"{typeof(Sample).FullName}.Plain", leaks);
        Assert.Contains($"{typeof(Sample).FullName}.Nested", leaks);
        Assert.Contains($"{typeof(Sample).FullName}.Field", leaks);
        Assert.Contains($"{typeof(Sample).FullName}.Happened", leaks);
        Assert.DoesNotContain($"{typeof(Sample).FullName}.Fine", leaks);
    }
}
