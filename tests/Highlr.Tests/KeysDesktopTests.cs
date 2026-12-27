using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace Highlr.Tests;

/// <summary>Real keys and windows, with another program in front.</summary>
[Collection(nameof(DesktopTests))]
public sealed class KeysDesktopTests
{
    private const byte F9 = 0x78, M = 0x4D, Ctrl = 0x11;

    [Fact]
    public async Task AKeyIsHeardWhileAnotherProgramIsInFront()
    {
        var heard = new List<string>();
        await WithAsync(async (app, keys) =>
        {
            keys.Heard += heard.Add;
            keys.Listen(new Dictionary<string, Key> { ["mute"] = new(F9), ["clip"] = new(M, 2) });
            Press(F9);
            Press(M); // typed there
            Press(Ctrl, M);
            await Task.Delay(300);
            keys.Listen(new Dictionary<string, Key> { ["clip"] = new(F9) });
            Press(Ctrl, M);
            Press(F9);
            await Task.Delay(300);
            keys.Listen(new Dictionary<string, Key>());
            Press(F9);
            await Task.Delay(300);
        });
        Assert.Equal(["mute", "clip", "clip"], heard);
    }

    /// <summary>The player opens the app once more: this program had the last click, so Windows lets it.</summary>
    [Theory]
    [InlineData(FormWindowState.Normal)]
    [InlineData(FormWindowState.Minimized)]
    public async Task TheWindowThatsOpenComesInFront(FormWindowState was)
    {
        var (before, after, now) = ("", "", FormWindowState.Minimized);
        await WithAsync(async (app, _) =>
        {
            app.WindowState = was;
            await Task.Delay(300);
            before = Desktop.Windows().Find(window => window.Front)?.Title ?? "";
            Press(0x87); // Windows takes that for the player's own doing, from here
            Desktop.Raise(Assert.Single(Desktop.Windows(), window => window.IsApp));
            await Task.Delay(500);
            (after, now) = (Desktop.Windows().Find(window => window.Front)?.Title ?? "", app.WindowState);
        });
        Assert.SkipWhen(before.Length == 0, "nobody's at this desktop, so no window is in front");
        Assert.NotEqual("Highlr", before);
        Assert.Equal(("Highlr", FormWindowState.Normal), (after, now));
    }

    /// <summary>With the app's window open, and another program's in front of it.</summary>
    private static async Task WithAsync(Func<Form, Keys, Task> act)
    {
        var title = $"game {Guid.NewGuid()}";
        using var game = Process.Start(new ProcessStartInfo("powershell")
        {
            CreateNoWindow = true,
            ArgumentList =
            {
                "-NoProfile", "-Command",
                $"Add-Type -AssemblyName System.Windows.Forms; [void](New-Object Windows.Forms.Form -Property @{{ Text = '{title}'; TopMost = $true }}).ShowDialog()",
            },
        })!;
        var done = new TaskCompletionSource();
        var desktop = new Thread(() =>
        {
            var keys = new Keys();
            Application.AddMessageFilter(keys);
            using var app = new Form { Text = "Highlr" };
            app.Shown += async (_, _) =>
            {
                try
                {
                    Window? window;
                    while ((window = Desktop.Windows().Find(window => window.Title == title)) is null)
                    {
                        await Task.Delay(100);
                    }

                    Desktop.Raise(window);
                    await Task.Delay(300);
                    await act(app, keys);
                    done.SetResult();
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }

                app.Close();
            };
            Application.Run(app);
        });
        desktop.SetApartmentState(ApartmentState.STA);
        desktop.Start();
        try
        {
            await done.Task.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        }
        finally
        {
            game.Kill();
        }
    }

    private static void Press(params byte[] codes)
    {
        foreach (var code in codes)
        {
            keybd_event(code, 0, 0, 0);
        }

        foreach (var code in codes.Reverse())
        {
            keybd_event(code, 0, 2, 0);
        }
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte code, byte scan, uint how, nuint extra);
}
