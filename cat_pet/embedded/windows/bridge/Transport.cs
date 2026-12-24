using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace PetLink
{
    internal sealed class Link
    {
        sealed class LinkFault : Exception
        {
            public readonly Notice Detail;
            public LinkFault(string zh, string en) : base(zh) { Detail = new Notice(zh, en); }
        }

        readonly Frames frames;
        readonly string port;
        IPAddress address;
        readonly Thread worker;
        readonly Stopwatch sessionClock = new Stopwatch();
        readonly object commands = new object();
        volatile bool stopping;
        volatile TcpClient activeClient;
        byte[] pending;
        byte viewAction;
        DisplayMode viewRequest;
        public volatile DisplayMode Display;
        public volatile Notice DisplayError;
        public volatile bool DisplayBusy, TestPattern;
        public volatile string ScreenIp, DeviceId;
        public int RetryLimit { get { return DeviceId == null ? 3 : 8; } }
        byte[] wifiPin;
        int sentFrames;
        public volatile int LastJpegBytes, RetryAttempt, Version;
        public volatile bool Connected, Saving, Finished, Saved;
        public volatile Notice Result;
        public string Message { get { var result = Result; return result == null ? "" : result.Text(false); } }
        public bool Usb { get { return address == null; } }
        public int Count { get { return Interlocked.CompareExchange(ref sentFrames, 0, 0); } }

        public Link(Frames source, string serialPort, IPAddress wifiAddress)
        {
            frames = source;
            port = serialPort;
            address = wifiAddress;
            worker = new Thread(Run) { IsBackground = true, Name = "PetLink transport" };
            worker.Start();
        }

        public bool Configure(byte[] packet)
        {
            lock (commands) {
                if (!Usb || stopping || !Connected || Saving || Finished || DisplayBusy || viewAction != 0) return false;
                pending = packet;
                Saving = true;
            }
            frames.Changed.Set();
            return true;
        }

        public bool PreviewDisplay(DisplayMode m) { return Request(ScreenStatus.Preview, m); }
        public bool SaveDisplay(DisplayMode m) { return Request(ScreenStatus.Save, m); }
        public bool CancelPreview() { return Request(ScreenStatus.Cancel, null); }

        bool Request(byte action, DisplayMode m)
        {
            if (action != ScreenStatus.Cancel && (m == null || !m.Valid() || (m.Test && action == ScreenStatus.Save)))
                return false;
            lock (commands) {
                if (stopping || !Connected || Saving || Finished || DisplayBusy || Display == null) return false;
                // A slider can outpace the link. Retain only its newest value.
                viewRequest = m == null ? null : m.Copy();
                viewAction = action;
                DisplayError = null;
                DisplayBusy = action != ScreenStatus.Preview;
            }
            frames.Changed.Set();
            return true;
        }

        void ClearSession()
        {
            lock (commands) {
                Connected = false;
                ScreenIp = null;
                Display = null;
                viewAction = 0;
                viewRequest = null;
                DisplayBusy = false;
                TestPattern = false;
            }
            frames.RenderAs(null);
        }

        public void Stop()
        {
            stopping = true;
            frames.Changed.Set();
            var client = activeClient;
            if (client == null) return;
            // Interrupt an in-progress handshake immediately. Give an established
            // session a short chance to send its final blank before breaking I/O.
            if (!Connected) client.Close();
            else ThreadPool.QueueUserWorkItem(delegate {
                if (!worker.Join(350)) client.Close();
            });
        }

        public void WaitForClose()
        {
            // Called once after the UI has already closed. Give a connected
            // board a chance to clear its display without waiting on I/O.
            if (Connected) worker.Join(350);
        }

        void Run()
        {
            try {
                if (Usb) {
                    using (var serial = new SerialPort(port, 921600, Parity.None, 8, StopBits.One)) {
                        serial.DtrEnable = true;
                        serial.ReadTimeout = 4000;
                        serial.WriteTimeout = 3500;
                        serial.Open();
                        Serve(serial.BaseStream, new byte[0]);
                    }
                } else {
                    RunWifiWithRetry();
                }
            } catch (LinkFault e) {
                Result = e.Detail;
            } catch (UnauthorizedAccessException) {
                Result = new Notice("无法访问设备或配对文件，请检查串口占用与文件权限。",
                    "Check that the port is free and the pairing file is readable.");
            } catch (AuthenticationException) {
                Result = new Notice("无法验证屏幕证书，请核对固件与 pairing.txt 是否为同一套。",
                    "Certificate check failed. Use the pairing.txt for this firmware.");
            } catch (TimeoutException) {
                Result = !Usb ? new Notice("连接超时，请确认屏幕 IP 与局域网。",
                    "Timed out. Check the IP and make sure both devices share a network.") :
                    Saving ? new Notice("未收到配网回执，请检查屏幕是否已重启。",
                    "No confirmation received. Check if the display restarted.") :
                    new Notice("屏幕未及时应答，请确认选择了开发板的 HUSB 串口。",
                    "No response. Select the board’s HUSB port.");
            } catch (Exception) {
                Result = Usb ? new Notice("串口不可用，请检查 USB 线并刷新列表。",
                    "Port unavailable. Check the USB cable and refresh the list.") :
                    new Notice("网络连接中断，请核对屏幕 IP、局域网与配对文件。",
                    "Connection failed. Check the IP, network and pairing file.");
            } finally {
                ClearSession();
                lock (commands) {
                    if (pending != null) Array.Clear(pending, 0, pending.Length);
                    pending = null;
                    Saving = false;
                    if (stopping && !Saved) Result = new Notice("已断开连接。", "Disconnected.");
                    Finished = true;
                }
            }
        }

        internal static int NextRetry(int used, int limit, bool connected, long sessionMs)
        {
            if (!connected && used == 0) return 0;
            // Only a sustained authenticated connection replenishes the
            // budget. A peer that repeatedly opens and drops stays bounded.
            if (connected && sessionMs >= 30000) used = 0;
            return used < limit ? used + 1 : 0;
        }

        void RunWifiWithRetry()
        {
            // Retry transport failures only after the first authenticated session.
            // Keep the original pin and limit retries even if the link flaps.
            int retries = 0;
            while (!stopping && !frames.Closed) {
                try {
                    RunWifi();
                    return;
                } catch (Exception e) {
                    if (!(e is IOException || e is SocketException || e is TimeoutException)) throw;
                    retries = NextRetry(retries, RetryLimit, Connected, sessionClock.ElapsedMilliseconds);
                    if (retries == 0) throw;
                }
                RetryAttempt = retries;
                ClearSession();
                for (int i = 0; i < (10 << Math.Min(2,retries-1)) && !stopping && !frames.Closed; ++i)
                    Thread.Sleep(100);
                if (DeviceId != null && !stopping && !frames.Closed) {
                    IPAddress candidate;
                    if (IPAddress.TryParse(Discovery.Find(DeviceId, 700), out candidate)) address = candidate;
                }
            }
        }

        static bool SamePin(byte[] actual, byte[] expected)
        {
            if (actual.Length != 32 || expected.Length != 32) return false;
            int diff = 0;
            for (int i = 0; i < 32; ++i) diff |= actual[i] ^ expected[i];
            return diff == 0;
        }

        static bool Pinned(X509Certificate certificate, byte[] expected)
        {
            if (certificate == null) return false;
            using (var sha = SHA256.Create()) {
                return SamePin(sha.ComputeHash(certificate.GetRawCertData()), expected);
            }
        }

        void RunWifi()
        {
            byte[] token;
            try {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pairing.txt");
                using (var reader = File.OpenText(path)) {
                    var fingerprint = Wire.Hex32(reader.ReadLine());
                    if (wifiPin == null) wifiPin = fingerprint;
                    else if (!SamePin(wifiPin, fingerprint)) throw new InvalidDataException();
                    token = Wire.Hex32(reader.ReadLine());
                }
            } catch (Exception) {
                throw new LinkFault("请把配套的 pairing.txt 放在 PetLink.exe 旁。",
                    "Place a valid pairing.txt next to PetLink.exe.");
            }
            try {
                using (var client = new TcpClient(AddressFamily.InterNetwork)) {
                    activeClient = client;
                    if (stopping || frames.Closed) return;
                    var result = client.BeginConnect(address, 37421, null, null);
                    using (WaitHandle ready = result.AsyncWaitHandle) {
                        var deadline = Stopwatch.StartNew();
                        while (!ready.WaitOne(120)) {
                            if (stopping || frames.Closed) return;
                            if (deadline.ElapsedMilliseconds > 4800) throw new TimeoutException();
                        }
                        client.EndConnect(result);
                    }
                    client.NoDelay = true;
                    // Bound stale video queued behind a slow WLAN. TCP write latency
                    // is our congestion signal, not an acknowledgement of display.
                    client.SendBufferSize = 16384;
                    client.SendTimeout = 3500;
                    client.ReceiveTimeout = 5000;
                    using (var tls = new SslStream(client.GetStream(), false,
                        delegate(object sender, X509Certificate cert, X509Chain chain, SslPolicyErrors errors) {
                            return Pinned(cert, wifiPin);
                        })) {
                        tls.AuthenticateAsClient("cat-pet", null, SslProtocols.Tls12, false);
                        Serve(tls, token);
                    }
                }
            } finally {
                activeClient = null;
                Array.Clear(token, 0, token.Length);
            }
        }

        static void Send(Stream channel, byte[] packet)
        {
            channel.Write(packet, 0, packet.Length);
            channel.Flush();
        }

        static void SendAndClear(Stream channel, byte[] packet)
        {
            try { Send(channel, packet); }
            finally { Array.Clear(packet, 0, packet.Length); }
        }

        // Keep native JPEGs intact when the link can carry them. A congested
        // link lowers the byte budget instead of sleeping between video frames.
        sealed class WifiRate
        {
            int level = 1, slow, fast;
            public int Level { get { return level; } }

            public void Observe(long writeMs)
            {
                slow = writeMs >= 45 ? slow + 1 : Math.Max(0, slow - 1);
                fast = writeMs < 18 ? fast + 1 : 0;
                if (writeMs >= 160 || slow >= 3) {
                    level = Math.Min(2, level + 1);
                    slow = fast = 0;
                } else if (fast >= 20) {
                    level = Math.Max(0, level - 1);
                    slow = fast = 0;
                }
            }
        }

        static readonly ImageCodecInfo JpegEncoder =
            Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.FormatID == ImageFormat.Jpeg.Guid);

        static byte[] Compact(byte[] packet, int level, bool canScale)
        {
            if (level == 0 || packet.Length <= Wire.Header + (level == 1 ? 16000 : 8000)) return packet;
            try { return Reencode(packet, level, canScale); }
            catch (ArgumentException) { return packet; }
            catch (ExternalException) { return packet; }
            catch (NotSupportedException) { return packet; }
        }

        static byte[] Reencode(byte[] packet, int level, bool canScale)
        {
            if (JpegEncoder == null) return packet;
            using (var input = new MemoryStream(packet, Wire.Header, packet.Length - Wire.Header, false))
            using (var image = Image.FromStream(input))
            using (var output = new MemoryStream())
            using (var options = new EncoderParameters(1)) {
                if (canScale) {
                    int w = level == 1 ? 384 : 240;
                    using (var scaled = new Bitmap(w, w * 4 / 3, PixelFormat.Format24bppRgb)) {
                        using (var g = Graphics.FromImage(scaled)) {
                            g.InterpolationMode = InterpolationMode.Bilinear;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.DrawImage(image, 0, 0, scaled.Width, scaled.Height);
                        }
                        options.Param[0] = new EncoderParameter(Encoder.Quality, level == 1 ? 55L : 48L);
                        scaled.Save(output, JpegEncoder, options);
                    }
                } else {
                    options.Param[0] = new EncoderParameter(Encoder.Quality, level == 1 ? 45L : 25L);
                    image.Save(output, JpegEncoder, options);
                }
                return output.Length < input.Length ? Wire.Packet(packet[5], output.ToArray()) : packet;
            }
        }

        ScreenStatus Exchange(Stream channel, byte action, DisplayMode request)
        {
            byte[] body = request == null ? new byte[] { action } : request.Command(action);
            Send(channel, Wire.Packet(Wire.View, body));
            var status = new ScreenStatus(channel);
            if (DeviceId != null && status.Id != DeviceId)
                throw new LinkFault("屏幕身份已变化，已停止自动重连。", "The display identity changed. Automatic reconnection stopped.");
            DeviceId = status.Id;
            ScreenIp = Usb || !String.IsNullOrEmpty(status.Ip) ? status.Ip : address.ToString();
            Display = status.Saved;
            return status;
        }

        void Serve(Stream channel, byte[] token)
        {
            if (stopping || frames.Closed) return;
            // Legacy P4 parsers skip the zero-length extension. Both versions
            // require the same certificate pin and authenticated HELLO.
            if (frames.ViewPipe) Send(channel, Wire.Packet(Wire.ViewProbe, new byte[0]));
            if (!Usb) Send(channel, Wire.Packet(Wire.Probe, new byte[0]));
            SendAndClear(channel, Wire.Packet(Wire.Hello, token));
            Array.Clear(token, 0, token.Length);
            Version = Wire.ReadVersion(channel);
            if (Version == 0 || (Usb && Version == 2) || (Version == 3 && !frames.ViewPipe) ||
                (DeviceId != null && Version != 3))
                throw new LinkFault("屏幕未通过验证，请核对设备与配对信息。",
                    "Display verification failed. Check the device and pairing file.");
            bool canScale = Version == 2;
            byte[] stale = RetryAttempt > 0 && !frames.ViewPipe ? frames.Latest : null;
            DisplayMode view;
            DisplayError = null;
            if (Version == 3) {
                var status = Exchange(channel, ScreenStatus.Read, null);
                canScale = status.Scaler;
                view = status.Saved;
            } else {
                ScreenIp = Usb ? null : address.ToString();
                view = new DisplayMode();
            }
            RetryAttempt = 0;
            LastJpegBytes = 0;
            var clock = sessionClock;
            clock.Restart();
            Connected = true;

            byte[] lastSent = null, lastPacket = null;
            long nextRefresh = 0;
            long nextStatus = 1500;
            DisplayMode preview = null;
            var rate = new WifiRate();
            while (!stopping && !frames.Closed) {
                byte[] config;
                byte action;
                DisplayMode request;
                lock (commands) {
                    config = pending;
                    pending = null;
                    action = viewAction;
                    request = viewRequest;
                    viewAction = 0;
                    viewRequest = null;
                }
                if (config != null) {
                    frames.RenderAs(null);
                    SendAndClear(channel, config);
                    if (!Wire.Matches(channel, "SAVED\n"))
                        throw new LinkFault("屏幕未保存网络，请检查网络名称和密码后重试。",
                            "Network not saved. Check the network name and password.");
                    Saved = true;
                    Result = new Notice("网络已保存。重启后可查找屏幕或输入新 IP。",
                        "Network saved. Find the display or enter its new IP after restart.");
                    return;
                }

                if (Version == 3 && (action != ScreenStatus.Read || clock.ElapsedMilliseconds >= nextStatus)) {
                    // A suspended PC can outlive the P4's five-second lease.
                    // Reassert the preview so both sides agree after wake.
                    if (action == ScreenStatus.Read && preview != null) {
                        action = ScreenStatus.Preview;
                        request = preview;
                    }
                    var status = Exchange(channel, action, request);
                    if (action != ScreenStatus.Read) {
                        preview = action == ScreenStatus.Preview && status.Error == 0 ? request : null;
                        if (status.Error == 0 && action == ScreenStatus.Save && !request.SameView(status.Saved))
                            throw new InvalidDataException("Unexpected saved display mode.");
                        lock (commands) {
                            if (viewAction == 0) {
                                if (status.Error == 2) DisplayError = new Notice("另一台设备正在校准。", "Another client is calibrating.");
                                else if (status.Error == 3) DisplayError = new Notice("保存失败，已恢复上次设置。", "Save failed. Previous settings restored.");
                                else if (status.Error != 0) DisplayError = new Notice("参数无效。", "Invalid display settings.");
                                DisplayBusy = false;
                            }
                        }
                    }
                    view = preview ?? status.Saved;
                    TestPattern = view.Test;
                    nextStatus = clock.ElapsedMilliseconds + 1500;
                }

                // The P4 draws the calibration plate locally. Maintain the
                // session and preview lease without capturing hidden JPEGs.
                bool idle = frames.Paused || TestPattern;
                frames.RenderAs(idle ? null : view);
                byte[] current = idle ? Wire.Blank : frames.Latest ?? Wire.Blank;
                if (current == stale) current = Wire.Blank;
                else if (current != Wire.Blank) stale = null;
                long now = clock.ElapsedMilliseconds;
                bool changed = !Object.ReferenceEquals(current, lastSent);
                if (changed || now >= nextRefresh) {
                    // A static refresh can reuse the compressed packet. The
                    // adaptive budget changes only for the next new picture.
                    byte[] packet = !changed ? lastPacket : !Usb && current != Wire.Blank
                        ? Compact(current, rate.Level, canScale) : current;
                    if (stopping || frames.Closed) break;
                    byte[] latest = frames.Latest;
                    if (current != Wire.Blank && (frames.Paused || latest == null || latest == Wire.Blank)) continue;
                    long sendStart = clock.ElapsedMilliseconds;
                    Send(channel, packet);
                    if (current != Wire.Blank) {
                        LastJpegBytes = packet.Length - Wire.Header;
                        Interlocked.Increment(ref sentFrames);
                        if (!Usb && changed) rate.Observe(clock.ElapsedMilliseconds - sendStart);
                    }
                    lastSent = current;
                    lastPacket = packet;
                    nextRefresh = clock.ElapsedMilliseconds + 800;
                }
                long due = Version == 3 ? Math.Min(nextRefresh,nextStatus) : nextRefresh;
                int wait = (int)Math.Max(0, due - clock.ElapsedMilliseconds);
                frames.Changed.WaitOne(wait);
            }
            if (lastSent != Wire.Blank) Send(channel, Wire.Blank);
        }
    }
}
