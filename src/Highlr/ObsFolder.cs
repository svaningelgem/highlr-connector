using System.IO.Compression;
using System.Security.Cryptography;

namespace Highlr;

/// <summary>An OBS to run: a version's official portable build for Windows, and the hash its download must have.</summary>
public sealed record ObsBuild(string Version, string Url, string Sha256)
{
    /// <summary>The one this app was made with: a newer one may read its settings otherwise.</summary>
    public static readonly ObsBuild Current = new(
        "33.0.3",
        "https://github.com/obsproject/obs-studio/releases/download/33.0.3/OBS-Studio-33.0.3-Windows-x64.zip",
        "18a68c325adbda6f6082d5281021a8d1e35a6432842800618e8690b71925c107");
}

/// <summary>The app's own OBS, in a folder of its own with its own settings: one the player has installed is never touched.</summary>
public sealed class ObsFolder(string home, ObsBuild build)
{
    /// <summary>Where it is.</summary>
    public string Path { get; } = System.IO.Path.Combine(home, $"obs-{build.Version}");

    /// <summary>Its program.</summary>
    public string Exe => System.IO.Path.Combine(Path, "bin", "64bit", "obs64.exe");

    /// <summary>Whether it's there, all of it.</summary>
    public bool Ready => File.Exists(Whole) && File.Exists(Exe);

    /// <summary>Written once all is unpacked.</summary>
    private string Whole => System.IO.Path.Combine(Path, "unpacked");

    /// <summary>Downloads it, checks it and unpacks it, in the place of an older version.</summary>
    public async Task GetAsync(HttpClient http, IProgress<double> percent)
    {
        Directory.CreateDirectory(home);
        foreach (var older in Directory.EnumerateDirectories(home, "obs-*"))
        {
            Directory.Delete(older, true);
        }

        var zip = Path + ".zip";
        try
        {
            await DownloadAsync(http, zip, percent);
            await ZipFile.ExtractToDirectoryAsync(zip, Path);
            await File.WriteAllTextAsync(Whole, build.Url);
        }
        finally
        {
            File.Delete(zip);
        }
    }

    private async Task DownloadAsync(HttpClient http, string zip, IProgress<double> percent)
    {
        using var answer = await http.GetAsync(build.Url, HttpCompletionOption.ResponseHeadersRead);
        answer.EnsureSuccessStatusCode();
        var size = answer.Content.Headers.ContentLength ?? 0;
        await using var from = await answer.Content.ReadAsStreamAsync();
        await using var to = File.Create(zip);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 17];
        for (int read; (read = await from.ReadAsync(buffer)) > 0;)
        {
            hash.AppendData(buffer, 0, read);
            await to.WriteAsync(buffer.AsMemory(0, read));
            percent.Report(size > 0 ? 100.0 * to.Position / size : 0);
        }

        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != build.Sha256)
        {
            throw new InvalidDataException("it didn't come through as its makers published it, so it isn't used.");
        }
    }
}
