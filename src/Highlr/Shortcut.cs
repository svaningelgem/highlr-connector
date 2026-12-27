using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Highlr;

/// <summary>
/// The shortcuts to a Highlr.exe in one of Windows' folders. The player may have made one, to a download say: where it leads counts, not what it's called.
/// </summary>
internal sealed class Shortcut(string folder)
{
    /// <summary>Where a page can have one, by its name for it.</summary>
    public static readonly IReadOnlyDictionary<string, Shortcut> Places = new Dictionary<string, Shortcut>
    {
        ["menu"] = new(Environment.GetFolderPath(Environment.SpecialFolder.Programs)),
        ["desktop"] = new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
    };

    /// <summary>Those places, and the taskbar.</summary>
    public static readonly IReadOnlyList<Shortcut> Everywhere =
    [
        .. Places.Values,
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar")),
    ];

    /// <summary>Where each led when it was read, by when it was written: a page hears each second whether there's one.</summary>
    private static readonly ConcurrentDictionary<(string File, DateTime Written), string> Known = new();

    public bool IsThere => Found().Any();

    /// <summary>Has those that are there lead to that program, or makes one.</summary>
    public void LeadTo(string program)
    {
        if (IsThere)
        {
            Mend(program);
        }
        else
        {
            Save((IShellLink)new ShellLink(), Path.Combine(folder, "Highlr.lnk"), program);
        }
    }

    /// <summary>Has those that are there lead to that program.</summary>
    public void Mend(string program)
    {
        foreach (var (file, target) in Found())
        {
            if (target.Equals(program, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                Save(Open(file), file, program);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException)
            {
                // it can't be changed: it leads where it did
            }
        }
    }

    public void Remove()
    {
        foreach (var (file, _) in Found())
        {
            File.Delete(file);
        }
    }

    /// <summary>Those that are there, and where each leads. Windows names one after its file: "Highlr (1).exe - Shortcut" say, in its own language.</summary>
    private IEnumerable<(string File, string Target)> Found() =>
        from file in Directory.Exists(folder) ? Directory.GetFiles(folder, "*Highlr*.lnk") : []
        let target = Known.GetOrAdd((file, File.GetLastWriteTimeUtc(file)), _ => Target(file))
        where FileSystemName.MatchesSimpleExpression("Highlr*.exe", Path.GetFileName(target))
        select (file, target);

    /// <summary>Where a shortcut leads; "" when that's no file, or it can't be read.</summary>
    private static unsafe string Target(string file)
    {
        try
        {
            var path = stackalloc char[1024];
            Open(file).GetPath(path, 1024, 0, 0);
            return new string(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException)
        {
            return "";
        }
    }

    private static IShellLink Open(string file)
    {
        var link = (IShellLink)new ShellLink();
        ((IPersistFile)link).Load(file, 0);
        return link;
    }

    private static void Save(IShellLink link, string file, string program)
    {
        link.SetPath(program);
        link.SetWorkingDirectory(Path.GetDirectoryName(program)!);
        ((IPersistFile)link).Save(file, true);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        unsafe void GetPath(char* file, int size, nint data, uint how);

        void _VtblGap1_5(); // so many it has in between

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);

        void _VtblGap2_10();

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
