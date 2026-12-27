using System.Security.Cryptography;
using Folikon.Tests.Shared;

namespace Folikon.Core.Tests.Documents;

public class DeterminismTests
{
    [Fact]
    public void Same_input_gives_identical_bytes_also_on_many_threads()
    {
        foreach (var (name, write) in SampleDocuments.All)
        {
            var expected = Hash(write);
            var hashes = new string[32];
            Parallel.For(0, hashes.Length, i => hashes[i] = Hash(write));
            Assert.All(hashes, hash => Assert.True(hash == expected, $"{name} came out differently."));
        }
    }

    private static string Hash(Action<Stream> write)
    {
        var stream = new MemoryStream();
        write(stream);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}
