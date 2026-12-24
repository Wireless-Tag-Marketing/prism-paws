// Run via prism_loopback.py. The child uses the actual PetLink pipe and TLS transport.
using System;
using System.IO;
using System.Net;
using System.Threading;

namespace PetLink
{
    internal static class PrismSmoke
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new InvalidDataException(message);
        }

        static void Await(Func<bool> done, string message)
        {
            Check(SpinWait.SpinUntil(done, 10000), message);
        }

        static int Main()
        {
            try {
                Wire.SelfTest();
                foreach (int limit in new[] {3, 8}) {
                    Check(Link.NextRetry(0, limit, false, 0) == 0, "unauthenticated retry");
                    Check(Link.NextRetry(limit - 1, limit, false, 60000) == limit, "failed handshake");
                    Check(Link.NextRetry(limit, limit, true, 29999) == 0, "rapid disconnect limit");
                    Check(Link.NextRetry(limit, limit, true, 30000) == 1, "stable session reset");
                }
                var source = new Frames();
                new Thread(source.Drain) { IsBackground = true }.Start();
                var link = new Link(source, null, IPAddress.Loopback);
                Await(() => link.Connected || link.Finished, "handshake");
                Check(link.Version == 3 && link.Connected && link.DeviceId == "001122334455" &&
                    link.ScreenIp == "127.0.0.1" && !link.Display.Prism, "initial status " + link.Message);
                Await(() => link.Count > 0, "initial JPEG");
                var mode = new DisplayMode { Prism = true, Test = true, MirrorX = true, Dx = -30, Dy = 11, Rotation = 1 };
                Check(!link.SaveDisplay(mode) && link.PreviewDisplay(mode), "request preview");
                Await(() => link.TestPattern && source.Latest == null, "pattern should stop capture");
                int before = link.Count;
                Thread.Sleep(1800); // Keep the lease through one renewal and two refreshes.
                Check(link.Count == before && source.Latest == null, "JPEG sent during test pattern");
                mode.Test = false;
                Check(link.PreviewDisplay(mode), "live preview");
                Await(() => !link.TestPattern && link.Count > before, "preview JPEG");
                before = link.Count;
                Check(!link.Display.Prism && link.CancelPreview(), "cancel preview");
                Await(() => !link.DisplayBusy && link.Count > before, "cancel confirmation");
                before = link.Count;
                Check(link.SaveDisplay(mode), "save");
                Await(() => !link.DisplayBusy && link.Count > before, "save confirmation");
                Check(link.Display.SameView(mode), "saved view");
                source.Paused = true;
                Await(() => link.Connected && link.ScreenIp == "127.0.0.2", "address change");
                Check(link.Display.SameView(mode) && source.Paused, "paused reconnect");
                Thread.Sleep(1800);
                Check(source.Latest == null, "old JPEG retained during pause");
                source.Paused = false;
                Await(() => link.Finished, "reject second identity");
                Check(link.Message.Contains("身份"), "wrong identity not rejected: " + link.Message);
                for (int version = 1; version <= 2; ++version) {
                    var legacy = new Link(source, null, IPAddress.Loopback);
                    Await(() => legacy.Count > 0 || legacy.Finished, "old receiver");
                    Check(legacy.Connected && legacy.Version == version && legacy.Display == null &&
                        !legacy.PreviewDisplay(mode), "legacy " + version);
                    legacy.Stop();
                    Await(() => legacy.Finished, "legacy closed");
                }
                // Simulate both UI changes before a blocked transport can run.
                source.RenderAs(mode);
                Await(() => source.Latest != null, "coalesced pause setup");
                var previous = source.Latest;
                source.Paused = true;
                source.Paused = false;
                source.RenderAs(mode);
                Await(() => source.Latest != null && source.Latest != previous, "fresh frame after rapid resume");
                source.RenderAs(null);
                return 0;
            } catch (Exception ex) {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }
}
