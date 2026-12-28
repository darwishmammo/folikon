using System.Collections.Frozen;
using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

internal enum SvgUnit { None, Percent, FontSize, RootFontSize, ViewWidth, ViewHeight, ViewSmaller, ViewLarger }

/// <summary>A length. All fixed units are already pixels.</summary>
internal readonly record struct SvgLength(double Value, SvgUnit Unit);

/// <summary>Goes through a text that contains numbers.</summary>
internal ref struct SvgScanner(ReadOnlySpan<char> text)
{
    private readonly ReadOnlySpan<char> _text = text;
    private int _position;

    public readonly bool IsAtEnd => _position >= _text.Length;

    public readonly char Current => _text[_position];

    public readonly ReadOnlySpan<char> Rest => _text[_position..];

    public void Advance(int count = 1) => _position += count;

    public void SkipSpaces()
    {
        while (_position < _text.Length && IsSpace(_text[_position])) _position++;
    }

    /// <summary>Skips spaces and at most one comma. Returns false if there is a second comma.</summary>
    public bool SkipSeparator()
    {
        SkipSpaces();
        if (_position >= _text.Length || _text[_position] != ',') return true;
        _position++;
        SkipSpaces();
        return _position >= _text.Length || _text[_position] != ',';
    }

    /// <summary>Reads a number such as "-.5e-3". It ends where the next one could begin: "1.5.5" is two numbers.</summary>
    public bool TryReadNumber(out double value)
    {
        int start = _position, i = start;
        if (i < _text.Length && _text[i] is '+' or '-') i++;
        var digits = i;
        while (i < _text.Length && char.IsAsciiDigit(_text[i])) i++;
        var hasDigits = i > digits;
        if (i < _text.Length && _text[i] == '.')
        {
            digits = ++i;
            while (i < _text.Length && char.IsAsciiDigit(_text[i])) i++;
            hasDigits |= i > digits;
        }
        value = 0;
        if (!hasDigits) return false;
        // The "e" of "1em" is not an exponent.
        if (i < _text.Length && _text[i] is 'e' or 'E')
        {
            var e = i + 1;
            if (e < _text.Length && _text[e] is '+' or '-') e++;
            if (e < _text.Length && char.IsAsciiDigit(_text[e]))
            {
                while (e < _text.Length && char.IsAsciiDigit(_text[e])) e++;
                i = e;
            }
        }
        if (!double.TryParse(_text[start..i], NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value)) return false;
        _position = i;
        return true;
    }

    /// <summary>Reads letters, such as a unit or the name of a function.</summary>
    public ReadOnlySpan<char> ReadLetters()
    {
        var start = _position;
        while (_position < _text.Length && char.IsAsciiLetter(_text[_position])) _position++;
        return _text[start.._position];
    }

    public static bool IsSpace(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';
}

/// <summary>Reads the values of attributes: lengths, colours and transformations.</summary>
internal static class SvgValues
{
    private static readonly FrozenDictionary<string, RgbColor> Names = ReadNames();
    private static readonly FrozenDictionary<string, RgbColor>.AlternateLookup<ReadOnlySpan<char>> NamesBySpan = Names.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Reads a number that may not be followed by anything.</summary>
    public static double? Number(string? text)
    {
        var scanner = new SvgScanner(text);
        scanner.SkipSpaces();
        if (!scanner.TryReadNumber(out var value)) return null;
        scanner.SkipSpaces();
        return scanner.IsAtEnd ? value : null;
    }

    /// <summary>Reads a number or a percentage, such as an opacity or the place of a colour in a gradient.</summary>
    public static double? Fraction(string? text) => text?.TrimEnd().EndsWith('%') == true ? Number(text.TrimEnd()[..^1]) / 100 : Number(text);

    /// <summary>Reads a point such as "left 10px" or "center". Sides and the middle are percentages. Returns null if it is not one.</summary>
    public static (SvgLength X, SvgLength Y)? Place(string? text)
    {
        var parts = (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        // "top left" is the same as "left top", and a side alone leaves the other direction in the middle.
        if (parts is ["top" or "bottom"]) parts = ["center", parts[0]];
        else if (parts.Length > 1 && (parts[0] is "top" or "bottom" || parts[1] is "left" or "right")) (parts[0], parts[1]) = (parts[1], parts[0]);
        return (Read(parts[0]), Read(parts.Length > 1 ? parts[1] : "center"));

        static SvgLength Read(string part) => part switch
        {
            "left" or "top" => new(0, SvgUnit.Percent),
            "center" => new(50, SvgUnit.Percent),
            "right" or "bottom" => new(100, SvgUnit.Percent),
            _ => Length(part) ?? new(0, SvgUnit.None),
        };
    }

    public static SvgLength? Length(string? text)
    {
        var scanner = new SvgScanner(text);
        scanner.SkipSpaces();
        if (ReadLength(ref scanner) is not { } length) return null;
        scanner.SkipSpaces();
        return scanner.IsAtEnd ? length : null;
    }

    /// <summary>Reads a list such as "5 10mm, 3". Empty places at its end do not matter. Returns null if something in it is wrong.</summary>
    public static List<SvgLength>? Lengths(string? text)
    {
        var scanner = new SvgScanner(text);
        var result = new List<SvgLength>();
        for (scanner.SkipSpaces(); !scanner.IsAtEnd;)
        {
            if (ReadLength(ref scanner) is not { } length) return null;
            result.Add(length);
            if (!scanner.SkipSeparator()) return null;
        }
        return result;
    }

    /// <summary>Reads a list of numbers, which is empty if something in it is wrong.</summary>
    public static List<double> Numbers(string? text)
    {
        var scanner = new SvgScanner(text);
        var result = new List<double>();
        for (scanner.SkipSpaces(); !scanner.IsAtEnd;)
        {
            if (!scanner.TryReadNumber(out var value)) return [];
            result.Add(value);
            if (!scanner.SkipSeparator()) return [];
        }
        return result;
    }

    /// <summary>Reads a transformation such as "translate(10 20) rotate(45)". Returns null if something in it is wrong.</summary>
    public static Matrix? Transform(string? text)
    {
        var scanner = new SvgScanner(text);
        var matrix = Matrix.Identity;
        scanner.SkipSpaces();
        if (scanner.Rest is "none") return matrix;
        Span<double> values = stackalloc double[6];
        while (!scanner.IsAtEnd)
        {
            var name = scanner.ReadLetters().ToString();
            scanner.SkipSpaces();
            if (scanner.IsAtEnd || scanner.Current != '(') return null;
            scanner.Advance();
            scanner.SkipSpaces();
            var count = 0;
            while (!scanner.IsAtEnd && scanner.Current != ')')
            {
                if (count == values.Length || !scanner.TryReadNumber(out values[count])) return null;
                // In style sheets, numbers have units.
                switch (scanner.ReadLetters())
                {
                    case "" or "px" or "deg": break;
                    case "rad": values[count] *= 180 / Math.PI; break;
                    case "grad": values[count] *= 0.9; break;
                    case "turn": values[count] *= 360; break;
                    default: return null;
                }
                count++;
                if (!scanner.SkipSeparator()) return null;
            }
            if (scanner.IsAtEnd) return null;
            scanner.Advance();
            Matrix? step = (name, count) switch
            {
                ("matrix", 6) => new(values[0], values[1], values[2], values[3], values[4], values[5]),
                ("translate", 1 or 2) => Matrix.Translate(values[0], count == 2 ? values[1] : 0),
                ("translateX", 1) => Matrix.Translate(values[0], 0),
                ("translateY", 1) => Matrix.Translate(0, values[0]),
                ("scale", 1 or 2) => Matrix.Scaling(values[0], count == 2 ? values[1] : values[0]),
                ("scaleX", 1) => Matrix.Scaling(values[0], 1),
                ("scaleY", 1) => Matrix.Scaling(1, values[0]),
                ("rotate", 1) => Rotation(values[0]),
                ("rotate", 3) => Matrix.Translate(-values[1], -values[2]).Then(Rotation(values[0])).Then(Matrix.Translate(values[1], values[2])),
                ("skewX", 1) => new(1, 0, Math.Tan(values[0] * Math.PI / 180), 1, 0, 0),
                ("skewY", 1) => new(1, Math.Tan(values[0] * Math.PI / 180), 0, 1, 0, 0),
                _ => null,
            };
            if (step is not { } next) return null;
            // The last one is applied first.
            matrix = next.Then(matrix);
            if (!scanner.SkipSeparator()) return null;
        }
        return matrix;

        static Matrix Rotation(double degrees)
        {
            var (sin, cos) = Math.SinCos(degrees % 360 * Math.PI / 180);
            return new(cos, sin, -sin, cos, 0, 0);
        }
    }

    /// <summary>Reads a colour with its opacity. Returns null if it is not one.</summary>
    public static (RgbColor Color, double Opacity)? Color(ReadOnlySpan<char> text)
    {
        text = text.Trim(" \t\r\n\f");
        if (text.IsEmpty) return null;
        if (text[0] == '#') return HexColor(text[1..]);
        var open = text.IndexOf('(');
        if (open < 0)
        {
            if (text.Equals("transparent", StringComparison.OrdinalIgnoreCase)) return (default, 0);
            return NamesBySpan.TryGetValue(text, out var named) ? (named, 1) : null;
        }

        var function = text[..open];
        var isRgb = function.Equals("rgb", StringComparison.OrdinalIgnoreCase) || function.Equals("rgba", StringComparison.OrdinalIgnoreCase);
        if (!isRgb && !function.Equals("hsl", StringComparison.OrdinalIgnoreCase) && !function.Equals("hsla", StringComparison.OrdinalIgnoreCase) || text[^1] != ')') return null;
        var scanner = new SvgScanner(text[(open + 1)..^1]);
        Span<double> values = [0, 0, 0, 1];
        var count = 0;
        for (scanner.SkipSpaces(); !scanner.IsAtEnd;)
        {
            if (count == values.Length || !scanner.TryReadNumber(out var value)) return null;
            if (!scanner.IsAtEnd && scanner.Current == '%')
            {
                scanner.Advance();
                value = value * (isRgb && count < 3 ? 255 : 1) / 100;
            }
            else if (scanner.ReadLetters() is not ("" or "deg")) return null;
            values[count++] = value;
            scanner.SkipSpaces();
            // New style sheets write "0 127 0 / 50%".
            if (!scanner.IsAtEnd && scanner.Current == '/' && count == 3)
            {
                scanner.Advance();
                scanner.SkipSpaces();
            }
            else if (!scanner.SkipSeparator()) return null;
        }
        if (count < 3) return null;
        var opacity = Math.Clamp(values[3], 0, 1);
        return (isRgb ? new(Round(values[0]), Round(values[1]), Round(values[2])) : FromHsl(values[0], Math.Clamp(values[1], 0, 1), Math.Clamp(values[2], 0, 1)), opacity);
    }

    private static SvgLength? ReadLength(ref SvgScanner scanner)
    {
        const double inch = 96;
        if (!scanner.TryReadNumber(out var value)) return null;
        if (!scanner.IsAtEnd && scanner.Current == '%')
        {
            scanner.Advance();
            return new(value, SvgUnit.Percent);
        }
        Span<char> unit = stackalloc char[8];
        var letters = scanner.ReadLetters();
        if (letters.Length > unit.Length) return null;
        letters.ToLowerInvariant(unit);
        return unit[..letters.Length] switch
        {
            "" or "px" => new(value, SvgUnit.None),
            "pt" => new(value * inch / 72, SvgUnit.None),
            "pc" => new(value * inch / 6, SvgUnit.None),
            "in" => new(value * inch, SvgUnit.None),
            "cm" => new(value * inch / 2.54, SvgUnit.None),
            "mm" => new(value * inch / 25.4, SvgUnit.None),
            "q" => new(value * inch / 101.6, SvgUnit.None),
            "em" => new(value, SvgUnit.FontSize),
            // Half of the size is right for most fonts.
            "ex" => new(value / 2, SvgUnit.FontSize),
            "rem" => new(value, SvgUnit.RootFontSize),
            "vw" or "vi" => new(value / 100, SvgUnit.ViewWidth),
            "vh" or "vb" => new(value / 100, SvgUnit.ViewHeight),
            "vmin" => new(value / 100, SvgUnit.ViewSmaller),
            "vmax" => new(value / 100, SvgUnit.ViewLarger),
            _ => null,
        };
    }

    private static (RgbColor, double)? HexColor(ReadOnlySpan<char> digits)
    {
        if (digits.Length is not (3 or 4 or 6 or 8)) return null;
        Span<byte> values = [0, 0, 0, 255];
        var size = digits.Length < 6 ? 1 : 2;
        for (var i = 0; i * size < digits.Length; i++)
        {
            if (!byte.TryParse(digits.Slice(i * size, size), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out values[i])) return null;
            if (size == 1) values[i] *= 17;
        }
        return (new(values[0], values[1], values[2]), values[3] / 255.0);
    }

    private static RgbColor FromHsl(double hue, double saturation, double lightness)
    {
        hue = (hue % 360 + 360) % 360 / 30;
        var most = saturation * Math.Min(lightness, 1 - lightness);
        return new(Part(0), Part(8), Part(4));

        byte Part(double n)
        {
            var k = (n + hue) % 12;
            return Round(255 * (lightness - most * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
        }
    }

    private static byte Round(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);

    private static FrozenDictionary<string, RgbColor> ReadNames()
    {
        const string names = """
            aliceblue f0f8ff antiquewhite faebd7 aqua 00ffff aquamarine 7fffd4 azure f0ffff beige f5f5dc bisque ffe4c4 black 000000 blanchedalmond ffebcd
            blue 0000ff blueviolet 8a2be2 brown a52a2a burlywood deb887 cadetblue 5f9ea0 chartreuse 7fff00 chocolate d2691e coral ff7f50 cornflowerblue 6495ed
            cornsilk fff8dc crimson dc143c cyan 00ffff darkblue 00008b darkcyan 008b8b darkgoldenrod b8860b darkgray a9a9a9 darkgreen 006400 darkgrey a9a9a9
            darkkhaki bdb76b darkmagenta 8b008b darkolivegreen 556b2f darkorange ff8c00 darkorchid 9932cc darkred 8b0000 darksalmon e9967a darkseagreen 8fbc8f
            darkslateblue 483d8b darkslategray 2f4f4f darkslategrey 2f4f4f darkturquoise 00ced1 darkviolet 9400d3 deeppink ff1493 deepskyblue 00bfff
            dimgray 696969 dimgrey 696969 dodgerblue 1e90ff firebrick b22222 floralwhite fffaf0 forestgreen 228b22 fuchsia ff00ff gainsboro dcdcdc
            ghostwhite f8f8ff gold ffd700 goldenrod daa520 gray 808080 green 008000 greenyellow adff2f grey 808080 honeydew f0fff0 hotpink ff69b4
            indianred cd5c5c indigo 4b0082 ivory fffff0 khaki f0e68c lavender e6e6fa lavenderblush fff0f5 lawngreen 7cfc00 lemonchiffon fffacd lightblue add8e6
            lightcoral f08080 lightcyan e0ffff lightgoldenrodyellow fafad2 lightgray d3d3d3 lightgreen 90ee90 lightgrey d3d3d3 lightpink ffb6c1
            lightsalmon ffa07a lightseagreen 20b2aa lightskyblue 87cefa lightslategray 778899 lightslategrey 778899 lightsteelblue b0c4de lightyellow ffffe0
            lime 00ff00 limegreen 32cd32 linen faf0e6 magenta ff00ff maroon 800000 mediumaquamarine 66cdaa mediumblue 0000cd mediumorchid ba55d3
            mediumpurple 9370db mediumseagreen 3cb371 mediumslateblue 7b68ee mediumspringgreen 00fa9a mediumturquoise 48d1cc mediumvioletred c71585
            midnightblue 191970 mintcream f5fffa mistyrose ffe4e1 moccasin ffe4b5 navajowhite ffdead navy 000080 oldlace fdf5e6 olive 808000 olivedrab 6b8e23
            orange ffa500 orangered ff4500 orchid da70d6 palegoldenrod eee8aa palegreen 98fb98 paleturquoise afeeee palevioletred db7093 papayawhip ffefd5
            peachpuff ffdab9 peru cd853f pink ffc0cb plum dda0dd powderblue b0e0e6 purple 800080 rebeccapurple 663399 red ff0000 rosybrown bc8f8f
            royalblue 4169e1 saddlebrown 8b4513 salmon fa8072 sandybrown f4a460 seagreen 2e8b57 seashell fff5ee sienna a0522d silver c0c0c0 skyblue 87ceeb
            slateblue 6a5acd slategray 708090 slategrey 708090 snow fffafa springgreen 00ff7f steelblue 4682b4 tan d2b48c teal 008080 thistle d8bfd8
            tomato ff6347 turquoise 40e0d0 violet ee82ee wheat f5deb3 white ffffff whitesmoke f5f5f5 yellow ffff00 yellowgreen 9acd32
            """;
        var parts = names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Chunk(2).ToFrozenDictionary(p => p[0], p => HexColor(p[1])!.Value.Item1, StringComparer.OrdinalIgnoreCase);
    }
}
