using System.Buffers.Binary;
using System.Text;

namespace Folikon.Core.Fonts;

/// <summary>
/// Older CFF fonts can draw a letter such as é by naming two other glyphs, e and the accent. The kind
/// of CFF that a PDF needs has no such instruction, and viewers would show nothing. This class joins
/// the outlines of both glyphs into one.
/// </summary>
internal sealed class CffAccents(CffFile font)
{
    private CffFile Font => font;

    private const int MaxArguments = 48, MaxDepth = 10; // limits of the CFF format
    // Subroutines can call each other, so a small font could ask for hours of work. Real fonts need a few hundred steps per letter.
    private const int MaxSteps = 4_000_000;

    private const byte VerticalMove = 4, Line = 5, HorizontalLine = 6, VerticalLine = 7, Curve = 8, CallLocal = 10, Return = 11, Escape = 12,
        EndChar = 14, Move = 21, HorizontalMove = 22, CurvesThenLine = 24, LinesThenCurve = 25, VerticalCurve = 26, HorizontalCurve = 27,
        Short = 28, CallGlobal = 29, VerticalFirstCurve = 30, HorizontalFirstCurve = 31, Fixed = 255;

    private int _steps;

    /// <summary>The glyph's drawing instructions if it is composed of two others, or null if it can stay as it is.</summary>
    public byte[]? Join(int glyph)
    {
        if (font.IsCidKeyed || FindParts(glyph) is not { } parts) return null;
        var pen = new Pen();
        if (parts.Width is { } width) pen.Number(width);
        try
        {
            foreach (var (code, x, y) in new[] { (parts.Letter, 0, 0), (parts.Accent, parts.X, parts.Y) })
            {
                var part = font.FindNamedGlyph(NameOf(code)) ?? throw FontData.Damaged();
                new Reader(this, pen, x, y).Run(font.CharStrings.GetItem(part), 0);
            }
        }
        catch (FontException e)
        {
            throw new FontException($"The font '{Encoding.Latin1.GetString(font.Name.Span)}' draws an accented letter in an outdated way that Folikon cannot read. Use a newer version of the font.", e);
        }
        return pen.Finish();
    }

    private readonly record struct Parts(int? Width, int X, int Y, int Letter, int Accent);

    /// <summary>Looks for the instruction that names two glyphs. It is the only one in its glyph, so the search ends at any other.</summary>
    private Parts? FindParts(int glyph)
    {
        var reader = new Reader(this, pen: null, 0, 0);
        try
        {
            reader.Run(font.CharStrings.GetItem(glyph), 0);
        }
        catch (FontException)
        {
            return null; // Damaged in some other way, which viewers may tolerate.
        }
        return reader.Composition is not [.. var width, var x, var y, var letter, var accent] ? null
            : new(width is [var w, ..] ? w : null, x, y, letter >> 16, accent >> 16);
    }

    /// <summary>The number of the name that Adobe's Standard Encoding gives to a character code.</summary>
    private static int NameOf(int code) => code switch
    {
        >= 32 and <= 126 => code - 31,
        >= 161 and <= 175 => code - 65,
        >= 177 and <= 180 => code - 66,
        >= 182 and <= 189 => code - 67,
        191 => 123,
        >= 193 and <= 200 => code - 69,
        202 or 203 => code - 70,
        >= 205 and <= 208 => code - 71,
        225 => 138,
        227 => 139,
        >= 232 and <= 235 => code - 92,
        241 => 144,
        245 => 145,
        >= 248 and <= 251 => code - 102,
        _ => throw FontData.Damaged(),
    };

    /// <summary>Writes an outline with only the simplest instructions. Numbers are in 1/65536 of a font unit.</summary>
    private sealed class Pen
    {
        private readonly List<byte> _instructions = [];
        private int _x, _y;

        public void MoveTo(int x, int y)
        {
            Number(x - _x);
            Number(y - _y);
            _instructions.Add(Move);
            (_x, _y) = (x, y);
        }

        public void Draw(byte instruction, params ReadOnlySpan<int> steps)
        {
            for (var i = 0; i < steps.Length; i++)
            {
                Number(steps[i]);
                if (i % 2 == 0) _x += steps[i];
                else _y += steps[i];
            }
            _instructions.Add(instruction);
        }

