using System;
using System.IO;
using System.Net;
using System.Globalization;

namespace PetLink
{
    internal sealed class DisplayMode
    {
        public bool Prism, Test, MirrorX, MirrorY = true;
        public int Size = 416, Dx, Dy, Rotation;

        public DisplayMode Copy() { return (DisplayMode)MemberwiseClone(); }

        public bool Valid()
        {
            if (Size < 320 || Size > 480 || Size % 8 != 0 || Rotation < 0 || Rotation > 3 || (Test && !Prism))
                return false;
            int x = (480 - Size) / 2, y = Math.Min(120, (640 - Size) / 2);
            return Dx >= -x && Dx <= x && Dy >= -y && Dy <= y;
        }

        public bool SameView(DisplayMode other)
        {
            return other != null && Prism == other.Prism && Size == other.Size && Dx == other.Dx &&
                Dy == other.Dy && Rotation == other.Rotation && MirrorX == other.MirrorX && MirrorY == other.MirrorY;
        }

        internal string MirrorCommand(uint epoch)
        {
            return String.Format(CultureInfo.InvariantCulture, "VIEW {0} {1} {2} {3} {4} {5} {6} {7}\n",
                epoch, Prism ? 1 : 0, Size, Dx, Dy, Rotation, MirrorX ? 1 : 0, MirrorY ? 1 : 0);
        }

        internal byte[] Command(byte action)
        {
            if (!Valid() || (action != ScreenStatus.Preview && action != ScreenStatus.Save) ||
                (action == ScreenStatus.Save && Test)) throw new InvalidDataException();
            byte flags = (byte)((Prism ? 1 : 0) | (MirrorX ? 2 : 0) | (MirrorY ? 4 : 0) | (Test ? 8 : 0));
            return new byte[] { action, flags, (byte)Rotation, (byte)Size, (byte)(Size >> 8),
                (byte)Dx, (byte)(Dx >> 8), (byte)Dy, (byte)(Dy >> 8) };
        }

        internal static DisplayMode Decode(byte[] bytes, int pos)
        {
            int flags = bytes[pos];
            var m = new DisplayMode {
                Prism = (flags & 1) != 0, MirrorX = (flags & 2) != 0, MirrorY = (flags & 4) != 0,
                Test = (flags & 8) != 0, Rotation = bytes[pos+1], Size = BitConverter.ToUInt16(bytes, pos+2),
                Dx = BitConverter.ToInt16(bytes, pos+4), Dy = BitConverter.ToInt16(bytes, pos+6)
            };
            if ((flags & 0xf0) != 0 || !m.Valid()) throw new InvalidDataException("Invalid display parameters.");
            return m;
        }
    }

    internal sealed class ScreenStatus
    {
        internal const byte Read = 0, Preview = 1, Save = 2, Cancel = 3;
        public readonly DisplayMode Saved;
        public readonly string Ip, Id;
        public readonly byte Error;
        public readonly bool Scaler;

        public ScreenStatus(Stream input)
        {
            byte[] data = new byte[28];
            for (int i = 0; i < data.Length; ) {
                int got = input.Read(data, i, data.Length-i);
                if (got == 0) throw new EndOfStreamException();
                i += got;
            }
            if (data[0] != 'K' || data[1] != 'V' || data[2] != '3' || data[3] > 3 || data[22] > 1 ||
                data[23] != 0 || BitConverter.ToUInt32(data,24) != Wire.Crc(data,0,24))
                throw new InvalidDataException("Invalid display response.");
            Error = data[3];
            Saved = DisplayMode.Decode(data,4);
            if (Saved.Test) throw new InvalidDataException("Test pattern cannot be persisted.");
            var ip = new IPAddress(new byte[] { data[12],data[13],data[14],data[15] });
            Ip = IPAddress.Any.Equals(ip) ? "" : ip.ToString();
            Id = BitConverter.ToString(data,16,6).Replace("-", "");
            Scaler = data[22] != 0;
        }

        public static void SelfTest()
        {
            var a = new DisplayMode { Prism = true, MirrorX = true, Rotation = 3, Dx = -32, Dy = 112 };
            byte[] data = a.Command(Save);
            if (!a.SameView(DisplayMode.Decode(data,1))) throw new InvalidDataException();
            a.Dx--;
            if (a.Valid()) throw new InvalidDataException();
            a.Dx = 0;
            a.Test = true;
            try { a.Command(Save); } catch (InvalidDataException) { return; }
            throw new InvalidDataException();
        }
    }
}
