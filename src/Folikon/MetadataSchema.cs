namespace Folikon;

/// <summary>
/// Metadata that another standard asks for, such as the one for electronic invoices. It is written together
/// with its own description, because archived documents have to explain everything they contain.
/// </summary>
/// <param name="Name">What the metadata is called.</param>
/// <param name="NamespaceUri">The name that identifies it, as the other standard gives it.</param>
/// <param name="Prefix">The short name in front of its properties, such as "fx".</param>
/// <param name="Properties">The properties.</param>
public sealed record MetadataSchema(string Name, string NamespaceUri, string Prefix, IReadOnlyList<MetadataProperty> Properties);

/// <summary>A property of a <see cref="MetadataSchema"/>.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Value">Its value.</param>
/// <param name="Description">What it means.</param>
public sealed record MetadataProperty(string Name, string Value, string Description);
