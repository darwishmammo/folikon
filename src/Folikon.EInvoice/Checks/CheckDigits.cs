namespace Folikon.EInvoice.Checks;

/// <summary>Digits that show typing mistakes, by ISO/IEC 7064.</summary>
internal static class CheckDigits
{
    /// <summary>The rest of dividing by 97. A number with right check digits has the rest 1.</summary>
    /// <param name="code">Digits and capital letters, which stand for the numbers from 10 (A) to 35 (Z).</param>
    public static int Mod97(string code)
    {
        var rest = 0;
        foreach (var c in code)
        {
            var value = char.IsAsciiDigit(c) ? c - '0' : c - 'A' + 10;
            rest = (rest * (value > 9 ? 100 : 10) + value) % 97;
        }
        return rest;
    }
}
