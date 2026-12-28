namespace Folikon.Core.Objects;

/// <summary>A value in a PDF file. A later reader will produce the same types.</summary>
internal abstract class PdfObject
{
    internal abstract void WriteTo(PdfOutput output);
}

internal sealed class PdfNull : PdfObject
{
    public static readonly PdfNull Instance = new();

    private PdfNull() { }

    internal override void WriteTo(PdfOutput output) => output.WriteToken("null");
}

internal sealed class PdfBoolean(bool value) : PdfObject
{
    public bool Value => value;

    internal override void WriteTo(PdfOutput output) => output.WriteToken(value ? "true" : "false");
}

/// <summary>A reference to an indirect object. Folikon only writes generation 0.</summary>
internal sealed class PdfReference(int number) : PdfObject
{
    public int Number => number;

    internal override void WriteTo(PdfOutput output)
    {
        output.WriteInteger(number);
        output.WriteBytes(" 0 R"u8);
    }
}
