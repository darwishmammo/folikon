using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>Reads path data such as "M10 20h5v5z".</summary>
internal static class SvgPath
{
    /// <summary>For one picture. Together with the other limits, it keeps every picture below 5 seconds and 100 MB.</summary>
    public const int MaxPoints = 2_000_000;

    /// <summary>The path up to the first mistake, which is what the standard asks for.</summary>
    public static VectorPath Read(string? data)
    {
        var path = new VectorPath();
        var scanner = new SvgScanner(data);
        var (command, previous) = ('\0', '\0');
        // The last control point, which smooth curves continue.
        var control = default(Point);
        Span<double> v = stackalloc double[7];

        for (scanner.SkipSpaces(); !scanner.IsAtEnd; scanner.SkipSpaces())
        {
            if (char.IsAsciiLetter(scanner.Current))
            {
                command = scanner.Current;
                scanner.Advance();
            }
            // Without a letter, the last command goes on. After a move, it draws lines.
            else if (command is '\0' or 'Z' or 'z') return path;
            else if (previous != '\0')
            {
                if (command is 'M' or 'm') command = command == 'M' ? 'L' : 'l';
                if (scanner.Current == ',')
                {
                    scanner.Advance();
                    scanner.SkipSpaces();
                }
            }

            var kind = char.ToUpperInvariant(command);
            if (previous == '\0' && kind != 'M') return path;
            var count = kind switch { 'M' or 'L' or 'T' => 2, 'H' or 'V' => 1, 'C' => 6, 'S' or 'Q' => 4, 'A' => 7, 'Z' => 0, _ => -1 };
            if (count < 0 || !ReadNumbers(ref scanner, v[..count], hasFlags: kind == 'A')) return path;

            var start = path.Current;
            var (x, y) = char.IsLower(command) ? (start.X, start.Y) : (0, 0);
            switch (kind)
            {
                case 'M': path.MoveTo(new(x + v[0], y + v[1])); break;
                case 'L': path.LineTo(new(x + v[0], y + v[1])); break;
                case 'H': path.LineTo(new(x + v[0], start.Y)); break;
                case 'V': path.LineTo(new(start.X, y + v[0])); break;
                case 'C':
                    path.CurveTo(new(x + v[0], y + v[1]), control = new(x + v[2], y + v[3]), new(x + v[4], y + v[5]));
                    break;
                case 'S':
                    var first = previous is 'C' or 'S' ? Mirror(control, start) : start;
                    path.CurveTo(first, control = new(x + v[0], y + v[1]), new(x + v[2], y + v[3]));
                    break;
                case 'Q':
                    path.QuadraticTo(control = new(x + v[0], y + v[1]), new(x + v[2], y + v[3]));
                    break;
                case 'T':
                    control = previous is 'Q' or 'T' ? Mirror(control, start) : start;
                    path.QuadraticTo(control, new(x + v[0], y + v[1]));
                    break;
                case 'A': path.ArcTo(v[0], v[1], v[2], v[3] != 0, v[4] != 0, new(x + v[5], y + v[6])); break;
                case 'Z': path.Close(); break;
            }
            previous = kind;
            CheckCount(path.Points.Count);
        }
        return path;

        static Point Mirror(Point point, Point center) => new(2 * center.X - point.X, 2 * center.Y - point.Y);
    }

    public static void CheckCount(int points)
    {
        if (points > MaxPoints) throw new ImageException("The SVG picture has more than 2 million points, counting those that are repeated. Use a picture with fewer details, or a PNG.");
    }

    /// <summary>Reads the points of a polygon. A coordinate without a partner is left out.</summary>
    public static VectorPath ReadPoints(string? points, bool isClosed)
    {
        var path = new VectorPath();
        var scanner = new SvgScanner(points);
        for (scanner.SkipSpaces(); scanner.TryReadNumber(out var x) && scanner.SkipSeparator() && scanner.TryReadNumber(out var y);)
        {
            if (path.IsEmpty) path.MoveTo(new(x, y));
            else path.LineTo(new(x, y));
            CheckCount(path.Points.Count);
            if (!scanner.SkipSeparator()) break;
        }
        if (path.Points.Count < 2) return new();
        if (isClosed) path.Close();
        return path;
    }

    private static bool ReadNumbers(ref SvgScanner scanner, scoped Span<double> values, bool hasFlags)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (i == 0) scanner.SkipSpaces();
            else if (!scanner.SkipSeparator()) return false;
            // The two flags of an arc are a single digit each, and nothing has to follow them.
            if (hasFlags && i is 3 or 4)
            {
                if (scanner.IsAtEnd || scanner.Current is not ('0' or '1')) return false;
                values[i] = scanner.Current - '0';
                scanner.Advance();
            }
            else if (!scanner.TryReadNumber(out values[i])) return false;
        }
        return true;
    }
}
