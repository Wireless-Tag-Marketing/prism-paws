using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace PetLink
{
    internal static class Discovery
    {
        const int Port = 37422;

        internal static byte[] Query(byte[] key)
        {
            byte[] data = new byte[52];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(data);
            data[0] = (byte)'K'; data[1] = (byte)'C'; data[2] = (byte)'Q'; data[3] = (byte)'3';
            using (var mac = new HMACSHA256(key)) mac.ComputeHash(data, 0, 20).CopyTo(data, 20);
            return data;
        }

        internal static string Verify(byte[] key, byte[] query, byte[] answer, IPAddress source)
        {
            if (answer.Length != 62 || answer[0] != 'K' || answer[1] != 'C' ||
                answer[2] != 'R' || answer[3] != '3') return null;
            byte[] ip = source.GetAddressBytes();
            if (ip.Length != 4) return null;
            int diff = 0;
            for (int i = 4; i < 20; ++i) diff |= query[i] ^ answer[i];
            for (int i = 0; i < 4; ++i) diff |= ip[i] ^ answer[26+i];
            if (diff != 0) return null;
            using (var mac = new HMACSHA256(key)) {
                byte[] tag = mac.ComputeHash(answer, 0, 30);
                for (int i = 0; i < 32; ++i) diff |= tag[i] ^ answer[30+i];
            }
            return diff == 0 ? BitConverter.ToString(answer, 20, 6).Replace("-", "") : null;
        }

        static HashSet<IPAddress> Broadcasts()
        {
            var targets = new HashSet<IPAddress>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    (adapter.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                     adapter.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)) continue;
                foreach (var addr in adapter.GetIPProperties().UnicastAddresses) {
                    if (addr.Address.AddressFamily != AddressFamily.InterNetwork || addr.IPv4Mask == null) continue;
                    byte[] ip = addr.Address.GetAddressBytes(), mask = addr.IPv4Mask.GetAddressBytes();
                    if (mask[3] >= 254) continue;
                    for (int i = 0; i < 4; ++i) ip[i] = (byte)(ip[i] | ~mask[i]);
                    targets.Add(new IPAddress(ip));
                }
            }
            if (targets.Count == 0) targets.Add(IPAddress.Broadcast);
            return targets;
        }

        // A signed response only identifies a candidate. Streaming still requires
        // a matching TLS pin, authenticated HELLO and the original board ID.
        public static string Find(string deviceId, int timeoutMs)
        {
            byte[] key = null;
            try {
                using (var file = File.OpenText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pairing.txt"))) {
                    Wire.Hex32(file.ReadLine());
                    key = Wire.Hex32(file.ReadLine());
                }
                byte[] query = Query(key);
                string found = null, identity = null;
                using (var socket = new UdpClient(0, AddressFamily.InterNetwork)) {
                    socket.EnableBroadcast = true;
                    foreach (var target in Broadcasts()) {
                        try { socket.Send(query, query.Length, new IPEndPoint(target, Port)); }
                        catch (SocketException) { }
                    }
                    var clock = Stopwatch.StartNew();
                    IPEndPoint from = null;
                    while (clock.ElapsedMilliseconds < timeoutMs) {
                        int remaining = Math.Max(1, timeoutMs - (int)clock.ElapsedMilliseconds);
                        if (!socket.Client.Poll(remaining * 1000, SelectMode.SelectRead)) break;
                        byte[] data = socket.Receive(ref from);
                        if (from.Port != Port) continue;
                        string id = Verify(key, query, data, from.Address);
                        if (id == null) continue;
                        if (!String.IsNullOrEmpty(deviceId)) {
                            if (String.Equals(deviceId, id, StringComparison.OrdinalIgnoreCase)) return from.Address.ToString();
                            continue;
                        }
                        if (found != null && (identity != id || found != from.Address.ToString())) return null;
                        found = from.Address.ToString();
                        identity = id;
                    }
                }
                return found;
            } catch (Exception) { return null; }
            finally { if (key != null) Array.Clear(key, 0, key.Length); }
        }
    }
}
