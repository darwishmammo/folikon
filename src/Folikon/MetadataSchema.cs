namespace Folikon;

/// <summary>
/// Metadata that another standard asks for, such as the one for electronic invoices. It is written together
/// with its own description, because archived documents have to explain everything they contain.
/// </summary>
/// <param name="Name">What the metadata is called.</param>
/// <param name="NamespaceUri">The name that identifies it, as the other standard gives it.</param>
/// <param name="Prefix">The short name in front of its properties, such as "fx".</param>
/// <param name="Properties">The properties.</param>
public sealed record MetadataSchema(string Name, string NamespaceUri, string Prefix, IReadOnlyList<MetadataProperty> Properties)
{
    /// <summary>What the metadata is called.</summary>
    public string Name { get; init => field = Given.NotNull(value); } = Given.NotNull(Name);

    /// <summary>The name that identifies it, as the other standard gives it.</summary>
    public string NamespaceUri { get; init => field = Given.NotNull(value); } = Given.NotNull(NamespaceUri);

    /// <summary>The short name in front of its properties, such as "fx".</summary>
    public string Prefix { get; init => field = Given.NotNull(value); } = Given.NotNull(Prefix);

    /// <summary>The properties.</summary>
    public IReadOnlyList<MetadataProperty> Properties { get; init => field = Given.List(value); } = Given.List(Properties);
}

/// <summary>A property of a <see cref="MetadataSchema"/>.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Value">Its value.</param>
/// <param name="Description">What it means.</param>
public sealed record MetadataProperty(string Name, string Value, string Description)
{
    /// <summary>Its name.</summary>
    public string Name { get; init => field = Given.NotNull(value); } = Given.NotNull(Name);

    /// <summary>Its value.</summary>
    public string Value { get; init => field = Given.NotNull(value); } = Given.NotNull(Value);

    /// <summary>What it means.</summary>
    public string Description { get; init => field = Given.NotNull(value); } = Given.NotNull(Description);
}
