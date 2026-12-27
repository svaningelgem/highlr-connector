using System.Runtime.InteropServices;

namespace Highlr;

/// <summary>A key by Windows' number for it, with others held down: 1 is Alt, 2 Ctrl, 4 Shift, 8 the Windows key, together their sum.</summary>
internal sealed record Key(int Code, int With = 0)
{
    private const int Alt = 1, Ctrl = 2, Windows = 8;

    /// <summary>
    /// Whether it writes something: a letter, a digit, a sign. Such a key is never heard: whoever gets into the site doesn't get to know what's typed on this PC.
    /// </summary>
    public bool Types => (With & (Alt | Ctrl | Windows)) == 0 && Code is 0x20 or (>= 0x30 and <= 0x5A) or (>= 0x60 and <= 0x6F) or >= 0xBA;
}

/// <summary>Keys that are heard whatever program is in front, a game say. That one doesn't get them meanwhile.</summary>
internal sealed partial class Keys : IMessageFilter
{
    private const int Most = 8, Pressed = 0x0312;
    private const uint Once = 0x4000; // however long it's held down

    private List<string> names = [];

    /// <summary>One was pressed: what the page calls it.</summary>
    public event Action<string>? Heard;

    /// <summary>Those that are listened to.</summary>
    public IReadOnlyList<string> Names => names;

    /// <summary>
    /// Listens to these, by the page's names for them, and to none of those before. On the window's thread. ArgumentException when one can't be: another
    /// program has it, or it's for typing. The others are heard then.
    /// </summary>
    public void Listen(IReadOnlyDictionary<string, Key> keys)
    {
        for (var id = 0; id < names.Count; id++)
        {
            UnregisterHotKey(0, id);
        }

        names = [];
        var (typing, taken) = (keys.Where(key => key.Value.Types).Select(key => key.Key).ToList(), new List<string>());
        foreach (var (name, key) in keys.Where(key => !key.Value.Types).Take(Most))
        {
            if (RegisterHotKey(0, names.Count, (uint)(key.With & 0xF) | Once, (uint)key.Code))
            {
                names.Add(name);
            }
            else
            {
                taken.Add(name);
            }
        }

        if (typing.Count > 0)
        {
            throw new ArgumentException("That key is for typing: take an F key, or hold Ctrl or Alt with it.");
        }

        if (taken.Count > 0)
        {
            throw new ArgumentException("Another program has that key: take another one.");
        }
    }

    /// <inheritdoc/>
    public bool PreFilterMessage(ref Message message)
    {
        if (message.Msg != Pressed || message.WParam >= names.Count)
        {
            return false;
        }

        Heard?.Invoke(names[(int)message.WParam]);
        return true;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint with, uint code);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);
}
