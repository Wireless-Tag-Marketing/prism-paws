// Build with Windows .NET Framework csc, /r:System.Drawing.dll and
// windows/bridge/{Protocol,DisplayMode,Discovery,Transport}.cs. Run from cat_pet with the HUSB COM
// port or --wifi <IPv4>. TLS uses the pairing.txt next to the executable.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace PetLink
{
    internal static class UsbSmoke
    {
        static byte[] Frame(string cat)
        {
            using (var picture = Image.FromFile(Path.Combine("runtime", "portraits", cat + ".png")))
            using (var canvas = new Bitmap(480, 640, PixelFormat.Format24bppRgb))
            using (var data = new MemoryStream()) {
                using (var g = Graphics.FromImage(canvas)) {
                    g.Clear(Color.FromArgb(245, 237, 223));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    int height = 480 * picture.Height / picture.Width;
                    g.DrawImage(picture, 0, (640 - height) / 2, 480, height);
                }
                canvas.Save(data, ImageFormat.Jpeg);
                return data.ToArray();
            }
        }

        static int Main(string[] args)
        {
            int port;
            IPAddress address = null;
            bool usb = args.Length == 1 && args[0].StartsWith("COM") &&
                int.TryParse(args[0].Substring(3), out port) && port > 0;
            int fps = 20;
            bool continuous = args.Length >= 3 && args[2] == "--continuous";
            bool rateOk = args.Length == 3 || (args.Length == 5 && args[3] == "--fps" &&
                int.TryParse(args[4], out fps) && fps >= 1 && fps <= 60);
            bool wifi = (args.Length == 2 || (continuous && rateOk)) && args[0] == "--wifi" &&
                IPAddress.TryParse(args[1], out address) &&
                address.AddressFamily == AddressFamily.InterNetwork &&
                address.ToString() == args[1] && !address.Equals(IPAddress.Any);
            if (!usb && !wifi) {
                Console.Error.WriteLine("Usage: UsbSmoke.exe COM<number> | --wifi <IPv4> [--continuous [--fps 1..60]]");
                return 2;
            }
            Wire.SelfTest();
            var source = new Frames();
            var link = new Link(source, usb ? args[0] : null, address);
            try {
                var clock = Stopwatch.StartNew();
                while (!link.Connected && !link.Finished && clock.ElapsedMilliseconds < (wifi ? 15000 : 5500))
                    Thread.Sleep(20);
                if (!link.Connected) throw new IOException("No KCAT handshake. " + link.Message);
                Console.WriteLine("KCAT/{0} via {1}, target {2} FPS", link.Version,
                                  usb ? args[0] : "pinned TLS " + address, fps);
                foreach (string cat in new[] {"black", "orange-tabby", "ruyi", "nannan", "jinbao", "paopao"}) {
                    byte[] image = Frame(cat);
                    int before = link.Count;
                    clock.Restart();
                    for (int i = 0; i < (continuous ? 12 : 4) * fps; i++) {
                        if (!link.Connected) throw new IOException("Stream interrupted. " + link.Message);
                        source.Latest = Wire.Packet(Wire.Jpeg, image);
                        source.Changed.Set();
                        Thread.Sleep(Math.Max(0, (i + 1) * 1000 / fps - (int)clock.ElapsedMilliseconds));
                    }
                    int sent = link.Count - before;
                    Console.WriteLine("{0}: {1} source bytes, {2} sent in {3}ms, last JPEG {4} bytes",
                                      cat, image.Length, sent, clock.ElapsedMilliseconds, link.LastJpegBytes);
                    if (sent == 0) throw new IOException("No frames sent");
                    if (!continuous && cat == "ruyi") {
                        source.Paused = true;
                        source.Changed.Set();
                        Console.WriteLine("Paused for 4s");
                        Thread.Sleep(4000);
                        // Resume with the next cat, without resending the old one.
                        source.Latest = null;
                        source.Paused = false;
                    }
                }
                if (!link.Connected) throw new IOException("Stream interrupted. " + link.Message);
                link.Stop();
                clock.Restart();
                while (!link.Finished && clock.ElapsedMilliseconds < 4500) Thread.Sleep(10);
                if (!link.Finished) throw new IOException("Stream did not close in time");
                Console.WriteLine("Total JPEGs sent: " + link.Count);
                return 0;
            } catch (IOException e) {
                Console.Error.WriteLine(e.Message);
                return 1;
            } finally {
                link.Stop();
                link.WaitForClose();
            }
        }
    }
}
