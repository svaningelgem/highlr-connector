using System.Runtime.InteropServices;

namespace Highlr;

/// <summary>How loud a microphone is before a stream: during one, OBS says it. Only that leaves here, nothing of what's heard.</summary>
internal static class Ear
{
    private const int Capture = 1, Calls = 2, Anywhere = 23, Silent = 2;
    private const long Second = 10_000_000;

    private static readonly TimeSpan Moment = TimeSpan.FromMilliseconds(50), Later = TimeSpan.FromSeconds(1);

    /// <summary>Windows' list of them. No class of our own: a process gets the same list each time, also from another version of the app, whose class it'd be.</summary>
    private static readonly Type Devices = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!;

    /// <summary>
    /// Listens to a microphone, with the filters it would have on a stream, until there's none to listen to. What's told is the loudest sample of each
    /// moment: 1 is as loud as can be, 0 is nothing, also from a microphone that can't be opened: it's unplugged, kept by another program, or shut off in
    /// Windows' settings.
    /// </summary>
    public static Task ListenAsync(Func<Source?> to, IProgress<double> tells) => Task.Run(async () => // not on the window's thread: some take seconds to open
    {
        while (to() is { } source)
        {
            try
            {
                using var microphone = new Open(source.Device);
                using var moments = new PeriodicTimer(Moment);
                while (to() is { } now && now.Device == source.Device && await moments.WaitForNextTickAsync())
                {
                    tells.Report(microphone.Loudest(now));
                }
            }
            catch (Exception e) when (e is COMException or UnauthorizedAccessException or ArgumentException)
            {
                tells.Report(0);
                await Task.Delay(Later);
            }
        }
    });

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices
    {
        void EnumAudioEndpoints();

        IDevice GetDefaultAudioEndpoint(int flow, int role);

        IDevice GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object Activate(in Guid what, int where, nint parameters);

        void OpenPropertyStore();

        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetId();
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(int alone, uint how, long buffer, long period, nint format, nint session);

        void GetBufferSize();

        void GetStreamLatency();

        void GetCurrentPadding();

        void IsFormatSupported();

        nint GetMixFormat();

        void GetDevicePeriod();

        void Start();

        void Stop();

        void Reset();

        void SetEventHandle();

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetService(in Guid what);
    }

    [ComImport]
    [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        void GetBuffer(out nint samples, out uint frames, out uint flags, out ulong position, out ulong time);

        void ReleaseBuffer(uint frames);

        uint GetNextPacketSize();
    }

    /// <summary>A microphone that's open, as other programs may have it too.</summary>
    private sealed class Open : IDisposable
    {
        private readonly IAudioClient client;
        private readonly IAudioCaptureClient heard;
        private readonly int channels, rate;
        private Filter[] filters = [];
        private Func<double, double> through = sample => sample;

        public Open(string id)
        {
            var devices = (IDevices)Activator.CreateInstance(Devices)!;
            // Windows' own is the one for calls, as it is for OBS. Opened by its id: by that role, Windows takes it for a call and turns the game down
            var device = devices.GetDevice(id == Microphone.Default.Id ? devices.GetDefaultAudioEndpoint(Capture, Calls).GetId() : id);
            client = (IAudioClient)device.Activate(typeof(IAudioClient).GUID, Anywhere, 0);
            var format = client.GetMixFormat(); // Windows' own for all programs: 32-bit floating point
            (channels, rate) = (Marshal.ReadInt16(format, 2), Marshal.ReadInt32(format, 4));
            client.Initialize(0, 0, Second, 0, format, 0);
            Marshal.FreeCoTaskMem(format);
            heard = (IAudioCaptureClient)client.GetService(typeof(IAudioCaptureClient).GUID);
            client.Start();
        }

        /// <summary>The loudest sample since the last time, through that source's filters.</summary>
        public unsafe double Loudest(Source source)
        {
            if (source.Filters != filters)
            {
                (filters, through) = (source.Filters, Loudness.Through(source.Filters, rate));
            }

            var loudest = 0.0;
            while (heard.GetNextPacketSize() > 0)
            {
                heard.GetBuffer(out var samples, out var frames, out var flags, out _, out _);
                var all = new ReadOnlySpan<float>((void*)samples, (flags & Silent) == 0 ? (int)frames * channels : 0);
                for (var frame = 0; frame < all.Length; frame += channels)
                {
                    var sample = 0.0; // the loudest of its channels
                    foreach (var one in all.Slice(frame, channels))
                    {
                        sample = Math.Abs(one) > Math.Abs(sample) ? one : sample;
                    }

                    loudest = Math.Max(loudest, Math.Abs(through(sample)));
                }

                heard.ReleaseBuffer(frames);
            }

            return loudest;
        }

        public void Dispose()
        {
            client.Stop();
            Marshal.ReleaseComObject(heard);
            Marshal.ReleaseComObject(client);
        }
    }
}
