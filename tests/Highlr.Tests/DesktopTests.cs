using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Xunit;

namespace Highlr.Tests;

/// <summary>Nothing else runs beside these: they need the desktop's focus for themselves.</summary>
[CollectionDefinition(nameof(DesktopTests), DisableParallelization = true)]
[Collection(nameof(DesktopTests))]
public sealed class DesktopTests : IDisposable
{
    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    [Theory]
    [InlineData("as it was", 100, 50, 1920, 0, 1920, 1040, 2020, 50, 1100, 860)]
    [InlineData("on a bigger one above", 100, 50, 0, -1440, 2560, 1400, 100, -1390, 1100, 860)]
    [InlineData("on a small one to the left", 700, 100, -1280, 0, 1280, 680, -1100, 0, 1100, 680)]
    [InlineData("half off its screen", -300, 900, 1920, 0, 1920, 1040, 1920, 180, 1100, 860)]
    public void AWindowGoesToAnotherScreenAndFitsThere(string how, int x, int y, int left, int top, int wide, int high, int newX, int newY, int newWide, int newHigh)
    {
        var there = Desktop.Moved(new Rectangle(x, y, 1100, 860), new Rectangle(0, 0, 1920, 1040), new Rectangle(left, top, wide, high));
        Assert.True(new Rectangle(newX, newY, newWide, newHigh) == there, $"{how}: {there}");
    }

    /// <summary>The game has the one screen, so the app gets all of the other, however big it was.</summary>
    [Theory]
    [InlineData(FormWindowState.Normal)]
    [InlineData(FormWindowState.Maximized)]
    public void AWindowThatMakesWayFillsTheOtherScreen(FormWindowState was)
    {
        var (now, there) = (FormWindowState.Minimized, false);
        var desktop = new Thread(() =>
        {
            var area = Screen.PrimaryScreen!.WorkingArea;
            using var app = new Form { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(area.X + 40, area.Y + 30, 500, 400), WindowState = was };
            app.Show();
            Desktop.Move(app, area, area);
            (now, there) = (app.WindowState, app.Bounds.Contains(area) && area.Contains(app.RestoreBounds));
        });
        desktop.SetApartmentState(ApartmentState.STA);
        desktop.Start();
        Assert.True(desktop.Join(TimeSpan.FromSeconds(30)));
        Assert.Equal((FormWindowState.Maximized, true), (now, there));
    }

    /// <summary>A real click in a real page, and another program's window: Windows gives the focus only to who's in use.</summary>
    [Theory]
    [InlineData("Normal")]
    [InlineData("Minimized")]
    public async Task AClickInThePageGivesTheGameTheFocus(string state)
    {
        var title = $"game {Guid.NewGuid()}";
        using var game = Process.Start(new ProcessStartInfo("powershell")
        {
            CreateNoWindow = true,
            ArgumentList =
            {
                "-NoProfile", "-Command",
                $"Add-Type -AssemblyName System.Windows.Forms; [void](New-Object Windows.Forms.Form -Property @{{ Text = '{title}'; WindowState = '{state}' }}).ShowDialog()",
            },
        })!;
        var front = new TaskCompletionSource<string>();
        var desktop = new Thread(() =>
        {
            using var app = new Form { Text = "The app", StartPosition = FormStartPosition.CenterScreen, TopMost = true };
            app.Shown += async (_, _) =>
            {
                try
                {
                    front.SetResult(await ClickAsync(app, title));
                }
                catch (Exception e)
                {
                    front.SetException(e);
                }

                app.Close();
            };
            Application.Run(app);
        });
        desktop.SetApartmentState(ApartmentState.STA);
        desktop.Start();
        var last = await front.Task.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        game.Kill();
        Assert.SkipWhen(last.Length == 0, "nobody's at this desktop, so no window is in front");
        Assert.Equal(title, last);
    }

