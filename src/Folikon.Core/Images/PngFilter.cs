namespace Folikon.Core.Images;

/// <summary>The five ways in which PNG and PDF store a row of pixels as differences from its neighbours.</summary>
internal static class PngFilter
{
    private const int Kinds = 5;

    /// <summary>
    /// Writes each row after the number of a filter, choosing the one that leaves the smallest differences. This is done in
    /// parts, because a large picture would need the same memory once more.
    /// </summary>
    public static void Write(Stream stream, ReadOnlySpan<byte> pixels, int rowSize, int pixelSize)
    {
        const int usualPart = 64 * 1024;
        var part = new byte[Math.Max(usualPart, rowSize + 1)];
        var used = 0;
        ReadOnlySpan<byte> above = new byte[rowSize];
        var attempt = new byte[rowSize];
        for (var row = 0; row < pixels.Length / rowSize; row++)
        {
            if (used + rowSize + 1 > part.Length)
            {
                stream.Write(part.AsSpan(0, used));
                used = 0;
            }
            var current = pixels.Slice(row * rowSize, rowSize);
            var target = part.AsSpan(used, rowSize + 1);
            used += target.Length;
            var smallest = long.MaxValue;
            for (byte filter = 0; filter < Kinds; filter++)
            {
                long sum = 0;
                for (var i = 0; i < rowSize && sum < smallest; i++)
                {
                    attempt[i] = (byte)(current[i] - Predict(filter, current, above, i, pixelSize));
                    sum += Math.Abs((int)(sbyte)attempt[i]);
                }
                if (sum >= smallest) continue;
                smallest = sum;
                target[0] = filter;
                attempt.CopyTo(target[1..]);
            }
            above = current;
        }
        stream.Write(part.AsSpan(0, used));
    }

    /// <summary>Restores a row in place. Returns false if the filter does not exist.</summary>
    public static bool Remove(byte filter, Span<byte> row, ReadOnlySpan<byte> above, int pixelSize)
    {
        if (filter >= Kinds) return false;
        for (var i = 0; i < row.Length; i++) row[i] += (byte)Predict(filter, row, above, i, pixelSize);
        return true;
    }

    private static int Predict(byte filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, int i, int pixelSize)
    {
        if (filter == 0) return 0;
        int left = i >= pixelSize ? row[i - pixelSize] : 0, up = above[i];
        return filter switch
        {
            1 => left,
            2 => up,
            3 => (left + up) / 2,
            _ => Closest(left, up, i >= pixelSize ? above[i - pixelSize] : 0),
        };
    }

    /// <summary>The neighbour closest to the value that a straight colour gradient would give.</summary>
    private static int Closest(int left, int up, int corner)
    {
        int toLeft = Math.Abs(up - corner), toUp = Math.Abs(left - corner), toCorner = Math.Abs(left + up - 2 * corner);
        return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
    }
}
