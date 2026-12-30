using System.Reflection;
using System.Runtime.CompilerServices;
using Folikon.EInvoice;

namespace Folikon.Tests.Api;

/// <summary>
/// A null where none is allowed is an error at once, and the message names the value. Otherwise it only shows when the document
/// is saved, far away from the mistake. These tests find every public member by themselves, also new ones.
/// </summary>
public class NullTests
{
    /// <summary>One value that must not be null: of a method, a constructor or a property.</summary>
    /// <param name="Title">For the message, such as "FontFamily.FromFiles(regular)".</param>
    /// <param name="Name">What the error must name.</param>
    /// <param name="Call">Passes this value, and suitable ones for all others.</param>
    private sealed record Place(string Title, string Name, Type Type, NullabilityInfo Nullability, Func<object?, object?> Call);

    private static readonly string Logo = Path.Combine(AppContext.BaseDirectory, "sample-logo.png");

    private static readonly Dictionary<Type, object> Builders = CreateBuilders();

    [Fact]
    public void Null_is_an_error_that_names_the_value() =>
        AssertErrors(Places().Where(p => p.Nullability.WriteState == NullabilityState.NotNull).Select(p => (p.Title, p.Name, (Func<object?>)(() => p.Call(null)))), atLeast: 100);

    [Fact]
    public void Null_in_a_list_is_an_error_that_names_the_value() =>
        AssertErrors(from place in Places()
                     let item = ItemType(place)
                     where item is not null
                     let list = Array.CreateInstance(item, 2)
                     select ($"{place.Title} with a null in it", $"{place.Name}[0]", (Func<object?>)(() => place.Call(list))), atLeast: 15);

