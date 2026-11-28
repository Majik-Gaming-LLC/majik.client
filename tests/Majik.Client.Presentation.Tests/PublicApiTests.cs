using System.Reflection;

namespace Majik.Client.Presentation.Tests;

/// <summary>
/// Plan global constraint: no type from <c>Majik.Core</c> (or the bot) other than the
/// <c>Majik.Core.Api</c> DTOs/commands may appear in the presentation layer's public API, and no
/// UI toolkit at all.
/// </summary>
public class PublicApiTests
{
    private static readonly string[] Forbidden = ["Majik.Core", "Majik.Bot", "GodotSharp", "Godot"];

    [Fact]
    public void PublicApi_ExposesNoEngineOrUiToolkitTypes()
    {
        var assembly = typeof(AssemblyMarker).Assembly;
        var offenders = new List<string>();
        foreach (var type in assembly.GetExportedTypes())
        {
            foreach (var used in SignatureTypes(type).SelectMany(Expand))
            {
                var name = used.Assembly.GetName().Name!;
                if (Forbidden.Contains(name)) offenders.Add($"{type.FullName} uses {used.FullName} ({name})");
            }
        }
        offenders.Should().BeEmpty();
        assembly.GetReferencedAssemblies().Select(a => a.Name).Should().NotContain(n => n!.StartsWith("Godot"));
    }

    /// <summary>A type plus its element and generic argument types, recursively.</summary>
    private static IEnumerable<Type> Expand(Type t)
    {
        yield return t;
        if (t.HasElementType)
            foreach (var e in Expand(t.GetElementType()!)) yield return e;
        if (t.IsGenericType)
            foreach (var a in t.GetGenericArguments().SelectMany(Expand)) yield return a;
    }

    private static IEnumerable<Type> SignatureTypes(Type type)
    {
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        if (type.BaseType != null) yield return type.BaseType;
        foreach (var i in type.GetInterfaces()) yield return i;
        foreach (var m in type.GetMembers(Public))
        {
            switch (m)
            {
                case PropertyInfo p: yield return p.PropertyType; break;
                case FieldInfo f: yield return f.FieldType; break;
                case EventInfo e: yield return e.EventHandlerType!; break;
                case MethodBase mb:
                    if (mb is MethodInfo mi) yield return mi.ReturnType;
                    foreach (var p in mb.GetParameters()) yield return p.ParameterType;
                    break;
            }
        }
    }
}