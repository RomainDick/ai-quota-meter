using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

namespace AIQuotaMeter.Core;

public sealed class AppVersion : IComparable<AppVersion>
{
    private readonly int[] parts;

    private AppVersion(int[] parts) => this.parts = parts;

    public static AppVersion? Parse(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var trimmed = value.StartsWith('v') ? value[1..] : value;
        var pieces = trimmed.Split('.');
        var parts = new int[pieces.Length];
        for (var index = 0; index < pieces.Length; index++)
        {
            if (!int.TryParse(pieces[index], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out parts[index])) return null;
        }
        return new AppVersion(parts);
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        var count = Math.Max(parts.Length, other.parts.Length);
        for (var index = 0; index < count; index++)
        {
            var left = index < parts.Length ? parts[index] : 0;
            var right = index < other.parts.Length ? other.parts[index] : 0;
            if (left != right) return left.CompareTo(right);
        }
        return 0;
    }
}

public sealed record ReleaseInfo(string Version, Uri PageUrl, Uri ZipUrl, Uri ChecksumUrl);

public sealed class UpdateException(string message) : Exception(message);

public static class Updater
{
    public const string Repository = "RomainDick/ai-quota-meter";
    public const string ArchiveName = "AIQuotaMeter-windows-x64.zip";
    public const string ExecutableName = "AIQuotaMeter.exe";
    private const string ChecksumName = ArchiveName + ".sha256";
    private const string PreviousSuffix = ".old";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);

    public static string CurrentVersion
    {
        get
        {
            var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
            var plus = version.IndexOf('+');
            return plus < 0 ? version : version[..plus];
        }
    }

    public static bool IsNewer(ReleaseInfo release, string current) =>
        AppVersion.Parse(release.Version) is { } latest && AppVersion.Parse(current) is { } installed && latest.CompareTo(installed) > 0;

    public static bool CanSelfUpdate(string executable)
    {
        var directory = Path.GetDirectoryName(executable);
        if (directory is null) return false;
        var probe = Path.Combine(directory, $".write-test-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static async Task<ReleaseInfo> LatestReleaseAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, $"https://github.com/{Repository}/releases/latest");
        using var deadline = Http.Deadline(RequestTimeout);
        try
        {
            using var response = await Http.Client.SendAsync(request, deadline.Token);
            Check(response);
            return ReleaseFromPage(response.RequestMessage?.RequestUri) ?? throw new UpdateException("Dernière release introuvable sur GitHub");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            throw new UpdateException("GitHub injoignable");
        }
    }

    internal static ReleaseInfo? ReleaseFromPage(Uri? page)
    {
        if (page is null) return null;
        var segments = page.AbsolutePath.Trim('/').Split('/');
        if (segments.Length < 2 || segments[^2] != "tag" || AppVersion.Parse(segments[^1]) is null) return null;
        var tag = segments[^1];
        var download = $"https://github.com/{Repository}/releases/download/{tag}";
        return new ReleaseInfo(tag.TrimStart('v'), page, new Uri($"{download}/{ArchiveName}"), new Uri($"{download}/{ChecksumName}"));
    }

    public static async Task InstallAsync(ReleaseInfo release, string target)
    {
        var work = Path.Combine(Path.GetTempPath(), $"ai-quota-meter-update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        try
        {
            var archive = Path.Combine(work, ArchiveName);
            using (var deadline = Http.Deadline(DownloadTimeout))
            {
                try
                {
                    using var response = await Http.Client.GetAsync(release.ZipUrl, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                    Check(response);
                    await using var file = File.Create(archive);
                    await response.Content.CopyToAsync(file, deadline.Token);
                    using var checksumResponse = await Http.Client.GetAsync(release.ChecksumUrl, deadline.Token);
                    Check(checksumResponse);
                    var expected = (await checksumResponse.Content.ReadAsStringAsync(deadline.Token)).Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
                    file.Close();
                    await using var read = File.OpenRead(archive);
                    var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(read, deadline.Token));
                    if (expected != actual) throw new UpdateException("Somme de contrôle invalide, mise à jour annulée");
                }
                catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
                {
                    throw new UpdateException("Téléchargement de la mise à jour impossible");
                }
            }

            var extracted = Path.Combine(work, "extracted");
            try
            {
                ZipFile.ExtractToDirectory(archive, extracted);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException)
            {
                throw new UpdateException("Décompression de l'archive impossible");
            }
            var candidate = Directory.EnumerateFiles(extracted, ExecutableName, SearchOption.AllDirectories).FirstOrDefault();
            if (candidate is null || FileVersionInfo.GetVersionInfo(candidate).ProductVersion?.Split('+')[0] != release.Version)
            {
                throw new UpdateException("L'archive téléchargée ne contient pas la bonne application");
            }

            var previous = target + PreviousSuffix;
            File.Delete(previous);
            File.Move(target, previous);
            try
            {
                File.Move(candidate, target);
            }
            catch
            {
                File.Move(previous, target);
                throw;
            }
        }
        finally
        {
            try
            {
                Directory.Delete(work, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static void RemovePrevious(string target)
    {
        try
        {
            File.Delete(target + PreviousSuffix);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void Check(HttpResponseMessage response)
    {
        if ((int)response.StatusCode != 200) throw new UpdateException($"GitHub a répondu {(int)response.StatusCode}");
    }
}
