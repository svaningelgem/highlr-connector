using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Highlr;

/// <summary>Where the app's newest code is (its signature beside it, .sig), and the public half of the key that signs it.</summary>
public sealed record Releases(string Url, string Key)
{
    /// <summary>GitHub's. The key's other half is a secret of the release workflow there: what's published without that doesn't run on anyone's PC.</summary>
    public static readonly Releases Current = new(
        "https://github.com/svaningelgem/highlr-connector/releases/latest/download/Highlr.dll",
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEu97JQChpBzPxqOXMpunm9x7K+0iTYejZxzbhnzD1h7ZEAdDcmFgQN0GDkLKHkQ7jATrRVrKfJYTdu6bfRE7kjw==");
}

/// <summary>
/// The app's own code as its newest release has it: a small file, which Highlr.exe runs in the place of what it came with. It asks for it each time it
/// opens, and only gets it when it's another one than it has. So Highlr.exe itself, with .NET in it, is downloaded only once.
/// </summary>
public sealed class Newest(string home, Releases releases)
{
    /// <summary>What was loaded, by its hash: it stays in memory, so no release is loaded twice.</summary>
    private static readonly ConcurrentDictionary<string, Assembly> Loaded = new();

    private readonly string kept = Path.Combine(home, "Highlr.dll"), etag = Path.Combine(home, "Highlr.dll.etag");

    /// <summary>
    /// The newest release; the last one that came when that's still it, or there's no getting at another; the code Highlr.exe came with when neither is newer.
    /// </summary>
    public async Task<Assembly> GetAsync(HttpClient http)
    {
        var own = typeof(Newest).Assembly;
        var before = await OpenAsync(async () => (await File.ReadAllBytesAsync(kept), await File.ReadAllBytesAsync($"{kept}.sig")));
        var release = await OpenAsync(() => DownloadAsync(http, before is not null && File.Exists(etag) ? File.ReadAllText(etag) : "")) ?? before;
        return release is not null && release.GetName().Version > own.GetName().Version ? release : own;
    }

    /// <summary>
    /// A release's code and its signature, kept for the next time. HttpRequestException when it's still the one that's there, by its ETag: GitHub doesn't send
    /// it then.
    /// </summary>
    private async Task<(byte[] Code, byte[] Signature)> DownloadAsync(HttpClient http, string there)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, releases.Url);
        if (there.Length > 0)
        {
            ask.Headers.TryAddWithoutValidation("If-None-Match", there);
        }

        using var answer = await http.SendAsync(ask);
        var code = await answer.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync();
        var signature = await http.GetByteArrayAsync($"{releases.Url}.sig");
        if (Opened(code, signature) is not null)
        {
            Directory.CreateDirectory(home);
            await File.WriteAllBytesAsync(kept, code);
            await File.WriteAllBytesAsync($"{kept}.sig", signature);
            await File.WriteAllTextAsync(etag, $"{answer.Headers.ETag}");
        }

        return (code, signature);
    }

    /// <summary>The release that's read there; null when there's none.</summary>
    private async Task<Assembly?> OpenAsync(Func<Task<(byte[] Code, byte[] Signature)>> read)
    {
        try
        {
            var (code, signature) = await read();
            return Opened(code, signature);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            return null; // no way there, none kept yet, or no other than the one that's kept
        }
    }

    /// <summary>A release's code, to run; null when it isn't signed with the key, or needs a newer .NET than Highlr.exe has.</summary>
    private Assembly? Opened(byte[] code, byte[] signature) =>
        Signed(code, signature)
        && Loaded.GetOrAdd(Convert.ToHexString(SHA256.HashData(code)), _ => new Beside().LoadFromStream(new MemoryStream(code))) is var signed
        && Fits(signed) ? signed : null;

    private bool Signed(byte[] code, byte[] signature)
    {
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(releases.Key), out _);
        return key.VerifyData(code, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

    private static bool Fits(Assembly release) =>
        new FrameworkName(release.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName).Version.Major <= Environment.Version.Major;

    /// <summary>Beside the code Highlr.exe came with. What it needs comes out of Highlr.exe, in the version that's there: a release may be made with a newer one.</summary>
    private sealed class Beside() : AssemblyLoadContext("Newest")
    {
        protected override Assembly Load(AssemblyName name) => Default.LoadFromAssemblyName(new AssemblyName(name.Name!));
    }
}
