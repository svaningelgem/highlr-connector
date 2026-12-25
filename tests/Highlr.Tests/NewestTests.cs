using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Xunit;

namespace Highlr.Tests;

public sealed class NewestTests : IDisposable
{
    private const string Url = "https://releases.example/Highlr.dll";
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Scratch scratch = new();

    public void Dispose()
    {
        key.Dispose();
        scratch.Dispose();
    }

    [Fact]
    public async Task ANewerReleaseRunsInThePlaceOfWhatTheAppCameWith()
    {
        var code = Code("99.0.1");
        Assert.Equal(new Version(99, 0, 1, 0), (await RunsAsync(code, Signature(code, key))).GetName().Version);
        Assert.Equal(new Version(99, 0, 1, 0), (await RunsAsync()).GetName().Version); // nothing to be had: the one from before
        code = Code("99.0.0");
        Assert.Equal(new Version(99, 0, 0, 0), (await RunsAsync(code, Signature(code, key))).GetName().Version); // the one from before was taken back
    }

    [Fact]
    public async Task NothingElseRuns()
    {
        var own = typeof(Newest).Assembly;
        Assert.Same(own, await RunsAsync());

        using var another = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var code = Code("99.0.1");
        Assert.Same(own, await RunsAsync(code, Signature(code, another)));
        Assert.Same(own, await RunsAsync([.. code, 0], Signature(code, key)));
        Assert.Same(own, await RunsAsync(code));

        foreach (var other in new[] { Code("0.0.1"), Code("99.0.1", net: 99) }) // older, and made for a .NET that isn't in the app
        {
            Assert.Same(own, await RunsAsync(other, Signature(other, key)));
        }
    }

    [Fact]
    public void AnyHighlrExeFindsItsWayIntoARelease() =>
        Assert.NotNull(typeof(Newest).Assembly.GetType("Highlr.Program")!.GetMethod("Run")!.CreateDelegate<Action<string[]>>());

    private static byte[] Signature(byte[] code, ECDsa key) => key.SignData(code, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    private static byte[] Code(string version, int net = 10)
    {
        var madeFor = typeof(TargetFrameworkAttribute).GetConstructor([typeof(string)])!;
        var code = new PersistedAssemblyBuilder(
            new AssemblyName("Highlr") { Version = new Version($"{version}.0") }, typeof(object).Assembly, [new(madeFor, [$".NETCoreApp,Version=v{net}.0"])]);
        code.DefineDynamicModule("Highlr");
        using var file = new MemoryStream();
        code.Save(file);
        return file.ToArray();
    }

    private async Task<Assembly> RunsAsync(params byte[][] published)
    {
        using var http = new HttpClient(new Publishes(published));
        return await new Newest(scratch.Folder, new Releases(Url, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()))).GetAsync(http);
    }

    /// <summary>A place with a release's code and its signature, in that order, or with less.</summary>
    private sealed class Publishes(byte[][] files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(files.ElementAtOrDefault(request.RequestUri!.AbsoluteUri == Url ? 0 : 1) is { } file
                ? new HttpResponseMessage { Content = new ByteArrayContent(file) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
