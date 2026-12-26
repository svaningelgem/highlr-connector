using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Highlr;

/// <summary>
/// Highlr.exe in the app's folder, and in the Start menu. That's the one that runs, whichever is opened: a newer one, a download say, is copied there
/// first. So a download can have any name, and can be deleted.
/// </summary>
internal sealed partial class Installed(string home, Shortcut menu)
{
    /// <summary>What it's started with by another one, after that one's own arguments: it never starts another in its turn.</summary>
    public const string Mark = "--installed";

    private readonly string exe = Path.Combine(home, "Highlr.exe");

    /// <summary>Whether it was made before that one, by the file version of both; also when there's none yet.</summary>
    public bool IsOlderThan(string opened) => !File.Exists(exe) || Made(exe) < Made(opened);

    /// <summary>
    /// Runs it, in the place of the one that's opened. False when it's that one itself, or it can't be copied or started: then the opened one goes on.
    /// </summary>
    public bool RunsInsteadOf(string opened, string[] args)
    {
        if (args is [.., Mark] || opened.Equals(exe, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            if (IsOlderThan(opened))
            {
                Take(opened);
            }

            menu.LeadTo(exe);
            using var started = Process.Start(exe, [.. args, Mark]);
            AllowSetForegroundWindow(started.Id); // its window comes in front, as this one's would
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException)
        {
            return false; // it's open, so it can't be replaced; or this PC doesn't allow it
        }
    }

    /// <summary>Puts a copy of that one in its place: all of it, or nothing.</summary>
    public void Take(string opened)
    {
        Directory.CreateDirectory(home);
        var half = $"{exe}.new";
        try
        {
            using (var from = File.OpenRead(opened))
            using (var to = File.Create(half)) // not File.Copy: that takes along what Windows noted about a download, and its warning
            {
                from.CopyTo(to);
            }

            File.Move(half, exe, true);
        }
        finally
        {
            File.Delete(half);
        }
    }

    private static Version Made(string file)
    {
        var made = FileVersionInfo.GetVersionInfo(file);
        return new Version(made.FileMajorPart, made.FileMinorPart, made.FileBuildPart, made.FilePrivatePart);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int process);
}
