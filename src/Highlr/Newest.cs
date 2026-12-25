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
/// The app's own code as its newest release has it: a small file, which Highlr.exe gets when it opens and runs in the place of what it
/// came with. So Highlr.exe itself, with .NET in it, is downloaded only once.
/// </summary>
public sealed class Newest(string home, Releases releases)
{
    private readonly string kept = Path.Combine(home, "Highlr.dll");

    /// <summary>The newest release; the last one that came when there's no getting at it; the code Highlr.exe came with when neither is newer.</summary>
    public async Task<Assembly> GetAsync(HttpClient http)
    {
        var own = typeof(Newest).Assembly;
        var release = await OpenAsync(http.GetByteArrayAsync, releases.Url) ?? await OpenAsync(path => File.ReadAllBytesAsync(path), kept);
        return release is not null && release.GetName().Version > own.GetName().Version ? release : own;
    }

    /// <summary>The release there, kept for the next time; null when it isn't there, isn't signed with the key, or needs a newer .NET than Highlr.exe has.</summary>
    private async Task<Assembly?> OpenAsync(Func<string, Task<byte[]>> read, string where)
    {
        Assembly? release = null;
        try
        {
            var both = await Task.WhenAll(read(where), read($"{where}.sig"));
            if (both is [var code, var signature] && Signed(code, signature) && new Beside().LoadFromStream(new MemoryStream(code)) is var signed && Fits(signed))
            {
                release = signed;
                Directory.CreateDirectory(home);
                await File.WriteAllBytesAsync(kept, code);
                await File.WriteAllBytesAsync($"{kept}.sig", signature);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            // no way there, or none kept yet
        }

        return release;
    }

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
