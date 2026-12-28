using System.Text;

namespace Folikon.Core.Objects;

internal sealed class PdfName(string value) : PdfObject
{
    public string Value => value;

    internal override void WriteTo(PdfOutput output) => output.WriteToken(Escape(value));

    internal static string Escape(string name)
    {
        var text = new StringBuilder("/", name.Length + 1);
        foreach (var b in Encoding.UTF8.GetBytes(name))
        {
            if (b is > (byte)' ' and < 127 && b != '#' && PdfOutput.IsRegular(b)) text.Append((char)b);
            else text.Append('#').Append(Convert.ToHexString([b]));
        }
        return text.ToString();
    }
}

internal sealed class PdfString : PdfObject
{
    /// <summary>The longest string PDF/A allows, in bytes.</summary>
    public const int MaxSize = 32_767;

    private readonly string _token;

    private PdfString(string token) => _token = token;

    /// <summary>Text for people to read: plain ASCII when possible, otherwise UTF-16.</summary>
    public static PdfString FromText(string text)
    {
        if (!IsPlain(text))
            return new("<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">");

        var token = new StringBuilder("(");
        foreach (var c in text)
        {
            token.Append(c switch
            {
                '(' or ')' or '\\' => "\\" + c,
                '\r' => "\\r",
                '\n' => "\\n",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        }
        return new(token.Append(')').ToString());
    }

    /// <summary>The number of bytes the text takes in the file.</summary>
    public static int SizeOf(string text) => IsPlain(text) ? text.Length : 2 + 2 * text.Length;

    /// <summary>Refuses text that PDF/A does not allow.</summary>
    /// <param name="text">The text.</param>
    /// <param name="what">What it is, such as "title".</param>
    public static void CheckSize(string text, string what)
    {
        if (SizeOf(text) > MaxSize)
            throw new DocumentException($"The {what} is too long: it has {text.Length} characters and begins with '{text[..40]}'. The archiving standard allows 32,767 bytes.");
    }

    /// <summary>The beginning of a text that may be too long for its purpose.</summary>
    public static string Shorten(string text, int length)
    {
        if (text.Length <= length) return text;
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)] + "…";
    }

    /// <summary>The bytes that readers compare when they look for a name.</summary>
    public static byte[] BytesOf(string text) => IsPlain(text) ? Encoding.ASCII.GetBytes(text) : [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)];

    private static bool IsPlain(string text) => text.All(c => c is '\r' or '\n' or '\t' or (>= ' ' and <= '~'));

    public static PdfString FromBytes(ReadOnlySpan<byte> bytes) => new("<" + Convert.ToHexString(bytes) + ">");

    internal override void WriteTo(PdfOutput output) => output.WriteToken(_token);
}