        public void Number(int value)
        {
            Span<byte> bytes = stackalloc byte[5];
            if ((value & 0xFFFF) != 0)
            {
                bytes[0] = Fixed;
                BinaryPrimitives.WriteInt32BigEndian(bytes[1..], value);
                _instructions.AddRange(bytes);
            }
            else if (value >> 16 is >= -107 and <= 107 and var small) _instructions.Add((byte)(small + 139));
            else
            {
                bytes[0] = Short;
                BinaryPrimitives.WriteInt16BigEndian(bytes[1..], (short)(value >> 16));
                _instructions.AddRange(bytes[..3]);
            }
        }

        public byte[] Finish() => [.. _instructions, EndChar];
    }

    /// <summary>
    /// Follows a glyph's drawing instructions, as described in Adobe Technical Note 5177. Hints for small
    /// screens are left out, because they cannot be joined. Without a pen, it stops before anything is drawn.
    /// </summary>
    private sealed class Reader(CffAccents owner, Pen? pen, int x, int y)
    {
        private readonly int[] _arguments = new int[MaxArguments];
        private int _count, _hints, _x = x, _y = y;

        /// <summary>The arguments of the final instruction if it names two glyphs: an optional width, the accent's place, and two codes.</summary>
        public int[]? Composition { get; private set; }

        /// <summary>Returns true when the glyph is complete.</summary>
        public bool Run(FontData code, int depth)
        {
            if (depth > MaxDepth) throw FontData.Damaged();
            for (var at = 0; at < code.Length;)
            {
                if (++owner._steps > MaxSteps) throw FontData.Damaged();
                var first = code.U8(at++);
                switch (first)
                {
                    case >= 32 and <= 246: Push((first - 139) << 16); break;
                    case >= 247 and <= 250: Push(((first - 247) * 256 + code.U8(at++) + 108) << 16); break;
                    case >= 251 and < Fixed: Push((-(first - 251) * 256 - code.U8(at++) - 108) << 16); break;
                    case Fixed: Push((int)code.U32(at)); at += 4; break;
                    case Short: Push(code.I16(at) << 16); at += 2; break;
                    case Return: return false;
                    case CallLocal or CallGlobal:
                        var subroutines = first == CallGlobal ? owner.Font.GlobalSubroutines : owner.Font.FontDictionaries[0].LocalSubroutines;
                        var bias = subroutines.Count < 1240 ? 107 : subroutines.Count < 33900 ? 1131 : 32768;
                        if (_count == 0) throw FontData.Damaged();
                        if (Run(subroutines.GetItem((_arguments[--_count] >> 16) + bias), depth + 1)) return true;
                        break;
                    case EndChar:
                        if (_count >= 4) Composition = _arguments[..Math.Min(_count, 5)];
                        // A part must have an outline of its own.
                        if (pen is not null && Composition is not null) throw FontData.Damaged();
                        return true;
                    default:
                        if (pen is null) return true;
                        at = Execute(first == Escape ? Escape << 8 | code.U8(at++) : first, at);
                        _count = 0;
                        break;
                }
            }
            return false;
        }

        private void Push(int value)
        {
            if (_count == MaxArguments) throw FontData.Damaged();
            _arguments[_count++] = value;
        }