    /// <summary>OBS does that: it takes the focus while it starts, though it shows no window.</summary>
    [Fact]
    public async Task WhatTheAppStartsDoesNotTakeTheFocusFromTheGame()
    {
        static Process Script(string script) => Process.Start(new ProcessStartInfo("powershell")
        {
            CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            ArgumentList = { "-NoProfile", "-Command", "Add-Type -AssemblyName System.Windows.Forms; " + script },
        })!;
        static string Front() => Desktop.Windows(true).Find(window => window.Front)?.Title ?? "";

        var title = $"game {Guid.NewGuid()}";
        using var game = Script($"[void](New-Object Windows.Forms.Form -Property @{{ Text = '{title}' }}).ShowDialog()");
        var front = new TaskCompletionSource<string>();
        var desktop = new Thread(() =>
        {
            using var app = new Form { Text = "The app", StartPosition = FormStartPosition.CenterScreen, TopMost = true };
            app.Shown += async (_, _) =>
            {
                try
                {
                    Cursor.Position = app.PointToScreen(new Point(app.ClientSize.Width / 2, app.ClientSize.Height / 2));
                    mouse_event(2, 0, 0, 0, 0);
                    mouse_event(4, 0, 0, 0, 0);
                    await Task.Delay(500);
                    using var obs = Script(
                        "Add-Type -Namespace Win -Name Api -MemberDefinition '[DllImport(\"user32.dll\")] public static extern bool SetForegroundWindow(IntPtr window);'; "
                        + "$hidden = (New-Object Windows.Forms.Form -Property @{ Text = 'OBS' }).Handle; 'there'; [void][Console]::In.ReadLine(); "
                        + "[void][Win.Api]::SetForegroundWindow($hidden); 'tried'; [void][Console]::In.ReadLine()");
                    await obs.StandardOutput.ReadLineAsync();
                    Window? window;
                    while ((window = Desktop.Windows().Find(window => window.Title == title)) is null)
                    {
                        await Task.Delay(100);
                    }

                    Desktop.Focus(window);
                    await Task.Delay(500);
                    await obs.StandardInput.WriteLineAsync("now");
                    await obs.StandardOutput.ReadLineAsync();
                    await Task.Delay(500);
                    front.SetResult(Front());
                    obs.Kill();
                }
                catch (Exception e)
                {
                    front.SetException(e);
                }

                app.Close();
            };
            Application.Run(app);
        });
        desktop.SetApartmentState(ApartmentState.STA);
        desktop.Start();
        var last = await front.Task.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        game.Kill();
        Assert.SkipWhen(last.Length == 0, "nobody's at this desktop, so no window is in front");
        Assert.Equal(title, last);
    }

    /// <summary>The window in front once the page's button was clicked and that game got the focus; "" when none is at this desktop.</summary>
    private async Task<string> ClickAsync(Form app, string game)
    {
        static string Front() => Desktop.Windows().Find(window => window.Front)?.Title ?? "";

        app.Activate();
        await Task.Delay(500);
        if (Front().Length == 0)
        {
            return "";
        }

        using var browser = new WebView2 { Dock = DockStyle.Fill };
        app.Controls.Add(browser);
        await browser.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(userDataFolder: scratch.At("browser")));
        var (core, shown, clicked) = (browser.CoreWebView2, new TaskCompletionSource(), new TaskCompletionSource());
        using var itself = Process.GetProcessById((int)core.BrowserProcessId);
        core.NavigationCompleted += (_, _) => shown.TrySetResult();
        core.WebMessageReceived += (_, _) => clicked.TrySetResult();
        core.NavigateToString("<button style='position: fixed; inset: 0; width: 100%' onclick='chrome.webview.postMessage(1)'>Go live</button>");
        await shown.Task;
        Window? window;
        while ((window = Desktop.Windows().Find(window => window.Title == game)) is null)
        {
            await Task.Delay(100);
        }

        app.Activate();
        Cursor.Position = browser.PointToScreen(new Point(browser.Width / 2, browser.Height / 2));
        while (!clicked.Task.IsCompleted) // the page takes no click in its first moments
        {
            mouse_event(2, 0, 0, 0, 0);
            mouse_event(4, 0, 0, 0, 0);
            await Task.WhenAny(clicked.Task, Task.Delay(500));
        }

        Desktop.Focus(window);
        await Task.Delay(1000);
        var last = Front();
        browser.Dispose();
        await itself.WaitForExitAsync(); // it keeps files open in its folder
        return last;
    }

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint what, uint x, uint y, uint data, nuint extra);
}
