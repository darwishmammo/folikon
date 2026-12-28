namespace Folikon;

/// <summary>Checks the addresses of links.</summary>
internal static class WebAddress
{
    private static readonly string[] Allowed = ["https", "http", "mailto", "tel"];

    /// <summary>The address as it belongs into the file. Anything that could run a program or open a file of the reader is refused.</summary>
    public static string Check(string address)
    {
        var trimmed = address.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || !Allowed.Contains(uri.Scheme, StringComparer.Ordinal))
            throw new DocumentException($"A link cannot lead to '{address}'. {Suggest(trimmed)}");
        if (trimmed.All(c => c is > ' ' and <= '~') || uri.Host.Length == 0) return trimmed;
        // The name of the host has its own way to write letters such as "ü".
        var user = uri.UserInfo.Length > 0 ? uri.UserInfo + "@" : "";
        var port = uri.IsDefaultPort ? "" : FormattableString.Invariant($":{uri.Port}");
        return $"{uri.Scheme}://{user}{uri.IdnHost}{port}{uri.PathAndQuery}{uri.Fragment}";
    }

    private static string Suggest(string address)
    {
        const string rule = "Use an address that starts with https:, http:, mailto: or tel:";
        if (address.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return $"{rule}, here 'https://{address}'.";
        var at = address.IndexOf('@', StringComparison.Ordinal);
        if (at > 0 && !address.AsSpan().ContainsAny(" :/")) return $"{rule}, here 'mailto:{address}'.";
        return $"{rule}. For a place in the same document, use LinkTo.";
    }
}
