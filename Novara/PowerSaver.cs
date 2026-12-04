using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NovaAFK
{
    /// <summary>
    /// Strømsparetilstand for Roblox: Windows' effektivitetstilstand (EcoQoS + lavere prioritet,
    /// det samme som Jobliste gør) og lyden slået fra. Alt sættes tilbage, når Nova stopper.
    /// </summary>
    internal static class PowerSaver
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<int> Throttled = new HashSet<int>();
        private static readonly HashSet<int> Muted = new HashSet<int>();

        /// <summary>Kan kaldes igen og igen - gør kun det, der mangler (lyden kan først slås fra, når Roblox spiller noget).</summary>
        public static void Apply(int pid)
        {
            lock (Gate)
            {
                if (!Throttled.Contains(pid) && SetEfficiency(pid, true)) Throttled.Add(pid);
                if (!Muted.Contains(pid) && SetMute(pid, true)) Muted.Add(pid);
            }
        }

        public static void Restore(int pid)
        {
            lock (Gate)
            {
                if (Throttled.Remove(pid)) SetEfficiency(pid, false);
                if (Muted.Remove(pid)) SetMute(pid, false);
            }
        }

        // ---------- Effektivitetstilstand ----------

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_POWER_THROTTLING_STATE { public uint Version, ControlMask, StateMask; }

        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetPriorityClass(IntPtr h, uint priority);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessInformation(IntPtr h, int infoClass, ref PROCESS_POWER_THROTTLING_STATE info, uint size);

        private const uint PROCESS_SET_INFORMATION = 0x0200, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint NORMAL_PRIORITY_CLASS = 0x20, BELOW_NORMAL_PRIORITY_CLASS = 0x4000;
        private const int ProcessPowerThrottling = 4;
        private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

        private static bool SetEfficiency(int pid, bool on)
        {
            IntPtr h = OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                var state = new PROCESS_POWER_THROTTLING_STATE
                {
                    Version = 1,
                    ControlMask = on ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0, // 0 = lad Windows bestemme igen
                    StateMask = on ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0
                };
                bool a = SetProcessInformation(h, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf(state));
                bool b = SetPriorityClass(h, on ? BELOW_NORMAL_PRIORITY_CLASS : NORMAL_PRIORITY_CLASS);
                return a || b;
            }
            finally { CloseHandle(h); }
        }

        // ---------- Lyd (Windows' lydmixer) ----------

        private static bool SetMute(int pid, bool mute)
        {
            bool any = false;
            try
            {
                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                enumerator.EnumAudioEndpoints(0 /*render*/, 1 /*active*/, out var devices);
                devices.GetCount(out int count);
                for (int d = 0; d < count; d++)
                {
                    try
                    {
                        devices.Item(d, out var device);
                        var iid = typeof(IAudioSessionManager2).GUID;
                        device.Activate(ref iid, 0x17, IntPtr.Zero, out object o);
                        var manager = (IAudioSessionManager2)o;
                        manager.GetSessionEnumerator(out var sessions);
                        sessions.GetCount(out int n);
                        for (int i = 0; i < n; i++)
                        {
                            try
                            {
                                sessions.GetSession(i, out var control);
                                control.GetProcessId(out uint sessionPid);
                                if (sessionPid != pid) continue;
                                var ctx = Guid.Empty;
                                ((ISimpleAudioVolume)control).SetMute(mute, ref ctx);
                                any = true;
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return any;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            void GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
            void GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
            void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            void GetCount(out int count);
            void GetSession(int index, out IAudioSessionControl2 session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl
            void GetState(out int state);
            void GetDisplayName(out IntPtr name);
            void SetDisplayName(IntPtr name, IntPtr ctx);
            void GetIconPath(out IntPtr path);
            void SetIconPath(IntPtr path, IntPtr ctx);
            void GetGroupingParam(out Guid param);
            void SetGroupingParam(IntPtr param, IntPtr ctx);
            void RegisterAudioSessionNotification(IntPtr client);
            void UnregisterAudioSessionNotification(IntPtr client);
            // IAudioSessionControl2
            void GetSessionIdentifier(out IntPtr id);
            void GetSessionInstanceIdentifier(out IntPtr id);
            void GetProcessId(out uint pid);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            void SetMasterVolume(float level, ref Guid ctx);
            void GetMasterVolume(out float level);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }
}