    private static void AssertErrors(IEnumerable<(string Title, string Name, Func<object?> Call)> calls, int atLeast)
    {
        var all = calls.ToList();
        var wrong = new List<string>();
        foreach (var (title, name, call) in all)
        {
            // Methods with Task report errors when they are awaited.
            var error = Record.Exception(() => { if (call() is Task task) task.GetAwaiter().GetResult(); });
            while (error is TargetInvocationException { InnerException: { } inner }) error = inner;
            if (error is not ArgumentNullException missing) wrong.Add($"{title}: {error?.GetType().Name ?? "no error"}");
            // A constructor can name the property that it sets.
            else if (!name.Equals(missing.ParamName, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{title}: the error names '{missing.ParamName}' instead of '{name}'");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {all.Count}:\n{string.Join("\n", wrong)}");
        Assert.True(all.Count >= atLeast, $"Only {all.Count} places were found.");
    }

    /// <summary>The type of the items if this is a list whose items must not be null.</summary>
    private static Type? ItemType(Place place)
    {
        var item = place.Type.IsArray ? place.Nullability.ElementType : place.Type.IsGenericType && place.Type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>) ? place.Nullability.GenericTypeArguments[0] : null;
        return item is { Type.IsValueType: false, ReadState: NullabilityState.NotNull } ? item.Type : null;
    }

    private static IEnumerable<Place> Places()
    {
        string[] assemblies = ["Folikon.Core", "Folikon.Layout", "Folikon", "Folikon.EInvoice"];
        var types = assemblies.SelectMany(a => Assembly.Load(a).GetExportedTypes()).Where(t => !t.IsEnum && !t.IsSubclassOf(typeof(Exception)))
            .Select(t => t.IsGenericTypeDefinition ? t.MakeGenericType(typeof(string)) : t);
        return types.SelectMany(PlacesOf);
    }

    private static IEnumerable<Place> PlacesOf(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var nullability = new NullabilityInfoContext();
        var name = type.Name.Split('`')[0];
        foreach (var constructor in type.GetConstructors())
            foreach (var place in PlacesIn(constructor, $"new {name}", arguments => constructor.Invoke(arguments)))
                yield return place;
        foreach (var found in type.GetMethods(all).Where(m => !m.IsSpecialName && !m.Name.Contains('<', StringComparison.Ordinal) && m.Name is not ("Equals" or "Deconstruct")))
        {
            var method = found.IsGenericMethodDefinition ? found.MakeGenericMethod(typeof(string)) : found;
            foreach (var place in PlacesIn(method, $"{name}.{method.Name}", arguments => method.Invoke(method.IsStatic ? null : Instance(type), arguments)))
                yield return place;
        }
        foreach (var property in type.GetProperties(all).Where(p => p.GetSetMethod() is not null && !p.PropertyType.IsValueType))
        {
            // An abstract class is tested with one that is made of it.
            var owner = type.IsAbstract ? type.Assembly.GetExportedTypes().First(t => t.IsSubclassOf(type)) : type;
            yield return new($"{name}.{property.Name}", property.Name, property.PropertyType, nullability.Create(property), value =>
            {
                property.SetValue(Instance(owner), value);
                return null;
            });
        }

        IEnumerable<Place> PlacesIn(MethodBase method, string title, Func<object?[], object?> call) =>
            from parameter in method.GetParameters()
            where !parameter.ParameterType.IsValueType && !parameter.IsOut && !IsExplained(parameter)
            select new Place($"{title}({parameter.Name})", parameter.Name!, parameter.ParameterType, nullability.Create(parameter), value =>
                call([.. method.GetParameters().Select(p => p.Position == parameter.Position ? value : Suitable(p))]));
    }

    /// <summary>A null that has a meaning, or an error that explains more than "null".</summary>
    private static bool IsExplained(ParameterInfo parameter) =>
        parameter.Name == "values" && parameter.IsDefined(typeof(ParamArrayAttribute)) // Total("Sum", null) is a row with an empty cell.
        || parameter is { Name: "alt", Member.Name: nameof(ContainerBuilder.Image) }; // The error says why an image needs a description.

    private static object Instance(Type type) => Builders.TryGetValue(type, out var builder) ? builder : Suitable(type, type.Name);

    private static object? Suitable(ParameterInfo parameter) => parameter.HasDefaultValue ? parameter.DefaultValue : Suitable(parameter.ParameterType, parameter.Name!);

    private static object Suitable(Type type, string name)
    {
        if (type == typeof(string)) return name switch { "culture" or "Culture" => "en-GB", "currency" => "EUR", "Country" => "DE", "LastDigits" => "1234", "format" => "{0} of {1}", "address" => "https://example.com", "path" or "regular" => Logo, _ => "x" };
        if (type == typeof(decimal) || type == typeof(double) || type == typeof(int)) return Convert.ChangeType(1, type, null);
        if (type.IsArray) return Array.CreateInstance(type.GetElementType()!, 0);
        if (type.IsGenericType && type.GetGenericTypeDefinition() is var generic && (generic == typeof(IReadOnlyList<>) || generic == typeof(IEnumerable<>))) return Array.CreateInstance(type.GetGenericArguments()[0], 0);
        if (type.IsSubclassOf(typeof(Delegate)))
        {
            var invoke = type.GetMethod("Invoke")!;
            var parameters = invoke.GetParameters().Select(p => System.Linq.Expressions.Expression.Parameter(p.ParameterType)).ToArray();
            return System.Linq.Expressions.Expression.Lambda(type, System.Linq.Expressions.Expression.Default(invoke.ReturnType), parameters).Compile();
        }
        if (Builders.TryGetValue(type, out var builder)) return builder;
        if (type == typeof(Stream)) return new MemoryStream();
        // The simplest factory or constructor. Members that are required are not needed here.
        if (type.GetProperties(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(p => p.PropertyType == type) is { } ready) return ready.GetValue(null)!;
        if (type.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(m => m.ReturnType == type && !m.IsSpecialName) is { } factory) return factory.Invoke(null, [.. factory.GetParameters().Select(Suitable)])!;
        if (type.IsValueType) return Activator.CreateInstance(type)!;
        if (type.GetConstructors().FirstOrDefault() is { } constructor) return constructor.Invoke([.. constructor.GetParameters().Select(Suitable)]);
        return RuntimeHelpers.GetUninitializedObject(type);
    }

    private static Dictionary<Type, object> CreateBuilders()
    {
        var found = new Dictionary<Type, object>();
        found[typeof(ImageSource)] = ImageSource.FromFile(Logo);
        found[typeof(Invoice)] = new Invoice
        {
            Number = "1", Date = new(2027, 1, 4), DeliveryDate = new(2027, 1, 4), Culture = "en-IE",
            Seller = new() { Name = "Seller", Address = new("Road 1", "D01", "Dublin", "IE"), VatId = "IE1234567FA" },
            Buyer = new() { Name = "Buyer", Address = new("Road 2", "D02", "Dublin", "IE") },
            Lines = [new("Bolt", 2, Unit.Piece, 1.5m, Vat.Standard(0.23m))],
            Payment = new() { DueDate = new(2027, 2, 4) },
        };
        found[typeof(PdfDocument)] = Pdf.Create(doc =>
        {
            Keep(doc);
            doc.Title("Null").Culture("en-GB");
            doc.Header(Keep);
            Keep(doc.Format);
            Keep(doc.Heading("One"));
            Keep(doc.Paragraph(t => { Keep(t); t.Text("x"); }));
            Keep(doc.Box(c => c.Paragraph("x")));
            Keep(doc.Line());
            Keep(doc.TableOfContents());
            Keep(doc.Image((ImageSource)found[typeof(ImageSource)], "x"));
            Keep(doc.List(l => { Keep(l); l.Item("x"); }));
            Keep(doc.Row(r => { Keep(r); Keep(r.Item(c => c.Paragraph("x"))); }));
            Keep(doc.Table(t => { Keep(t); t.Columns(ColumnSize.Fit); Keep(t.Row(r => Keep(r.Cell("x")))); }));
            Keep(doc.Table(new[] { "x" }, t => { Keep(t); Keep(t.Column("x", x => x)); Keep(t.Total("x")); }));
            Keep(doc.Section(s => { Keep(s); s.Paragraph("x"); }));
        });
        return found;

        void Keep(object builder) => found[builder.GetType()] = builder;
    }
}
