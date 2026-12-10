using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"aiqm-tests-{Guid.NewGuid():N}");

    public TempDir() => Directory.CreateDirectory(Path);

    public string File(string relative, string content, DateTimeOffset? modified = null)
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content);
        if (modified is { } date) System.IO.File.SetLastWriteTimeUtc(full, date.UtcDateTime);
        return full;
    }

    public Preferences Preferences() => new(System.IO.Path.Combine(Path, "preferences.json"));

    public void Dispose() => Directory.Delete(Path, true);
}

internal sealed class MemorySecretStore : ISecretStore
{
    public byte[]? Secret { get; set; }

    public byte[]? Read() => Secret;

    public void Write(byte[] secret) => Secret = secret;

    public void Delete() => Secret = null;
}
