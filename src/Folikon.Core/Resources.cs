namespace Folikon.Core;

/// <summary>Files from the Assets folder, embedded in the assembly.</summary>
internal static class Resources
{
    public static byte[] Read(string name)
    {
        using var stream = typeof(Resources).Assembly.GetManifestResourceStream("Folikon.Core.Assets." + name)
            ?? throw new InvalidOperationException($"The resource '{name}' is missing from Folikon.Core.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
