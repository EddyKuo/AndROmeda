// Every operation of IGameApi found by reflection, shared by ApiContractSweepTests and PermissionSyncTests: for each
// group property, the methods of its interface and of the interfaces it extends (IItemUiApi declares none of its own;
// its windows come from IEnchantApi, ILaphineApi, ...) that take a CallContext first and answer an ApiResult. The
// obsolete aliases (Party, Friend, CashShop, Bank since 0.45) are skipped: Social and Economy reach the same operations.
using System.Reflection;

namespace RoServer.GameApi.Tests;

internal sealed record ApiOperation(string Name, string Group, PropertyInfo Api, MethodInfo Method, string PermissionGroup)
{
    /// <summary>
    /// The name Permissions knows the operation by: the group that declares its interface (Party.Get inside Social,
    /// CashShop.Buy inside Economy; the group it is reached through when no group has the interface itself, as for the
    /// ItemUi windows), then the method, an *Async twin (PRD §5.12) under its blocking twin's name.
    /// </summary>
    public string PermissionName =>
        $"{PermissionGroup}.{(Method.Name.EndsWith("Async", StringComparison.Ordinal) ? Method.Name[..^5] : Method.Name)}";
}

internal static class ApiOperations
{
    public static List<ApiOperation> All()
    {
        var list = new List<ApiOperation>();
        foreach (var api in GroupProperties())
        {
            foreach (var m in MethodsOf(api.PropertyType))
            {
                if (!ReturnsResult(m.ReturnType)) continue;
                var ps = m.GetParameters();
                if (ps.Length == 0 || ps[0].ParameterType != typeof(CallContext)) continue;
                var name = $"{api.Name}.{m.Name}";
                if (list.Any(o => o.Name == name)) name += "/" + ps.Length; // overloads
                var declaring = typeof(IGameApi).GetProperties().FirstOrDefault(p => p.PropertyType == m.DeclaringType);
                list.Add(new ApiOperation(name, api.Name, api, m, declaring?.Name ?? api.Name));
            }
        }
        return list;
    }

    /// <summary>The group properties of IGameApi (Events is subscriptions, not calls), without the obsolete aliases.</summary>
    public static IEnumerable<PropertyInfo> GroupProperties() =>
        typeof(IGameApi).GetProperties().Where(p => p.PropertyType != typeof(IGameEvents) && p.GetCustomAttribute<ObsoleteAttribute>() is null);

    /// <summary>Every group name a permission may start with, the obsolete aliases included (Party.Get, Bank.Deposit).</summary>
    public static IEnumerable<string> PermissionGroups() =>
        typeof(IGameApi).GetProperties().Where(p => p.PropertyType != typeof(IGameEvents)).Select(p => p.Name);

    /// <summary>The methods of an interface and of every interface it extends.</summary>
    public static IEnumerable<MethodInfo> MethodsOf(Type api) =>
        new[] { api }.Concat(api.GetInterfaces()).SelectMany(t => t.GetMethods());

    private static bool ReturnsResult(Type t)
    {
        if (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(Task<>) || t.GetGenericTypeDefinition() == typeof(ValueTask<>)))
            t = t.GetGenericArguments()[0];
        return t == typeof(ApiResult) || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(ApiResult<>));
    }
}
