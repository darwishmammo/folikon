using System.Diagnostics;
using Folikon.Core.Tests;

namespace Folikon.Tests;

/// <summary>
/// How long something takes depends on the computer, but how much memory it asks for hardly does. So these tests can say
/// that a change has made documents more expensive. eng/check-speed.ps1 measures the time.
/// </summary>
[Collection(nameof(SpeedTests))]
public class SpeedTests
{
    // Measured in a Debug build, which needs more than Release, plus 10 percent.
    private const double MostForInvoice = 0.89e6, MostForRow = 56e3, MostThatStays = 2.7e6;

    [Fact]
    public void A_one_page_invoice_needs_little_memory() => AssertAtMost(MostForInvoice, Allocated(10));

    [Fact]
    public void Each_table_row_needs_little_memory() => AssertAtMost(MostForRow, (Allocated(2000) - Allocated(1000)) / 1000);

    /// <summary>A long report must not need all of its pages in memory.</summary>
    [Fact]
    public void Finished_rows_do_not_stay_in_memory()
    {
        // The first document loads the fonts.
        Create(10).Save(Stream.Null);
        // .NET keeps large buffers of earlier tests in a pool for up to half a minute, and gives them back at any time. They are
        // not ours, so a result that is too high is measured again. If a document really keeps its rows, it always is.
        var clock = Stopwatch.StartNew();
        double alive;
        do alive = MostAlive(5000) - MostAlive(500);
        while (alive > MostThatStays && clock.Elapsed < TimeSpan.FromMinutes(1));
        AssertAtMost(MostThatStays, alive);
    }

    private static double Allocated(int rows)
    {
        // The first document loads the fonts and compiles the code.
        Create(rows).Save(Stream.Null);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Create(rows).Save(Stream.Null);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static double MostAlive(int rows)
    {
        var stream = new MeasuringStream();
        Create(rows).Save(stream);
        return stream.MostAlive;
    }

    private static PdfDocument Create(int rows) => Pdf.Create(doc =>
    {
        doc.Title("Rechnung").Culture("de-DE").Footer(f => f.PageNumbers("Seite {0} von {1}"));
        doc.Heading("Rechnung 2026-117");
        doc.Table(Enumerable.Range(1, rows), t =>
        {
            t.Column("Nr.", i => i);
            t.Column("Text", i => $"Position {i} mit etwas Text");
            t.Column("Zahl", i => i * 1.25m).AsNumber(2);
            t.Column("Preis", i => i * 3.1m).AsMoney("EUR");
            t.Column("Datum", i => new DateOnly(2026, 1, 1).AddDays(i % 365));
        });
    });

    private static void AssertAtMost(double most, double measured)
    {
        TestContext.Current.TestOutputHelper?.WriteLine($"{measured:N0} bytes");
        Assert.True(measured <= most, $"{measured:N0} bytes instead of at most {most:N0}.");
    }

    /// <summary>Looks now and then at how much memory is really in use while a document is written.</summary>
    private sealed class MeasuringStream : MemoryStream
    {
        private const int PagesBetween = 10;
        private int _writes;

        public long MostAlive { get; private set; }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (++_writes % PagesBetween != 0) return;
            GC.Collect();
            MostAlive = Math.Max(MostAlive, Limits.InUse());
        }
    }
}

[CollectionDefinition(nameof(SpeedTests), DisableParallelization = true)]
public class SpeedCollection;
