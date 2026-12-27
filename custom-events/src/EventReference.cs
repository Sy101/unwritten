using System;
using System.Linq;
using System.Reflection;
using Verse;

namespace Unwritten;

public static class EventReference
{
    private const BindingFlags Shown = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static string TypeList => string.Join(", ", Allowed.GameTypes.Select(name => name[(name.LastIndexOf('.') + 1)..].Split('`')[0].Replace('/', '.')).Distinct());

    public static string Look(string query)
    {
        const int Max = 6000;
        query = Text.Clean(query, 80);
        string[] parts = query.Split(':', 2);
        string name = parts[0].Trim();
        string result = parts.Length == 2 ? Names(name, parts[1].Trim()) : Members(name);
        return $"--- {query} ---\n{(result.Length > Max ? result[..Max] + "\n(more left out)" : result)}";
    }

    private static Type Find(string name) =>
        name == nameof(StoryEvent) ? typeof(StoryEvent) : Allowed.GameTypes.Where(full => full.Split('.', '/')[^1].Split('`')[0].Equals(name.Split('.')[^1], StringComparison.OrdinalIgnoreCase))
            .Select(full => typeof(Thing).Assembly.GetType(full.Replace('/', '+'))).FirstOrDefault(type => type != null);

    private static string Names(string kind, string words)
    {
        var type = GenTypes.GetTypeInAnyAssembly(kind) ?? GenTypes.GetTypeInAnyAssembly("RimWorld." + kind);
        if (type == null || !typeof(Def).IsAssignableFrom(type)) return "not a kind of definition";
        var wanted = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = GenDefDatabase.GetAllDefsInDatabaseForDef(type)
            .Select(def => (def, score: wanted.Sum(word => Math.Max(Text.Likeness(def.defName, word), Text.Likeness(def.label, word)) is var like && like > 0.5f ? like : 0)))
            .Where(pair => wanted.Length == 0 || pair.score > 0).OrderByDescending(pair => pair.score).Take(40).Select(pair => $"{pair.def.defName} ({Text.Clean(pair.def.label, 40)})").ToList();
        return found.Count > 0 ? string.Join(", ", found) : "nothing found";
    }

    private static string Members(string name)
    {
        var type = Find(name);
        if (type == null) return "not an allowed type";
        string full = type.FullName.Replace('+', '/');
        bool Fine(MemberInfo member) => member.GetCustomAttribute<ObsoleteAttribute>() == null && !Allowed.Names.Contains($"-{full}.{member.Name}") && !Allowed.Names.Contains("-*." + member.Name);
        string[] lines =
        [
            Short(type) + (type.BaseType is { } parent && parent != typeof(object) ? " : " + Short(parent) : ""),
            .. type.GetConstructors(Shown).Where(made => made.GetParameters().Length > 0 && Fine(made)).Select(made => $"new {Short(type)}({Parameters(made)})"),
            .. type.GetFields(Shown).Where(Fine).Select(field => $"{(field.IsStatic ? "static " : "")}{Short(field.FieldType)} {field.Name}"),
            .. type.GetProperties(Shown).Where(Fine).Select(property => $"{(property.GetAccessors()[0].IsStatic ? "static " : "")}{Short(property.PropertyType)} {property.Name} {{ {(property.GetGetMethod() != null ? "get; " : "")}{(property.GetSetMethod() != null ? "set; " : "")}}}"),
            .. type.GetMethods(Shown).Where(method => !method.IsSpecialName && Fine(method) && method.GetBaseDefinition() == method)
                .Select(method => $"{(method.IsStatic ? "static " : "")}{Short(method.ReturnType)} {method.Name}{(method.IsGenericMethod ? $"<{string.Join(", ", method.GetGenericArguments().Select(Short))}>" : "")}({Parameters(method)})"),
        ];
        return string.Join("\n", lines) + "\n";
    }

    private static string Parameters(MethodBase method) => string.Join(", ", method.GetParameters().Select(one =>
        $"{(one.IsOut ? "out " : one.ParameterType.IsByRef ? "ref " : "")}{Short(one.ParameterType)} {one.Name}{(one.HasDefaultValue ? " = " + (one.DefaultValue ?? "default") : "")}"));

    private static string Short(Type type)
    {
        if (type.IsByRef) return Short(type.GetElementType());
        if (type.IsArray) return Short(type.GetElementType()) + "[]";
        if (Nullable.GetUnderlyingType(type) is { } inner) return Short(inner) + "?";
        string name = type.Name switch { "Int32" => "int", "Single" => "float", "Boolean" => "bool", "String" => "string", "Void" => "void", _ => type.Name.Split('`')[0] };
        if (type.IsNested && !type.IsGenericParameter) name = Short(type.DeclaringType) + "." + name;
        return type.IsGenericType ? $"{name}<{string.Join(", ", type.GetGenericArguments().Select(Short))}>" : name;
    }
}
