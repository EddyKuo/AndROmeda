// Which members of a set of types name a type from forbidden namespaces, looking inside generic arguments, arrays,
// pointers and by-ref types (List<Core.X>, Task<Core.X[]>, Func<Core.X, int>), in methods, constructors, properties,
// fields, events and the base types and interfaces (code review §4.3 C3, Wave 1 Step 5).
using System.Reflection;

namespace RoServer.Architecture.Tests;

internal static class TypeLeaks
{
    public static List<string> Find(IEnumerable<Type> types, bool publicOnly, Func<string, bool> forbidden)
    {
        var flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly | BindingFlags.Public;
        if (!publicOnly) flags |= BindingFlags.NonPublic;
        var leaks = new List<string>();
        foreach (var t in types)
        {
            if (t.BaseType is { } b && Names(b, forbidden)) leaks.Add($"{t.FullName} : {b}");
            foreach (var i in t.GetInterfaces().Where(i => Names(i, forbidden))) leaks.Add($"{t.FullName} : {i}");
            foreach (var m in t.GetMembers(flags))
            {
                var used = m switch
                {
                    MethodInfo mi => mi.GetParameters().Select(p => p.ParameterType).Append(mi.ReturnType).Concat(mi.IsGenericMethodDefinition ? mi.GetGenericArguments() : []),
                    ConstructorInfo ci => ci.GetParameters().Select(p => p.ParameterType),
                    PropertyInfo pi => [pi.PropertyType],
                    FieldInfo fi => [fi.FieldType],
                    EventInfo ei => ei.EventHandlerType is { } h ? [h] : [],
                    _ => [],
                };
                if (used.Any(u => Names(u, forbidden))) leaks.Add($"{t.FullName}.{m.Name}");
            }
        }
        return leaks;
    }

    /// <summary>Whether t, or any type it is built from, lives in a forbidden namespace.</summary>
    public static bool Names(Type t, Func<string, bool> forbidden) => Names(t, forbidden, []);

    private static bool Names(Type t, Func<string, bool> forbidden, HashSet<Type> seen)
    {
        if (!seen.Add(t)) return false;
        if (t.HasElementType) return Names(t.GetElementType()!, forbidden, seen); // T[], T*, ref T
        if (t.IsGenericParameter) return t.GetGenericParameterConstraints().Any(c => Names(c, forbidden, seen));
        if (t.Namespace is { } ns && forbidden(ns)) return true;
        return t.IsGenericType && t.GetGenericArguments().Any(a => Names(a, forbidden, seen));
    }
}
