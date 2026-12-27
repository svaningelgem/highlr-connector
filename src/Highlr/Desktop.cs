using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace Highlr;

/// <summary>
/// A window on the desktop: the program it's of, its class and title, how big it is; whether it's the one in use, and
/// whether it's full screen: over all of its screen, without a title bar.
/// </summary>
public sealed record Window(nint Handle, int Process, string Program, string Class, string Title, int Area, bool Front = false, bool Full = false)
{
    /// <summary>The program's file name: how OBS finds a game's window.</summary>
    public string Exe => Path.GetFileName(Program);

    /// <summary>Whether it's this app's, open already.</summary>
    public bool IsApp =>
        Title.StartsWith(MainWindow.Name, StringComparison.Ordinal) && Class.StartsWith("WindowsForms10.", StringComparison.Ordinal)
        && FileSystemName.MatchesSimpleExpression("Highlr*.exe", Exe);

    /// <summary>The window as OBS names one: title:class:program, their own colons written otherwise.</summary>
    public string ForObs => $"{Encoded(Title)}:{Encoded(Class)}:{Encoded(Exe)}";

    private static string Encoded(string part) => part.Replace("#", "#22").Replace(":", "#3A");
}

/// <summary>What Windows says about the windows on the desktop.</summary>
internal static partial class Desktop
{
    private const uint LimitedInformation = 0x1000;
    private const uint CloseMessage = 0x0010;
    private const int Style = -16;
    private const int TitleBar = 0x00C00000;
    private const int Restored = 9;
    private const uint Locked = 1;
    private const uint Unlocked = 2;

    /// <summary>The windows on the desktop, front to back; with <paramref name="hidden"/> those that don't show too (OBS in the tray).</summary>
    public static unsafe List<Window> Windows(bool hidden = false)
    {
        var found = new List<Window>();
        var programs = new Dictionary<uint, string>();
        var front = GetForegroundWindow();
        EnumWindows((handle, _) =>
        {
            var text = stackalloc char[512];
            var title = new string(text, 0, GetWindowTextW(handle, text, 512));
            if (title.Length > 0 && (hidden || IsWindowVisible(handle)))
            {
                GetWindowThreadProcessId(handle, out var process);
                if (!programs.TryGetValue(process, out var program))
                {
                    programs[process] = program = ProgramOf(process);
                }

                GetWindowRect(handle, out var at);
                var type = new string(text, 0, GetClassNameW(handle, text, 512));
                var area = Math.Max(0, at.Right - at.Left) * Math.Max(0, at.Bottom - at.Top);
                var full = Rectangle.FromLTRB(at.Left, at.Top, at.Right, at.Bottom).Contains(Screen.FromHandle(handle).Bounds)
                    && (GetWindowLongW(handle, Style) & TitleBar) != TitleBar;
                found.Add(new Window(handle, (int)process, program, type, title, area, handle == front, full));
            }

            return true;
        }, 0);
        return found;
    }

    /// <summary>Asks a window to close, as its own X does.</summary>
    public static void Close(Window window) => PostMessageW(window.Handle, CloseMessage, 0, 0);

    /// <summary>Gives a window the focus, opened again if it was minimized: Windows allows that only to who has it, or was just started by the player.</summary>
    public static void Raise(Window window)
    {
        if (IsIconic(window.Handle))
        {
            ShowWindowAsync(window.Handle, Restored);
        }

        SetForegroundWindow(window.Handle);
    }

    /// <summary>The same, and no program takes the focus from there until <see cref="Release"/>, or a click on another window.</summary>
    public static void Focus(Window window)
    {
        Raise(window);
        LockSetForegroundWindow(Locked);
    }

    /// <summary>Programs can take the focus again.</summary>
    public static void Release() => LockSetForegroundWindow(Unlocked);

    /// <summary>Where a window goes on another screen: as far from the corner as on the one it was on, no bigger than fits there.</summary>
    public static Rectangle Moved(Rectangle window, Rectangle from, Rectangle to)
    {
        var (width, height) = (Math.Min(window.Width, to.Width), Math.Min(window.Height, to.Height));
        return new Rectangle(
            Math.Clamp(to.X + window.X - from.X, to.X, to.Right - width), Math.Clamp(to.Y + window.Y - from.Y, to.Y, to.Bottom - height), width, height);
    }

    /// <summary>Takes a window to another screen, and fills that one with it.</summary>
    public static void Move(Form window, Rectangle from, Rectangle to)
    {
        window.WindowState = FormWindowState.Normal; // a maximized one doesn't leave its screen
        window.Bounds = Moved(window.Bounds, from, to);
        window.Bounds = Moved(window.Bounds, to, to); // once more: Windows may have scaled it for that screen
        window.WindowState = FormWindowState.Maximized;
    }

    /// <summary>A program's path, a protected game's too; "" when Windows won't say.</summary>
    private static unsafe string ProgramOf(uint process)
    {
        var handle = OpenProcess(LimitedInformation, false, process);
        if (handle == 0)
        {
            return "";
        }

        try
        {
            var path = stackalloc char[1024];
            var size = 1024;
            return QueryFullProcessImageNameW(handle, 0, path, ref size) ? new string(path, 0, size) : "";
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private delegate bool EachWindow(nint handle, nint parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(EachWindow each, nint parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    private static unsafe partial int GetWindowTextW(nint window, char* text, int size);

    [LibraryImport("user32.dll")]
    private static unsafe partial int GetClassNameW(nint window, char* text, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Box box);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LockSetForegroundWindow(uint how);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindowAsync(nint window, int how);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowLongW(nint window, int what);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint window, uint message, nint first, nint second);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageNameW(nint process, uint flags, char* path, ref int size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