        private int Execute(int instruction, int at)
        {
            const int horizontalStem = 1, verticalStem = 3, horizontalStemWithMask = 18, hintMask = 19, counterMask = 20, verticalStemWithMask = 23,
                horizontalFlex = 0x0C22, flex = 0x0C23, horizontalFlex1 = 0x0C24, flex1 = 0x0C25;
            var a = _arguments.AsSpan(0, _count);
            switch (instruction)
            {
                case horizontalStem or verticalStem or horizontalStemWithMask or verticalStemWithMask:
                    _hints += _count / 2;
                    break;
                case hintMask or counterMask:
                    // Followed by one bit for each hint. Hints can be listed directly before it.
                    _hints += _count / 2;
                    at += (_hints + 7) / 8;
                    break;
                // The first instruction can start with the glyph's width, which is why places are counted from the end.
                case Move: MoveBy(Last(1), Last(0)); break;
                case HorizontalMove: MoveBy(Last(0), 0); break;
                case VerticalMove: MoveBy(0, Last(0)); break;
                case Line: Lines(a); break;
                case HorizontalLine or VerticalLine:
                    for (var i = 0; i < a.Length; i++) LineBy(instruction == HorizontalLine ^ i % 2 == 1, a[i]);
                    break;
                case Curve: Curves(a); break;
                case CurvesThenLine: Curves(a[..Split(a, 2)]); Lines(a[^2..]); break;
                case LinesThenCurve: Lines(a[..Split(a, 6)]); Curves(a[^6..]); break;
                case VerticalCurve:
                    for (var i = a.Length % 4; i + 4 <= a.Length; i += 4) CurveBy(i == 1 ? a[0] : 0, a[i], a[i + 1], a[i + 2], 0, a[i + 3]);
                    break;
                case HorizontalCurve:
                    for (var i = a.Length % 4; i + 4 <= a.Length; i += 4) CurveBy(a[i], i == 1 ? a[0] : 0, a[i + 1], a[i + 2], a[i + 3], 0);
                    break;
                case HorizontalFirstCurve or VerticalFirstCurve:
                    var isHorizontal = instruction == HorizontalFirstCurve;
                    for (var i = 0; i + 4 <= a.Length; i += 4, isHorizontal = !isHorizontal)
                    {
                        // The last curve can end at an angle.
                        var extra = a.Length - i == 5 ? a[i + 4] : 0;
                        if (isHorizontal) CurveBy(a[i], 0, a[i + 1], a[i + 2], extra, a[i + 3]);
                        else CurveBy(0, a[i], a[i + 1], a[i + 2], a[i + 3], extra);
                    }
                    break;
                case flex when a.Length >= 12: Curves(a[..12]); break;
                case horizontalFlex when a.Length >= 7:
                    CurveBy(a[0], 0, a[1], a[2], a[3], 0);
                    CurveBy(a[4], 0, a[5], -a[2], a[6], 0);
                    break;
                case horizontalFlex1 when a.Length >= 9:
                    CurveBy(a[0], a[1], a[2], a[3], a[4], 0);
                    CurveBy(a[5], 0, a[6], a[7], a[8], -(a[1] + a[3] + a[7]));
                    break;
                case flex1 when a.Length >= 11:
                    int dx = a[0] + a[2] + a[4] + a[6] + a[8], dy = a[1] + a[3] + a[5] + a[7] + a[9];
                    var endsLevel = Math.Abs((long)dx) > Math.Abs((long)dy);
                    CurveBy(a[0], a[1], a[2], a[3], a[4], a[5]);
                    CurveBy(a[6], a[7], a[8], a[9], endsLevel ? a[10] : -dx, endsLevel ? -dy : a[10]);
                    break;
                default:
                    throw FontData.Damaged();
            }
            return at;
        }

        private int Last(int fromEnd) => _count > fromEnd ? _arguments[_count - 1 - fromEnd] : throw FontData.Damaged();

        /// <summary>Where the last arguments start, which belong to another kind of line than the first ones.</summary>
        private static int Split(ReadOnlySpan<int> a, int last) => a.Length >= last ? a.Length - last : throw FontData.Damaged();

        private void MoveBy(int dx, int dy)
        {
            (_x, _y) = (_x + dx, _y + dy);
            pen!.MoveTo(_x, _y);
        }

        private void Lines(ReadOnlySpan<int> a)
        {
            for (var i = 0; i + 2 <= a.Length; i += 2) Draw(Line, a[i], a[i + 1]);
        }

        private void LineBy(bool isHorizontal, int distance) => Draw(Line, isHorizontal ? distance : 0, isHorizontal ? 0 : distance);

        private void Curves(ReadOnlySpan<int> a)
        {
            for (var i = 0; i + 6 <= a.Length; i += 6) Draw(Curve, a.Slice(i, 6));
        }

        private void CurveBy(int x1, int y1, int x2, int y2, int x3, int y3) => Draw(Curve, x1, y1, x2, y2, x3, y3);

        private void Draw(byte instruction, params ReadOnlySpan<int> steps)
        {
            for (var i = 0; i < steps.Length; i += 2) (_x, _y) = (_x + steps[i], _y + steps[i + 1]);
            pen!.Draw(instruction, steps);
        }
    }
}
