// Makes the same document with Folikon or MigraDoc, and prints one line of JSON about time and memory.
//   Speed folikon|migradoc <rows> <runs> [file]     the first document is measured on its own
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Folikon.Speed;

var (library, rows, runs) = (args[0], int.Parse(args[1], CultureInfo.InvariantCulture), int.Parse(args[2], CultureInfo.InvariantCulture));
Func<int, byte[]> create = library switch { "folikon" => FolikonDocument.Create, "migradoc" => MigraDocDocument.Create, _ => throw new ArgumentException($"'{library}' is not known.") };

var clock = Stopwatch.StartNew();
var pdf = create(rows);
var first = clock.Elapsed.TotalMilliseconds;
if (args.Length > 3) File.WriteAllBytes(args[3], pdf);

var times = new List<double>();
var (allocated, pauses) = (GC.GetTotalAllocatedBytes(precise: true), GC.GetTotalPauseDuration());
for (var i = 0; i < runs; i++)
{
    clock.Restart();
    create(rows);
    times.Add(clock.Elapsed.TotalMilliseconds);
}
(allocated, pauses) = (GC.GetTotalAllocatedBytes(precise: true) - allocated, GC.GetTotalPauseDuration() - pauses);
times.Sort();
using var process = Process.GetCurrentProcess();
Console.WriteLine(JsonSerializer.Serialize(new
{
    Library = library,
    Rows = rows,
    FirstMs = Math.Round(first, 1),
    // A very long document is only made once.
    MedianMs = Math.Round(runs == 0 ? first : times[times.Count / 2], 1),
    PauseMs = Math.Round(runs == 0 ? 0 : pauses.TotalMilliseconds / runs, 1),
    AllocatedMb = Math.Round(runs == 0 ? GC.GetTotalAllocatedBytes() / 1e6 : allocated / 1e6 / runs, 2),
    PeakMb = Math.Round(process.PeakWorkingSet64 / 1e6),
    FileKb = pdf.Length / 1000,
}));
