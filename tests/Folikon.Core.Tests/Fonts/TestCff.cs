using System.Buffers.Binary;
using Folikon.Core.Fonts;

namespace Folikon.Core.Tests.Fonts;

/// <summary>Builds a minimal 'CFF ' table, including ones that no font editor would make.</summary>
internal sealed class TestCff
{
    public const byte EndChar = 14;
    private const byte IntegerPrefix = 29;

    /// <summary>All dictionaries refer to the same settings.</summary>
    public int FontDictionaryCount { get; init; } = 1;
    public byte[] Settings { get; init; } = [];
    public byte[][] Subroutines { get; init; } = [];

    /// <summary>Every dictionary's subroutines start a few bytes after the previous one's, in the same data.</summary>
    public bool OverlappingSubroutines { get; init; }

    public byte[] CharStrings { get; init; } = Index([[EndChar], [EndChar]]);
    public byte[] FontSelect { get; init; } = new byte[0x10000];

    public byte[] Build()
    {
        const int topSize = 17 + 6 + 7 + 7;
        byte[] start = [1, 0, 4, 4, .. Index(["A"u8.ToArray()])];
        var bodyAt = start.Length + Index([new byte[topSize]]).Length + 4;

        var body = new MemoryStream();
        int Add(byte[] data)
        {
            var at = bodyAt + (int)body.Length;
            body.Write(data);
            return at;
        }
        var charStringsAt = Add(CharStrings);
        var fontSelectAt = Add(FontSelect);
        var dictionaries = AddDictionaries(Add);
        var fontArrayAt = Add(dictionaries);

        byte[] top =
        [
            .. Numbers(391, 392, 0), 12, 30, .. Numbers(charStringsAt), CffFile.CharStringsOperator,
            .. Numbers(fontArrayAt), 12, 36, .. Numbers(fontSelectAt), 12, 37,
        ];
        Assert.Equal(topSize, top.Length);
        return [.. start, .. Index([top]), .. Index([]), .. Index([]), .. body.ToArray()];
    }

    /// <summary>The older form of the table, in which glyphs have names. The name of the first glyph is fixed.</summary>
    public static byte[] WithNames(byte[][] charStrings, int[] names, byte[][] globalSubroutines)
    {
        const int topSize = 6 + 6;
        byte[] start = [1, 0, 4, 4, .. Index(["A"u8.ToArray()])];
        byte[] afterTop = [.. Index([]), .. Index(globalSubroutines)];
        byte[] charset = [0, .. HostileFontTests.Words(names)];
        var charsetAt = start.Length + Index([new byte[topSize]]).Length + afterTop.Length;
        byte[] top = [.. Numbers(charsetAt), CffFile.CharsetOperator, .. Numbers(charsetAt + charset.Length), CffFile.CharStringsOperator];
        return [.. start, .. Index([top]), .. afterTop, .. charset, .. Index(charStrings)];
    }

    private byte[] AddDictionaries(Func<byte[], int> add)
    {
        const int size = 11;
        var data = new MemoryStream();
        if (Subroutines.Length == 0)
        {
            var at = add(Settings);
            byte[] dictionary = [.. Numbers(Settings.Length, at), CffFile.PrivateOperator];
            for (var i = 0; i < FontDictionaryCount; i++) data.Write(dictionary);
        }
        else
        {
            // Several headers in a row, which all lead to the same large item.
            const int headerSize = 3 + 2 * 4;
            var subroutines = Index(Subroutines.Length, i => Subroutines[..i].Sum(s => s.Length), Subroutines.SelectMany(s => s).ToArray());
            var subroutinesAt = 0;
            if (OverlappingSubroutines)
            {
                for (var i = 0; i < FontDictionaryCount; i++)
                {
                    var at = add(subroutines[..headerSize]);
                    if (i == 0) subroutinesAt = at;
                }
                add(new byte[subroutines.Length]);
            }
            else subroutinesAt = add(subroutines);
            for (var i = 0; i < FontDictionaryCount; i++)
            {
                const int settingsSize = 6;
                var settingsAt = add([]);
                var target = subroutinesAt + (OverlappingSubroutines ? i * headerSize : 0);
                add([.. Numbers(target - settingsAt), CffFile.SubroutinesOperator]);
                data.Write([.. Numbers(settingsSize, settingsAt), CffFile.PrivateOperator]);
            }
        }
        return Index(FontDictionaryCount, i => i * size, data.ToArray());
    }

    public static byte[] Index(byte[][] items) =>
        items.Length == 0 ? [0, 0] : Index(items.Length, i => items[..i].Sum(x => x.Length), [.. items.SelectMany(i => i)]);

    /// <summary>A list whose offsets are given separately, so that they can contradict each other.</summary>
    public static byte[] Index(int count, Func<int, int> offset, byte[] content)
    {
        var result = new byte[3 + 4 * (count + 1) + content.Length];
        BinaryPrimitives.WriteUInt16BigEndian(result, (ushort)count);
        result[2] = 4;
        for (var i = 0; i < count; i++) BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(3 + 4 * i), 1 + offset(i));
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(3 + 4 * count), 1 + content.Length);
        content.CopyTo(result, 3 + 4 * (count + 1));
        return result;
    }

    public static byte[] Numbers(params int[] numbers)
    {
        var bytes = new byte[5 * numbers.Length];
        for (var i = 0; i < numbers.Length; i++)
        {
            bytes[5 * i] = IntegerPrefix;
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(5 * i + 1), numbers[i]);
        }
        return bytes;
    }
}
