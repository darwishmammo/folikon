using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Folikon.Tests.Api;

/// <summary>
/// Programs depend on every public name, on the names of parameters and on default values. The text files next to this one
/// list them, so that none of them changes by accident.
/// </summary>
public class ApiTests
{
    private const string Approve = "FOLIKON_APPROVE_API";

    [Theory, InlineData("Folikon"), InlineData("Folikon.EInvoice")]
    public void The_api_is_the_approved_one(string package)
    {
        // The package Folikon consists of three assemblies.
        string[] assemblies = package == "Folikon" ? ["Folikon.Core", "Folikon.Layout", "Folikon"] : [package];
        var actual = string.Concat(assemblies.SelectMany(a => Assembly.Load(a).GetExportedTypes()).Where(t => !IsGenerated(t)).OrderBy(t => t.FullName, StringComparer.Ordinal).Select(Describe));
        var path = Path.Combine(Folder(), package + ".txt");
        if (Environment.GetEnvironmentVariable(Approve) == "1") File.WriteAllText(path, actual);

        var (was, now) = (Lines(File.Exists(path) ? File.ReadAllText(path) : ""), Lines(actual));
        var changes = was.Except(now).Select(l => "- " + l).Concat(now.Except(was).Select(l => "+ " + l)).ToList();
        Assert.True(changes.Count == 0, $"The public API of {package} has changed:\n{string.Join("\n", changes)}\n\nIf that is intended, run this test with the environment variable {Approve}=1 and look at the difference in {path}. After version 1.0, lines with a minus are only possible in a new main version.");

        static string[] Lines(string text)
        {
            var (type, lines) = ("", new List<string>());
            foreach (var line in text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line[0] != ' ') type = line;
                lines.Add(line[0] == ' ' ? $"{type}: {line.Trim()}" : line);
            }
            return [.. lines];
        }
    }

    [Fact]
    public void Operators_are_part_of_the_api() =>
        Assert.All(["op_Addition", "op_Subtraction", "op_Multiply", "op_Implicit"], name => Assert.Contains($" {name}(", File.ReadAllText(Path.Combine(Folder(), "Folikon.txt"))));

    /// <summary>With them, another property would be another constructor, and programs would have to be compiled again.</summary>
    [Fact]
    public void Results_cannot_be_created_or_taken_apart()
    {
        foreach (var type in new[] { typeof(Diagnostic), Assembly.Load("Folikon.EInvoice").GetType("Folikon.EInvoice.InvoiceProblem")! })
        {
            Assert.Empty(type.GetConstructors());
            Assert.Null(type.GetMethod("Deconstruct"));
            Assert.All(type.GetProperties(), p => Assert.Null(p.GetSetMethod()));
        }
    }

    private static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    private static bool IsGenerated(MemberInfo member) => member.Name.Contains('<', StringComparison.Ordinal) || member.DeclaringType is { } outer && IsGenerated(outer);

    private static string Describe(Type type)
    {
        var isRecord = type.GetMethod("<Clone>$") is not null;
        var kind = type.IsEnum ? "enum" : type.IsValueType ? "struct" : type.IsInterface ? "interface" : type.IsAbstract && type.IsSealed ? "static class"
            : $"{(type.IsAbstract ? "abstract " : type.IsSealed ? "sealed " : "")}{(isRecord ? "record" : "class")}";
        var text = new StringBuilder($"{kind} {type.Namespace}.{NameOf(type)}");
        if (type.BaseType is { } parent && parent != typeof(object) && parent != typeof(ValueType) && parent != typeof(Enum)) text.Append(" : ").Append(NameOf(parent));
        text.Append(Obsolete(type)).Append('\n');
        if (type.IsEnum)
        {
            foreach (var name in Enum.GetNames(type)) text.Append(CultureInfo.InvariantCulture, $"    {name} = {Convert.ToInt32(Enum.Parse(type, name), CultureInfo.InvariantCulture)}\n");
            return text.ToString();
        }
        var members = type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(m => !IsGenerated(m) && !IsUsual(m)).Select(Describe);
        foreach (var member in members.Where(m => m.Length > 0).Order(StringComparer.Ordinal)) text.Append("    ").Append(member).Append('\n');
        return text.ToString();

        // What every record has.
        bool IsUsual(MemberInfo member) => member is MethodInfo { IsSpecialName: true } method && !method.Name.StartsWith("op_", StringComparison.Ordinal) && !method.IsDefined(typeof(ExtensionAttribute)) && !type.IsDefined(typeof(ExtensionAttribute))
            || member is MethodInfo { Name: "Equals" or "GetHashCode" or "ToString" or "op_Equality" or "op_Inequality" };
    }

    private static string Describe(MemberInfo member)
    {
        var nullability = new NullabilityInfoContext();
        var text = member switch
        {
            ConstructorInfo c => $"new({Parameters(c)})",
            MethodInfo m => $"{(m.IsStatic ? "static " : "")}{(m.IsAbstract ? "abstract " : m.IsVirtual && !m.IsFinal ? "virtual " : "")}{Name(m.ReturnType, nullability.Create(m.ReturnParameter))} {m.Name}{(m.IsGenericMethod ? $"<{string.Join(", ", m.GetGenericArguments().Select(a => a.Name))}>" : "")}({Parameters(m)})",
            PropertyInfo p => $"{(p.GetMethod!.IsStatic ? "static " : "")}{Name(p.PropertyType, nullability.Create(p))} {p.Name} {{ get; {Setter(p)}}}",
            FieldInfo f => $"{(f.IsLiteral ? "const " : f.IsStatic ? "static " : "")}{Name(f.FieldType, nullability.Create(f))} {f.Name}",
            _ => "",
        };
        return text + Obsolete(member);

        string Parameters(MethodBase method) => string.Join(", ", method.GetParameters().Select(p =>
            $"{(p.IsDefined(typeof(ParamArrayAttribute)) || p.IsDefined(typeof(ParamCollectionAttribute)) ? "params " : "")}{Name(p.ParameterType, nullability.Create(p))} {p.Name}{(p.HasDefaultValue ? $" = {Value(p.DefaultValue)}" : "")}"));

        static string Setter(PropertyInfo property) => property.GetSetMethod() is not { } set ? ""
            : set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) ? $"{(property.IsDefined(typeof(RequiredMemberAttribute)) ? "required " : "")}init; " : "set; ";

        static string Value(object? value) => value switch { null => "default", string s => $"\"{s}\"", bool b => b ? "true" : "false", IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => value.ToString()! };
    }

    /// <summary>The compiler also marks the constructors of types with required members, to keep older compilers away.</summary>
    private static string Obsolete(MemberInfo member) =>
        member.IsDefined(typeof(ObsoleteAttribute)) && !(member is ConstructorInfo { DeclaringType: { } type } && HasRequired(type)) ? " [obsolete]" : "";

    private static bool HasRequired(Type type) => type.IsDefined(typeof(RequiredMemberAttribute)) || type.BaseType is { } parent && HasRequired(parent);

    /// <summary>The name of a type with question marks where null is possible.</summary>
    private static string Name(Type type, NullabilityInfo nullability)
    {
        if (type.IsByRef) return $"out {Name(type.GetElementType()!, nullability)}";
        if (type.IsGenericParameter) return type.Name;
        if (Nullable.GetUnderlyingType(type) is { } value) return NameOf(value) + "?";
        var arguments = nullability.GenericTypeArguments;
        var name = type.IsArray ? Name(type.GetElementType()!, nullability.ElementType!) + "[]"
            : type.IsGenericType && arguments.Length > 0 ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select((a, i) => Name(a, arguments[i])))}>" : NameOf(type);
        return name + (!type.IsValueType && (nullability.ReadState == NullabilityState.Nullable || nullability.WriteState == NullabilityState.Nullable) ? "?" : "");
    }

    private static string NameOf(Type type) => type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(NameOf))}>" : type.Name switch
    {
        "String" => "string", "Int32" => "int", "Double" => "double", "Decimal" => "decimal", "Boolean" => "bool", "Void" => "void", "Byte" => "byte", "Object" => "object", var name => name,
    };
}
