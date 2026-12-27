using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Xunit;

namespace Highlr.Tests;

/// <summary>A release that's here already isn't downloaded again.</summary>
public sealed class NewestAgainTests : IDisposable
{
    private const string Url = "https://releases.example/Highlr.dll";
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Scratch scratch = new();
    private readonly GitHub gitHub = new();

    public void Dispose()
    {
        key.Dispose();
        scratch.Dispose();
    }

    [Fact]
    public async Task TheSameReleaseIsDownloadedOnce()
    {
        gitHub.Publish("99.0.1", key);
        Assert.Equal((new Version(99, 0, 1, 0), 2), (await RunsAsync(), gitHub.Sent)); // the code and its signature
        Assert.Equal((new Version(99, 0, 1, 0), 2), (await RunsAsync(), gitHub.Sent));
        gitHub.Publish("99.0.2", key);
        Assert.Equal((new Version(99, 0, 2, 0), 4), (await RunsAsync(), gitHub.Sent));
        Assert.Equal((new Version(99, 0, 2, 0), 4), (await RunsAsync(), gitHub.Sent));
    }

    [Fact]
    public async Task ItIsLoadedOnceTooHoweverOftenItsAskedFor()
    {
        gitHub.Publish("99.0.3", key);
        using var http = new HttpClient(gitHub);
        var newest = new Newest(scratch.Folder, new Releases(Url, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo())));
        Assert.Same(await newest.GetAsync(http), await newest.GetAsync(http)); // what's loaded stays in memory
    }

    [Fact]
    public async Task OneThatIsNoGoodAnyMoreIsDownloadedAgain()
    {
        gitHub.Publish("99.0.1", key);
        await RunsAsync();
        await File.WriteAllTextAsync(scratch.At("Highlr.dll"), "half a fi", TestContext.Current.CancellationToken);
        Assert.Equal((new Version(99, 0, 1, 0), 4), (await RunsAsync(), gitHub.Sent));
        File.Delete(scratch.At("Highlr.dll.etag")); // kept by a Highlr.exe that didn't ask
        Assert.Equal((new Version(99, 0, 1, 0), 6), (await RunsAsync(), gitHub.Sent));
    }

    private async Task<Version?> RunsAsync()
    {
        using var http = new HttpClient(gitHub, disposeHandler: false);
        return (await new Newest(scratch.Folder, new Releases(Url, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()))).GetAsync(http)).GetName().Version;
    }

    /// <summary>A release as GitHub has it: not sent to who has it already.</summary>
    private sealed class GitHub : HttpMessageHandler
    {
        private byte[] code = [], signature = [];

        public int Sent { get; private set; }

        public void Publish(string version, ECDsa key)
        {
            var madeFor = typeof(TargetFrameworkAttribute).GetConstructor([typeof(string)])!;
            var made = new PersistedAssemblyBuilder(
                new AssemblyName("Highlr") { Version = new Version($"{version}.0") }, typeof(object).Assembly, [new(madeFor, [".NETCoreApp,Version=v10.0"])]);
            made.DefineDynamicModule("Highlr");
            using var file = new MemoryStream();
            made.Save(file);
            code = file.ToArray();
            signature = key.SignData(code, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var file = request.RequestUri!.AbsoluteUri == Url ? code : signature;
            var etag = new EntityTagHeaderValue($"\"{Convert.ToHexStringLower(SHA256.HashData(file))}\"");
            if (request.Headers.IfNoneMatch.Contains(etag))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
            }

            Sent++;
            var answer = new HttpResponseMessage { Content = new ByteArrayContent(file) };
            answer.Headers.ETag = etag;
            return Task.FromResult(answer);
        }
    }
}
