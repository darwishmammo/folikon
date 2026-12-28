using System.Globalization;
using System.Text;

namespace Folikon;

/// <summary>Checks the addresses of links.</summary>
internal static class WebAddress
{
    /// <summary>The address as it belongs into the file. Anything that could run a program or open a file of the reader is refused.</summary>
    public static string Check(string address)
    {
        var trimmed = address.Trim();
        // These two have no host in the way of a website, and .NET would add slashes.
        if (trimmed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return EncodeMail(trimmed) ?? throw Refuse();
        if (trimmed.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) return trimmed.Any(char.IsAsciiDigit) ? Encode(string.Concat(trimmed.Where(c => !char.IsWhiteSpace(c)))) : throw Refuse();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) throw Refuse();
        if (trimmed.All(c => c is > ' ' and <= '~')) return trimmed;
        // The name of the host has its own way to write letters such as "ü".
        var user = uri.UserInfo.Length > 0 ? uri.UserInfo + "@" : "";
        var port = uri.IsDefaultPort ? "" : FormattableString.Invariant($":{uri.Port}");
        return $"{uri.Scheme}://{user}{uri.IdnHost}{port}{uri.PathAndQuery}{uri.Fragment}";

        DocumentException Refuse() => new($"A link cannot lead to '{address}'. {Suggest(trimmed)}");
    }

    /// <summary>An address such as "mailto:a@example.org,b@example.org?subject=Hello", or null if it is not one.</summary>
    private static string? EncodeMail(string address)
    {
        var (start, end) = (address.IndexOf(':', StringComparison.Ordinal) + 1, address.IndexOf('?', StringComparison.Ordinal));
        if (end < 0) end = address.Length;
        else if (string.IsNullOrWhiteSpace(address[start..end])) return address[..start] + Encode(address[end..]);
        var receivers = address[start..end].Split(',', StringSplitOptions.TrimEntries);
        try
        {
            for (var i = 0; i < receivers.Length; i++)
            {
                // Only what comes after the last @ is the name of a host.
                var host = receivers[i].LastIndexOf('@') + 1;
                if (host < 2 || host == receivers[i].Length) return null;
                receivers[i] = Encode(receivers[i][..host]) + (Ascii.IsValid(receivers[i].AsSpan(host)) ? receivers[i][host..] : new IdnMapping().GetAscii(receivers[i][host..]));
            }
        }
        catch (ArgumentException) { return null; }
        return address[..start] + string.Join(',', receivers) + Encode(address[end..]);
    }

    /// <summary>Writes letters that addresses cannot have as "%C3%BC". What is already written like this stays.</summary>
    private static string Encode(string text)
    {
        var result = new StringBuilder(text.Length);
        Span<byte> bytes = stackalloc byte[4];
        for (var i = 0; i < text.Length;)
        {
            Rune.DecodeFromUtf16(text.AsSpan(i), out var rune, out var length);
            var isKept = rune.Value is > ' ' and <= '~' && rune.Value is not ('%' or '"' or '<' or '>' or '\\' or '^' or '`' or '{' or '|' or '}')
                || rune.Value == '%' && i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2]);
            if (isKept) result.Append(text[i]);
            else
                foreach (var b in bytes[..rune.EncodeToUtf8(bytes)]) result.Append(CultureInfo.InvariantCulture, $"%{b:X2}");
            i += length;
        }
        return result.ToString();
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
