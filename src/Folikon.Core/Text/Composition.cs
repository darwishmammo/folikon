namespace Folikon.Core.Text;

/// <summary>
/// Joins and splits accented letters. .NET's own string.Normalize does nothing on systems without
/// culture data, such as Alpine Linux images, so Folikon brings the few tables it needs.
/// </summary>
internal static class Composition
{
    public static bool TryCompose(int first, int second, out int composed)
    {
        var table = UnicodeData.Compositions;
        int low = 0, high = table.Length / 3 - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var row = table.Slice(middle * 3, 3);
            var order = first != row[0] ? first.CompareTo(row[0]) : second.CompareTo(row[1]);
            if (order == 0)
            {
                composed = row[2];
                return true;
            }
            if (order < 0) high = middle - 1;
            else low = middle + 1;
        }
        composed = 0;
        return false;
    }

    /// <summary>Splits a character once. The second part is 0 if it only maps to another character.</summary>
    public static bool TryDecompose(int codePoint, out int first, out int second)
    {
        var table = UnicodeData.Decompositions;
        int low = 0, high = table.Length / 3 - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var row = table.Slice(middle * 3, 3);
            if (codePoint == row[0])
            {
                (first, second) = (row[1], row[2]);
                return true;
            }
            if (codePoint < row[0]) high = middle - 1;
            else low = middle + 1;
        }
        (first, second) = (0, 0);
        return false;
    }

    /// <summary>The canonical combining class, which decides the order of several accents on one letter.</summary>
    public static int CombiningClass(int codePoint)
    {
        var row = ScriptClassifier.FindRange(UnicodeData.CombiningClasses, 3, codePoint);
        return row < 0 ? 0 : UnicodeData.CombiningClasses[row + 2];
    }
}
