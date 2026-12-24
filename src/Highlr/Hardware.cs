using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Highlr;

/// <summary>A microphone: its name, and the id OBS knows it by.</summary>
public sealed record Microphone(string Name, string Id)
{
    /// <summary>Whichever Windows uses.</summary>
    public static readonly Microphone Default = new("Windows' default microphone", "default");
}

/// <summary>What's in this PC.</summary>
internal static partial class Hardware
{
    private const string Capture = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";
    private const string EndpointName = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string DeviceName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
    private const string Displays = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const uint PresentOfClass = 0x100 | 0x200;

    /// <summary>The microphones that are plugged in and on, after Windows' default.</summary>
    public static List<Microphone> Microphones()
    {
        using var devices = Registry.LocalMachine.OpenSubKey(Capture);
        var found = new List<Microphone> { Microphone.Default };
        foreach (var id in devices?.GetSubKeyNames() ?? [])
        {
            using var device = devices!.OpenSubKey(id);
            using var names = device?.OpenSubKey("Properties");
            if (device?.GetValue("DeviceState") is 1 && names?.GetValue(EndpointName) is string endpoint)
            {
                found.Add(new Microphone($"{endpoint} ({names.GetValue(DeviceName)})", $"{{0.0.1.00000000}}.{id}"));
            }
        }

        return found;
    }

    /// <summary>The graphics cards in it now, as Windows numbers them: PCI\VEN_(who made it)&amp;DEV_...</summary>
    public static unsafe List<string> GraphicsCards()
    {
        if (CM_Get_Device_ID_List_SizeW(out var size, Displays, PresentOfClass) != 0 || size == 0)
        {
            return [];
        }

        var ids = new char[size];
        fixed (char* list = ids)
        {
            return CM_Get_Device_ID_ListW(Displays, list, size, PresentOfClass) == 0 ? [.. new string(ids).Split('\0', StringSplitOptions.RemoveEmptyEntries)] : [];
        }
    }

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int CM_Get_Device_ID_ListW(string filter, char* list, uint size, uint flags);
}
