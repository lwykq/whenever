// Volume of the PC and of single apps, which speakers and headphones are connected, and the music that's playing.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;

namespace Whenever
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Set; public int Id; }
    [StructLayout(LayoutKind.Sequential)] struct PropertyValue { public ushort Type; ushort a, b, c; public IntPtr Value; public IntPtr More; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropertyValue value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float level, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionManager
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr id, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr id, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out ISessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(ref Guid group, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint process);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    public class SoundDevice
    {
        public string Id, Name;
        public bool Headphones;
    }

    /// <summary>The sound of one app on one device.</summary>
    public class Session
    {
        public string Id;
        public uint Process;
        internal ISimpleVolume Volume;
        static Guid none = Guid.Empty;

        public bool Muted { get { bool muted; Volume.GetMute(out muted); return muted; } set { Volume.SetMute(value, ref none); } }
        public int Level { get { float level; Volume.GetMasterVolume(out level); return (int)Math.Round(level * 100); } set { Volume.SetMasterVolume(Math.Max(0, Math.Min(100, value)) / 100f, ref none); } }
    }

    public static class Sound
    {
        static Guid none = Guid.Empty;

        static IDeviceEnumerator Enumerator() { return (IDeviceEnumerator)new DeviceEnumerator(); }

        static List<IDevice> Active(int states)
        {
            var list = new List<IDevice>();
            IDeviceCollection devices;
            int count;
            if (Enumerator().EnumAudioEndpoints(0, states, out devices) != 0 || devices.GetCount(out count) != 0) return list;
            for (int i = 0; i < count; i++) { IDevice device; if (devices.Item(i, out device) == 0) list.Add(device); }
            return list;
        }

        /// <summary>Speakers and headphones. Connected ones, or also the ones Windows remembers.</summary>
        public static List<SoundDevice> Devices(bool remembered = false)
        {
            var list = new List<SoundDevice>();
            foreach (var device in Active(remembered ? 1 | 8 : 1))
            {
                var found = new SoundDevice();
                IPropertyStore store;
                if (device.GetId(out found.Id) != 0 || device.OpenPropertyStore(0, out store) != 0) continue;
                string label = Text(store, "A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
                found.Name = Text(store, "026E516E-B814-414B-83CD-856D6FEF4822", 2);
                if (string.IsNullOrEmpty(found.Name)) found.Name = label;
                if (string.IsNullOrEmpty(found.Name)) continue;
                int form = Number(store, "1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E", 0); // 3 is headphones, 5 a headset
                string all = (label + " " + found.Name).ToLowerInvariant();
                found.Headphones = form == 3 || form == 5 || new[] { "headphone", "headset", "airpod", "earbud", "earphone", " buds" }.Any(all.Contains);
                list.Add(found);
            }
            return list;
        }

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropertyValue value);

        static string Text(IPropertyStore store, string set, int id)
        {
            var key = new PropertyKey { Set = new Guid(set), Id = id };
            PropertyValue value;
            if (store.GetValue(ref key, out value) != 0) return "";
            string text = value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : "";
            PropVariantClear(ref value);
            return text ?? "";
        }

        static int Number(IPropertyStore store, string set, int id)
        {
            var key = new PropertyKey { Set = new Guid(set), Id = id };
            PropertyValue value;
            if (store.GetValue(ref key, out value) != 0) return -1;
            int number = value.Type == 19 ? (int)value.Value.ToInt64() : -1;
            PropVariantClear(ref value);
            return number;
        }

        // -- the whole PC --

        static IEndpointVolume Main(string id)
        {
            IDevice device;
            object volume;
            var type = typeof(IEndpointVolume).GUID;
            int failed = string.IsNullOrEmpty(id) ? Enumerator().GetDefaultAudioEndpoint(0, 1, out device) : Enumerator().GetDevice(id, out device);
            if (failed != 0 || device.Activate(ref type, 23, IntPtr.Zero, out volume) != 0) throw new Problem("There are no speakers or headphones connected.");
            return (IEndpointVolume)volume;
        }

        public static string Default()
        {
            IDevice device;
            string id;
            return Enumerator().GetDefaultAudioEndpoint(0, 1, out device) == 0 && device.GetId(out id) == 0 ? id : "";
        }

        public static int GetLevel(string device) { float level; Main(device).GetMasterVolumeLevelScalar(out level); return (int)Math.Round(level * 100); }
        public static void SetLevel(string device, int percent) { Main(device).SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(100, percent)) / 100f, ref none); }
        public static bool GetMute(string device) { bool muted; Main(device).GetMute(out muted); return muted; }
        public static void SetMute(string device, bool muted) { Main(device).SetMute(muted, ref none); }

        // -- single apps --

        public static List<Session> Sessions(HashSet<uint> processes)
        {
            var list = new List<Session>();
            var type = typeof(ISessionManager).GUID;
            foreach (var device in Active(1))
            {
                object manager;
                ISessionEnumerator sessions;
                int count;
                if (device.Activate(ref type, 23, IntPtr.Zero, out manager) != 0 || ((ISessionManager)manager).GetSessionEnumerator(out sessions) != 0 || sessions.GetCount(out count) != 0) continue;
                for (int i = 0; i < count; i++)
                {
                    object session;
                    if (sessions.GetSession(i, out session) != 0) continue;
                    var control = (ISessionControl)session;
                    uint process;
                    string id;
                    int state;
                    control.GetProcessId(out process);
                    if (process == 0 || !processes.Contains(process) || control.GetState(out state) == 0 && state == 2 || control.GetSessionInstanceIdentifier(out id) != 0) continue;
                    list.Add(new Session { Id = id, Process = process, Volume = (ISimpleVolume)session });
                }
            }
            return list;
        }

        // -- music --

        static T Wait<T>(IAsyncOperation<T> operation)
        {
            for (int i = 0; i < 300 && operation.Status == AsyncStatus.Started; i++) Thread.Sleep(10);
            if (operation.Status != AsyncStatus.Completed) throw new Problem("Windows didn't answer about the music.");
            return operation.GetResults();
        }

        static IReadOnlyList<GlobalSystemMediaTransportControlsSession> Players()
        {
            return Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetSessions();
        }

        static bool Plays(GlobalSystemMediaTransportControlsSession player)
        {
            var info = player.GetPlaybackInfo();
            return info != null && info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }

        public static bool Playing() { try { return Players().Any(Plays); } catch { return false; } }

        /// <summary>Pauses everything that plays, and says which ones, so the same ones can go on later.</summary>
        public static List<string> Pause()
        {
            var paused = new List<string>();
            foreach (var player in Players().Where(Plays)) if (Wait(player.TryPauseAsync())) paused.Add(player.SourceAppUserModelId);
            return paused;
        }

        /// <summary>Plays again. Without names, the one Windows shows as the current one.</summary>
        public static bool Play(ICollection<string> only)
        {
            if (only == null)
            {
                var current = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetCurrentSession();
                return current != null && (Plays(current) || Wait(current.TryPlayAsync()));
            }
            bool any = false;
            foreach (var player in Players()) if (only.Contains(player.SourceAppUserModelId) && !Plays(player)) any |= Wait(player.TryPlayAsync());
            return any;
        }

        public static bool Next()
        {
            var current = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetCurrentSession();
            return current != null && Wait(current.TrySkipNextAsync());
        }
    }
}
