using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Highlr;

/// <summary>A shortcut to the app, in one of Windows' folders.</summary>
internal sealed class Shortcut(string folder)
{
    /// <summary>Where there can be one, by the name a page has for it.</summary>
    public static readonly IReadOnlyDictionary<string, Shortcut> Places = new Dictionary<string, Shortcut>
    {
        ["menu"] = new(Environment.GetFolderPath(Environment.SpecialFolder.Programs)),
        ["desktop"] = new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
    };

    private readonly string file = Path.Combine(folder, "Highlr.lnk");

    public bool IsThere => File.Exists(file);

    /// <summary>Makes it, or has the one that's there lead to that program from now on.</summary>
    public void LeadTo(string program)
    {
        var link = (IShellLink)new ShellLink();
        link.SetPath(program);
        ((IPersistFile)link).Save(file, true);
    }

    public void Remove() => File.Delete(file);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void _VtblGap1_17(); // the 17 before it

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
