using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace PetLink
{
    // Keep both translations until display time. Changing the UI language also
    // updates the last result, including errors raised by the worker thread.
    internal sealed class Notice
    {
        readonly string zh, en;
        public Notice(string chinese, string english) { zh = chinese; en = english; }
        public string Text(bool english) { return english ? en : zh; }
    }

    internal sealed class ProfileError : ArgumentException
    {
        public readonly Notice Detail;
        public ProfileError(string chinese, string english) : base(chinese)
        {
            Detail = new Notice(chinese, english);
        }
    }

    internal static class Wire
    {
        internal const int Limit = 131072, Header = 16;
        internal const byte Hello = 0, Jpeg = 1, Privacy = 2, Configure = 3, Probe = 4,
            ViewProbe = 5, View = 6, PrismJpeg = 7;
        static readonly uint[] crcTable = CreateTable();
        internal static readonly byte[] Blank = Packet(Privacy, new byte[0]);

        static uint[] CreateTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < table.Length; ++i) {
                uint c = i;
                for (int j = 0; j < 8; ++j)
                    c = (c >> 1) ^ ((c & 1) != 0 ? 0xedb88320u : 0u);
                table[i] = c;
            }
            return table;
        }

        internal static uint Crc(byte[] bytes, int start, int end = -1)
        {
            if (end < 0) end = bytes.Length;
            uint c = 0xffffffffu;
            for (int i = start; i < end; i++)
                c = (c >> 8) ^ crcTable[(c ^ bytes[i]) & 255];
            return ~c;
        }

        static void Put32(byte[] bytes, int offset, uint value)
        {
            for (int i = 0; i < 4; i++) bytes[offset + i] = (byte)(value >> (8 * i));
        }

        static byte[] Seal(byte kind, byte[] bytes)
        {
            bytes[0] = 75; bytes[1] = 67; bytes[2] = 65; bytes[3] = 84;
            bytes[4] = 1; bytes[5] = kind;
            Put32(bytes, 8, (uint)(bytes.Length - Header));
            Put32(bytes, 12, Crc(bytes, Header));
            return bytes;
        }

        internal static byte[] Packet(byte kind, byte[] payload)
        {
            if (payload.Length > Limit) throw new InvalidDataException();
            byte[] bytes = new byte[Header + payload.Length];
            Buffer.BlockCopy(payload, 0, bytes, Header, payload.Length);
            return Seal(kind, bytes);
        }

        // Legacy anonymous pipe format. V3 inserts a rendering generation after length.
        internal static byte[] ReadFrame(BinaryReader reader)
        {
            return ReadFrame(reader, reader.ReadUInt32());
        }

        internal static byte[] ReadFrame(BinaryReader reader, uint length)
        {
            if (length == 0) return Blank;
            if (length < 4 || length > Limit) throw new InvalidDataException();
            byte[] bytes = new byte[Header + length];
            for (int pos = Header; pos < bytes.Length;) {
                int count = reader.Read(bytes, pos, bytes.Length - pos);
                if (count == 0) throw new EndOfStreamException();
                pos += count;
            }
            if (bytes[Header] != 255 || bytes[Header + 1] != 216 ||
                bytes[bytes.Length - 2] != 255 || bytes[bytes.Length - 1] != 217)
                throw new InvalidDataException();
            return Seal(Jpeg, bytes);
        }

        internal static byte[] Profile(string ssid, string password, bool requirePassword = false)
        {
            var utf8 = new UTF8Encoding(false, true);
            int s = utf8.GetByteCount(ssid), p = utf8.GetByteCount(password);
            if (ssid.IndexOf('\0') >= 0 || s == 0 || s > 32)
                throw new ProfileError("网络名称需为 1 至 32 个 UTF-8 字节。", "Use 1–32 UTF-8 bytes for the network name.");
            if (requirePassword && p == 0)
                throw new ProfileError("所选网络已加密，请输入密码。", "Enter the password for the selected secure network.");
            if (password.IndexOf('\0') >= 0 || p > 63 || (p > 0 && p < 8))
                throw new ProfileError("密码需为 8 至 63 个 UTF-8 字节，开放网络可留空。",
                    "Use 8–63 UTF-8 bytes or leave the password blank for open networks.");
            byte[] bytes = new byte[Header + 2 + s + p];
            bytes[Header] = (byte)s; bytes[Header + 1] = (byte)p;
            utf8.GetBytes(ssid, 0, ssid.Length, bytes, Header + 2);
            utf8.GetBytes(password, 0, password.Length, bytes, Header + 2 + s);
            return Seal(Configure, bytes);
        }

        internal static byte[] Hex32(string text)
        {
            if (text == null || text.Length != 64) throw new FormatException();
            byte[] data = new byte[32];
            for (int i = 0; i < data.Length; ++i) {
                int hi = Digit(text[i * 2]), lo = Digit(text[i * 2 + 1]);
                data[i] = (byte)((hi << 4) | lo);
            }
            return data;
        }

        static int Digit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            throw new FormatException();
        }

        internal static bool Matches(Stream stream, string ascii)
        {
            foreach (char c in ascii)
                if (stream.ReadByte() != (int)c) return false;
            return true;
        }

        static int RequiredByte(Stream stream)
        {
            int value = stream.ReadByte();
            if (value < 0) throw new EndOfStreamException();
            return value;
        }

        internal static int ReadVersion(Stream stream)
        {
            // A truncated handshake is an interrupted transport. A complete
            // but unexpected reply must still fail validation without retry.
            foreach (char c in "KCAT/")
                if (RequiredByte(stream) != c) return 0;
            int version = RequiredByte(stream);
            if ((version < '1' || version > '3') || RequiredByte(stream) != '\n') return 0;
            return version - '0';
        }

        static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("Self-test failed");
        }

        static BinaryReader Input(params byte[] data)
        {
            return new BinaryReader(new MemoryStream(data));
        }

        internal static void SelfTest()
        {
            Check(BitConverter.ToString(Packet(Hello, new byte[0])) ==
                "4B-43-41-54-01-00-00-00-00-00-00-00-00-00-00-00");
            Check(BitConverter.ToString(Packet(Jpeg, Encoding.ASCII.GetBytes("123456789")), 0, Header)
                == "4B-43-41-54-01-01-00-00-09-00-00-00-26-39-F4-CB");
            using (var stream = Input(5, 0, 0, 0, 255, 216, 0, 255, 217, 0, 0, 0, 0)) {
                var img = ReadFrame(stream);
                Check(img.Length == 21 && img[5] == Jpeg && img[8] == 5 && img[16] == 255);
                Check(ReadFrame(stream) == Blank && Blank[5] == Privacy);
            }
            bool rejected = false;
            try { ReadFrame(Input(1, 0, 2, 0)); } catch (InvalidDataException) { rejected = true; }
            Check(rejected);
            rejected = false;
            try { ReadFrame(Input(4, 0, 0, 0, 255)); } catch (EndOfStreamException) { rejected = true; }
            Check(rejected);
            byte[] profile = Profile("猫", "12345678", true);
            Check(profile[5] == Configure && profile[8] == 13 && profile[16] == 3 && profile[17] == 8);
            Check(Encoding.UTF8.GetString(profile, 18, 11) == "猫12345678");
            Check(Profile(new string('s', 32), "")[17] == 0);
            Check(Profile("open", "", false)[17] == 0);
            rejected = false;
            try { Profile("secure", "", true); } catch (ProfileError) { rejected = true; }
            Check(rejected);
            rejected = false;
            try { Profile("test", "short"); } catch (ArgumentException) { rejected = true; }
            Check(rejected);
            Check(Matches(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/1\n")), "KCAT/1\n"));
            Check(!Matches(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/2\n")), "KCAT/1\n"));
            Check(ReadVersion(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/1\n"))) == 1);
            Check(ReadVersion(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/2\n"))) == 2);
            byte[] hello = Encoding.ASCII.GetBytes("KCAT/2\n");
            for (int length = 0; length < hello.Length; ++length) {
                rejected = false;
                try { ReadVersion(new MemoryStream(hello, 0, length)); }
                catch (EndOfStreamException) { rejected = true; }
                Check(rejected);
            }
            Check(ReadVersion(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/2!"))) == 0);
            Check(ReadVersion(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/3\n"))) == 3);
            Check(ReadVersion(new MemoryStream(Encoding.ASCII.GetBytes("KCAT/4\n"))) == 0);
            ScreenStatus.SelfTest();
            Check(Hex32(new string('F', 64))[31] == 255);
            rejected = false;
            try { Hex32(new string('x', 64)); } catch (FormatException) { rejected = true; }
            Check(rejected);
        }
    }

    internal sealed class Frames
    {
        // One immutable packet in flight plus the newest packet. There is
        // deliberately no queue in which old private frames can accumulate.
        internal readonly AutoResetEvent Changed = new AutoResetEvent(false);
        internal volatile byte[] Latest;
        internal volatile bool Closed;
        volatile bool paused;
        bool refresh;
        internal bool Paused {
            get { return paused; }
            set {
                lock (viewLock) {
                    if (value) {
                        Latest = null;
                        // Pause and resume may coalesce while the transport
                        // waits for a reply. Invalidate the current epoch now.
                        refresh = ViewPipe && view != null;
                    }
                    paused = value;
                }
                Changed.Set();
            }
        }
        internal readonly bool ViewPipe = Environment.GetEnvironmentVariable("PETLINK_PIPE_V3") == "1";
        readonly bool capturePipe = Environment.GetEnvironmentVariable("PETLINK_CAPTURE") == "1";
        readonly object viewLock = new object();
        readonly Stream commands;
        DisplayMode view = new DisplayMode();
        uint epoch;

        internal Frames()
        {
            if (ViewPipe) {
                commands = Console.OpenStandardOutput();
                RenderAs(null);
            }
        }

        // Only the transport worker changes the requested view. Null stops
        // capture. Even an old V3 parent must see a fresh epoch on resume.
        internal void RenderAs(DisplayMode next)
        {
            if (!ViewPipe) return;
            byte[] command;
            lock (viewLock) {
                if (view == null ? next == null : !refresh && view.SameView(next)) return;
                refresh = false;
                Latest = null;
                view = next;
                if (next == null && !capturePipe) return;
                ++epoch;
                command = Encoding.ASCII.GetBytes(next == null
                    ? "IDLE " + epoch.ToString(CultureInfo.InvariantCulture) + "\n"
                    : next.MirrorCommand(epoch));
            }
            try {
                commands.Write(command,0,command.Length);
                commands.Flush();
            } catch (IOException) {
                // The parent can exit while the transport is shutting down.
                Closed = true;
                Changed.Set();
            }
        }

        internal void Drain()
        {
            try {
                using (BinaryReader reader = new BinaryReader(Console.OpenStandardInput())) {
                    for (;;) {
                        uint length = reader.ReadUInt32();
                        uint generation = ViewPipe ? reader.ReadUInt32() : 0;
                        byte[] packet = Wire.ReadFrame(reader, length);
                        lock (viewLock) {
                            // Never replay an image composed for a previous calibration.
                            if (view == null || paused || refresh || (packet != Wire.Blank && generation != epoch)) continue;
                            if (packet != Wire.Blank && view.Prism) packet[5] = Wire.PrismJpeg;
                            Latest = packet;
                        }
                        Changed.Set();
                    }
                }
            } catch (IOException) {
            } catch (InvalidDataException) {
            } finally {
                Latest = Wire.Blank;
                Closed = true;
                Changed.Set();
            }
        }
    }
}
