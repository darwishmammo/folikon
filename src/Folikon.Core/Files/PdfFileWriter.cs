using System.Buffers.Binary;
using System.IO.Compression;
using Folikon.Core.Objects;

namespace Folikon.Core.Files;

/// <summary>
/// Numbers objects and writes them as a PDF 1.7 file. Objects without data are grouped into
/// compressed object streams, and the file ends with a compressed cross-reference stream.
/// </summary>
internal sealed class PdfFileWriter
{
    private const int ObjectsPerStream = 200;

    // Where each object is. Index 0 is unused; Kind 0 means reserved but not written yet.
    private readonly List<(byte Kind, long Place, int Index)> _entries = [(0, 0, 0)];
    private readonly List<(int Number, PdfObject Value)> _pending = [];
    private readonly PdfOutput _output;

    // Used again for each group of objects and for each compressed stream.
    private readonly PdfOutput _header = new(), _body = new();
    private readonly MemoryStream _compressed = new();
    private bool _finished;

    public PdfFileWriter(PdfOutput output)
    {
        _output = output;
        output.StartHash();
        output.WriteAscii("%PDF-1.7\n%");
        output.WriteBytes([0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);
    }

    public PdfReference Reserve()
    {
        _entries.Add(default);
        return new(_entries.Count - 1);
    }

    public PdfReference Add(PdfObject value)
    {
        var reference = Reserve();
        Write(reference, value);
        return reference;
    }

    public PdfReference AddCompressed(PdfDictionary dictionary, ReadOnlyMemory<byte> data) =>
        Add(Compress(dictionary, data.Span));

    /// <summary>For data that would need much memory in one piece.</summary>
    public PdfReference AddCompressed(PdfDictionary dictionary, Action<Stream> write)
    {
        _compressed.SetLength(0);
        using (var zlib = new ZLibStream(_compressed, CompressionLevel.Optimal, leaveOpen: true)) write(zlib);
        return Add(Compressed(dictionary));
    }

    public void WriteCompressed(PdfReference reference, PdfDictionary dictionary, ReadOnlyMemory<byte> data) =>
        Write(reference, Compress(dictionary, data.Span));

    public void Write(PdfReference reference, PdfObject value)
    {
        if (_finished) throw new InvalidOperationException("The file is already finished.");
        if (_entries[reference.Number].Kind != 0)
            throw new InvalidOperationException($"Object {reference.Number} was already written.");

        if (value is PdfStream)
        {
            WriteDirectly(reference.Number, value);
            return;
        }
        _entries[reference.Number] = (2, 0, _pending.Count);
        _pending.Add((reference.Number, value));
        if (_pending.Count == ObjectsPerStream) WritePending();
    }

    public void Finish(PdfReference catalog, PdfReference info)
    {
        var missing = Enumerable.Range(1, _entries.Count - 1).Where(n => _entries[n].Kind == 0).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException($"These objects were reserved but never written: {string.Join(", ", missing)}.");
        if (_pending.Count > 0) WritePending();

        var id = PdfString.FromBytes(_output.FinishHash().AsSpan(0, 16));
        var start = _output.Position;
        var table = Reserve();
        _entries[table.Number] = (1, start, 0);
        WriteDirectly(table.Number, Compress(new PdfDictionary
        {
            ["Type"] = new PdfName("XRef"),
            ["Size"] = new PdfInteger(_entries.Count),
            ["W"] = new PdfArray(new PdfInteger(1), new PdfInteger(PlaceSize(start)), new PdfInteger(2)),
            ["Root"] = catalog,
            ["Info"] = info,
            ["ID"] = new PdfArray(id, id),
        }, CrossReferences(PlaceSize(start))));
        _output.WriteAscii($"startxref\n{PdfInteger.Format(start)}\n%%EOF\n");
        _finished = true;
    }

    private void WritePending()
    {
        var container = Reserve();
        foreach (var (number, value) in _pending)
        {
            _entries[number] = _entries[number] with { Place = container.Number };
            _header.WriteInteger(number);
            _header.WriteInteger(_body.Position);
            _header.WriteBytes(" "u8);
            value.WriteTo(_body);
            _body.WriteBytes("\n"u8);
        }
        var first = _header.BufferedBytes;
        // Compression gives other bytes if it gets the same data in two pieces.
        _header.WriteBytes(_body.Written.Span);
        WriteDirectly(container.Number, Compress(new PdfDictionary
        {
            ["Type"] = new PdfName("ObjStm"),
            ["N"] = new PdfInteger(_pending.Count),
            ["First"] = new PdfInteger(first),
        }, _header.Written.Span));
        _pending.Clear();
        _header.Clear();
        _body.Clear();
    }

    private void WriteDirectly(int number, PdfObject value)
    {
        _entries[number] = (1, _output.Position, 0);
        _output.WriteInteger(number);
        _output.WriteBytes(" 0 obj\n"u8);
        value.WriteTo(_output);
        _output.WriteBytes("\nendobj\n"u8);
    }

    // Some readers only accept offsets of up to four bytes, so eight are used only when needed.
    private static int PlaceSize(long fileSize) => fileSize > uint.MaxValue ? 8 : 4;

    private byte[] CrossReferences(int placeSize)
    {
        var rowSize = 1 + placeSize + 2;
        var rows = new byte[_entries.Count * rowSize];
        BinaryPrimitives.WriteUInt16BigEndian(rows.AsSpan(rowSize - 2), 0xFFFF); // object 0: head of the empty free list
        Span<byte> number = stackalloc byte[8];
        for (var i = 1; i < _entries.Count; i++)
        {
            var row = rows.AsSpan(i * rowSize, rowSize);
            var (kind, place, index) = _entries[i];
            row[0] = kind;
            BinaryPrimitives.WriteInt64BigEndian(number, place);
            number[^placeSize..].CopyTo(row[1..]);
            BinaryPrimitives.WriteUInt16BigEndian(row[^2..], (ushort)index);
        }
        return rows;
    }

    /// <summary>Compresses data into a stream, which has to be written before the next one is compressed.</summary>
    private PdfStream Compress(PdfDictionary dictionary, ReadOnlySpan<byte> data)
    {
        _compressed.SetLength(0);
        using (var zlib = new ZLibStream(_compressed, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(data);
        return Compressed(dictionary);
    }

    private PdfStream Compressed(PdfDictionary dictionary)
    {
        dictionary["Filter"] = new PdfName("FlateDecode");
        return new(dictionary, _compressed.GetBuffer().AsMemory(0, (int)_compressed.Length));
    }
}
