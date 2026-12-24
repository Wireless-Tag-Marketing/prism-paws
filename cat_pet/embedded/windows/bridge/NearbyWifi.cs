using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PetLink
{
    internal sealed class WifiNetwork
    {
        public readonly string Name;
        public readonly int Signal;
        public readonly bool Secure;

        public WifiNetwork(string name, int signal, bool secure)
        {
            Name = name;
            Signal = Math.Max(0, Math.Min(100, signal));
            Secure = secure;
        }
    }

    // Call Scan on a worker thread. Only visible BSS entries are queried.
    internal static class NearbyWifi
    {
        const int Acm = 8, ScanComplete = 7, ScanFailed = 8;
        const int NoAdapter = 1167, AccessDenied = 5, InvalidData = 13, GeneralFailure = 31;
        const int ListHeader = 8; // Two DWORDs precede both native arrays.
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [StructLayout(LayoutKind.Sequential)]
        struct Notification
        {
            public int Source, Code;
            public Guid Interface;
            public int DataSize;
            public IntPtr Data;
        }

        // wlanapi.h: WLAN_INTERFACE_INFO is GUID + WCHAR[256] + DWORD.
        // WLAN_BSS_ENTRY has no pointers. Use only its fixed fields on x86/x64,
        // skipping the BSSID, rate set and variable-length information elements.
        const int InterfaceSize = 16 + 256 * 2 + 4;
        [StructLayout(LayoutKind.Explicit, Size = 360)]
        struct BssEntry
        {
            [FieldOffset(0)] public int SsidLength;
            [FieldOffset(48)] public int BssType;
            [FieldOffset(60)] public int Signal;
            [FieldOffset(88)] public ushort Capabilities;
            [FieldOffset(92)] public int FrequencyKhz;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate void Notify(ref Notification notice, IntPtr context);

        [DllImport("wlanapi.dll")]
        static extern int WlanOpenHandle(int version, IntPtr reserved, out int negotiated, out IntPtr client);
        [DllImport("wlanapi.dll")]
        static extern int WlanCloseHandle(IntPtr client, IntPtr reserved);
        [DllImport("wlanapi.dll")]
        static extern int WlanEnumInterfaces(IntPtr client, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")]
        static extern int WlanRegisterNotification(IntPtr client, int source, bool ignoreDuplicates,
            Notify callback, IntPtr context, IntPtr reserved, IntPtr previousSource);
        [DllImport("wlanapi.dll")]
        static extern int WlanScan(IntPtr client, ref Guid id, IntPtr ssid, IntPtr ie, IntPtr reserved);
        [DllImport("wlanapi.dll")]
        static extern int WlanGetNetworkBssList(IntPtr client, ref Guid id, IntPtr ssid,
            int type, bool secure, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")]
        static extern void WlanFreeMemory(IntPtr memory);

        static void Check(int error)
        {
            if (error != 0) throw new Win32Exception(error);
        }

        static Guid[] Interfaces(IntPtr client)
        {
            IntPtr list;
            Check(WlanEnumInterfaces(client, IntPtr.Zero, out list));
            try {
                int count = Marshal.ReadInt32(list);
                if (count == 0) throw new Win32Exception(NoAdapter);
                var ids = new Guid[count];
                for (int i = 0; i < count; ++i) {
                    IntPtr entry = IntPtr.Add(list, ListHeader + i * InterfaceSize);
                    ids[i] = (Guid)Marshal.PtrToStructure(entry, typeof(Guid));
                }
                return ids;
            } finally { WlanFreeMemory(list); }
        }

        static void Collect(IntPtr list, Dictionary<string, WifiNetwork> found)
        {
            int size = Marshal.ReadInt32(list), count = Marshal.ReadInt32(list, 4);
            int stride = Marshal.SizeOf(typeof(BssEntry));
            if (size < ListHeader || count < 0 || count > (size - ListHeader) / stride)
                throw new Win32Exception(InvalidData);

            for (int i = 0; i < count; ++i) {
                IntPtr entry = IntPtr.Add(list, ListHeader + i * stride);
                var bss = (BssEntry)Marshal.PtrToStructure(entry, typeof(BssEntry));
                if (bss.BssType != 1 || bss.FrequencyKhz < 2400000 || bss.FrequencyKhz >= 2500000 ||
                    bss.SsidLength < 1 || bss.SsidLength > 32) continue;

                // Preserve exact SSID bytes, including case and leading/trailing spaces.
                // Wire.Profile can only represent UTF-8 names without embedded NULs.
                byte[] bytes = new byte[bss.SsidLength];
                Marshal.Copy(IntPtr.Add(entry, 4), bytes, 0, bytes.Length);
                string name;
                try { name = Utf8.GetString(bytes); }
                catch (DecoderFallbackException) { continue; }
                // A single-line edit control cannot faithfully round-trip control characters.
                if (String.IsNullOrWhiteSpace(name)) continue;
                bool printable = true;
                foreach (char c in name) if (Char.IsControl(c)) { printable = false; break; }
                if (!printable) continue;
                var candidate = new WifiNetwork(name, bss.Signal, (bss.Capabilities & 0x10) != 0);
                WifiNetwork previous;
                if (!found.TryGetValue(name, out previous) || candidate.Signal > previous.Signal ||
                    (candidate.Signal == previous.Signal && candidate.Secure && !previous.Secure))
                    found[name] = candidate;
            }
        }

        internal static WifiNetwork[] Scan()
        {
            var pending = new HashSet<Guid>();
            var ready = new List<Guid>();
            Notify callback = delegate(ref Notification notice, IntPtr context) {
                if (notice.Source != Acm || (notice.Code != ScanComplete && notice.Code != ScanFailed)) return;
                lock (pending) {
                    if (!pending.Remove(notice.Interface)) return;
                    if (notice.Code == ScanComplete) ready.Add(notice.Interface);
                    Monitor.PulseAll(pending);
                }
            };

            IntPtr client;
            int version;
            Check(WlanOpenHandle(2, IntPtr.Zero, out version, out client));
            try {
                Guid[] interfaces = Interfaces(client);
                Check(WlanRegisterNotification(client, Acm, false, callback, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
                int error = GeneralFailure;
                var clock = Stopwatch.StartNew();
                foreach (Guid adapter in interfaces) {
                    Guid id = adapter;
                    lock (pending) pending.Add(id);
                    int status = WlanScan(client, ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    if (status == 0) continue;
                    lock (pending) pending.Remove(id);
                    if (error != AccessDenied) error = status;
                }
                // One shared four-second deadline, including drivers that omit the
                // completion notification. Query their BSS list after the timeout.
                lock (pending) {
                    while (pending.Count > 0) {
                        int left = 4000 - (int)clock.ElapsedMilliseconds;
                        if (left <= 0) break;
                        Monitor.Wait(pending, left);
                    }
                    ready.AddRange(pending);
                    pending.Clear();
                }

                bool any = false;
                var found = new Dictionary<string, WifiNetwork>(StringComparer.Ordinal);
                foreach (Guid adapter in ready) {
                    Guid id = adapter;
                    IntPtr list;
                    int status = WlanGetNetworkBssList(client, ref id, IntPtr.Zero, 3, false, IntPtr.Zero, out list);
                    if (status != 0) {
                        if (error != AccessDenied) error = status;
                        continue;
                    }
                    try { Collect(list, found); }
                    finally { WlanFreeMemory(list); }
                    any = true;
                }
                if (!any) throw new Win32Exception(error);
                var result = new List<WifiNetwork>(found.Values);
                result.Sort(delegate(WifiNetwork a, WifiNetwork b) {
                    int rank = b.Signal.CompareTo(a.Signal);
                    return rank != 0 ? rank : StringComparer.Ordinal.Compare(a.Name, b.Name);
                });
                return result.ToArray();
            } finally {
                WlanCloseHandle(client, IntPtr.Zero);
                GC.KeepAlive(callback);
            }
        }
    }
}
