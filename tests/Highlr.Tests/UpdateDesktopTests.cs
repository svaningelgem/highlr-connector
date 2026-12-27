using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using Microsoft.Web.WebView2.WinForms;
using Xunit;

namespace Highlr.Tests;

/// <summary>A new version takes the place of the one that's open, in its window with a real page, and gives it back when it doesn't work. The new one is this one, loaded again.</summary>
[Collection(nameof(DesktopTests))]
public sealed class UpdateDesktopTests
{
    private const string Page = """
        <!doctype html><title>The site</title><script>
        const born = Math.random(); let states = [], answers = [];
        chrome.webview.addEventListener("message", (e) => (e.data.type === "state" ? states : answers).push(e.data));
        </script>
        """;

    [Fact]
    public async Task ThePageDoesNotNoticeIt()
    {
        using var site = new HttpListener();
        var address = $"http://127.0.0.1:{Random.Shared.Next(20000, 40000)}/";
        site.Prefixes.Add(address);
        site.Start();
        _ = ServeAsync(site);
        var done = new TaskCompletionSource();
        var desktop = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            var app = MainWindow.Open(new Site(new Uri(address)));
            app.Window.Shown += async (_, _) =>
            {
                try
                {
                    await SwapAsync(app);
                    done.TrySetResult();
                }
                catch (Exception e)
                {
                    done.TrySetException(e);
                }

                app.Window.Close();
            };
            Application.Run(app.Window);
        });
        desktop.SetApartmentState(ApartmentState.STA);
        desktop.Start();
        await done.Task.WaitAsync(TimeSpan.FromMinutes(4), TestContext.Current.CancellationToken);
    }

    private static async Task SwapAsync(MainWindow app)
    {
        await UntilAsync(app, "states.at(-1)?.obs.ready", 180); // its OBS is downloaded first
        var wrong = new FileInfo(MainWindow.Errors) is { Exists: true } file ? file.Length : 0;
        // no page gets the microphone, the camera or the screen, nor does the player get asked: that would hang here
        await AskAsync(app, "var no = []; for (const want of [{audio: true}, {video: true}]) navigator.mediaDevices.getUserMedia(want).catch((e) => no.push(e.name))");
        await AskAsync(app, "navigator.mediaDevices.getDisplayMedia().catch((e) => no.push(e.name))");
        await UntilAsync(app, "no.length === 3", 10);
        // it listens to a microphone while it's handed over, as the Go live tab has it do: to one that isn't there
        await AskAsync(app, "setInterval(() => chrome.webview.postMessage({type: 'listen', source: {name: 'Mic', kind: 'microphone', device: 'none'}}), 500)");
        await Task.Delay(1500);
        var born = await AskAsync(app, "born");

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => app.HandOverAsync(Broken()));
        Assert.StartsWith("Version 99.0.1 doesn't work here: ", failed.Message);
        await WorksAsync(app, born);

        await app.HandOverAsync(new AssemblyLoadContext("Another").LoadFromStream(new MemoryStream(await File.ReadAllBytesAsync(typeof(MainWindow).Assembly.Location))));
        await WorksAsync(app, born);
        await app.HandOverAsync(typeof(MainWindow).Assembly); // that one isn't there any more to hand anything over
        await WorksAsync(app, born);
        Assert.Equal(wrong, new FileInfo(MainWindow.Errors) is { Exists: true } now ? now.Length : 0);
    }

    /// <summary>The same page hears of the PC each second, and one app answers it.</summary>
    private static async Task WorksAsync(MainWindow app, string born)
    {
        await AskAsync(app, "states = []; answers = []; chrome.webview.postMessage({type: 'nothing', id: 5})");
        await UntilAsync(app, "states.length > 1 && answers.some((a) => a.id === 5)", 10);
        Assert.Equal((born, """["this app can't \"nothing\""]"""), (await AskAsync(app, "born"), await AskAsync(app, "answers.filter((a) => a.id === 5).map((a) => a.error)")));
        Assert.InRange(int.Parse(await AskAsync(app, "states.length")), 2, 3); // not twice as many
    }

    private static async Task UntilAsync(MainWindow app, string so, int seconds)
    {
        for (var i = 0; i < seconds * 10; i++)
        {
            if (await AskAsync(app, $"!!({so})") == "true")
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"never: {so}");
    }

    private static async Task<string> AskAsync(MainWindow app, string what) =>
        app.Window.Controls.OfType<WebView2>().SingleOrDefault()?.CoreWebView2 is { } page ? await page.ExecuteScriptAsync(what) : "";

    /// <summary>A version with a mistake in it.</summary>
    private static Assembly Broken()
    {
        var made = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Highlr") { Version = new Version(99, 0, 1, 0) }, AssemblyBuilderAccess.Run);
        var program = made.DefineDynamicModule("Highlr").DefineType("Highlr.Program", TypeAttributes.Public);
        var code = program.DefineMethod("TakeOverAsync", MethodAttributes.Public | MethodAttributes.Static, typeof(Task), [typeof(IReadOnlyDictionary<string, object>)]).GetILGenerator();
        code.Emit(OpCodes.Ldnull);
        code.Emit(OpCodes.Throw);
        program.CreateType();
        return made;
    }

    private static async Task ServeAsync(HttpListener site)
    {
        try
        {
            while (true)
            {
                var asked = await site.GetContextAsync();
                asked.Response.ContentType = "text/html";
                await using var page = new StreamWriter(asked.Response.OutputStream);
                await page.WriteAsync(Page);
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
        {
            // it's over
        }
    }
}
