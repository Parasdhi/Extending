using System.Net;
using System.Net.NetworkInformation;
using ExtendDisplay.Host.Capture;
using ExtendDisplay.Host.Network;

namespace ExtendDisplay.Host;

class Program
{
    static async Task Main(string[] args)
    {
        Console.Title = "ExtendDisplay — Host";
        PrintBanner();

        // --- Discover monitors ---
        var monitors = ScreenCapture.EnumerateMonitors();
        if (monitors.Count == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("  No monitors detected. Ensure at least one display is active.");
            Console.ResetColor();
            return;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  Available Monitors:");
        Console.ResetColor();
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            Console.WriteLine($"    [{i}] {m.Name}  ({m.Width}x{m.Height} @ {m.RefreshRate}Hz)");
        }
        Console.WriteLine();

        // --- Select monitor ---
        int monitorIndex = 0;
        if (monitors.Count > 1)
        {
            Console.Write("  Select monitor index to stream [0]: ");
            var input = Console.ReadLine();
            if (!string.IsNullOrWhiteSpace(input) && int.TryParse(input, out int idx) && idx >= 0 && idx < monitors.Count)
                monitorIndex = idx;
        }

        var selectedMonitor = monitors[monitorIndex];
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  ✓ Streaming: {selectedMonitor.Name} ({selectedMonitor.Width}x{selectedMonitor.Height})");
        Console.ResetColor();

        // --- Quality settings ---
        Console.Write("  JPEG quality (1-100) [70]: ");
        var qualityInput = Console.ReadLine();
        int quality = 70;
        if (!string.IsNullOrWhiteSpace(qualityInput) && int.TryParse(qualityInput, out int q) && q >= 1 && q <= 100)
            quality = q;

        Console.Write("  Target FPS (1-60) [30]: ");
        var fpsInput = Console.ReadLine();
        int targetFps = 30;
        if (!string.IsNullOrWhiteSpace(fpsInput) && int.TryParse(fpsInput, out int f) && f >= 1 && f <= 60)
            targetFps = f;

        // --- Show local IPs ---
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  Local IP Addresses (use one of these on the Android client):");
        Console.ResetColor();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            foreach (var addr in ni.GetIPProperties().UnicastAddresses)
            {
                if (addr.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    Console.WriteLine($"    • {addr.Address}  ({ni.Name})");
                }
            }
        }
        Console.WriteLine();

        // --- Start server ---
        int port = 9876;
        var cts = new CancellationTokenSource();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
            Console.WriteLine("\n  Shutting down...");
        };

        var server = new StreamServer(port);
        var captureTask = Task.Run(async () =>
        {
            using var capture = new ScreenCapture(selectedMonitor.AdapterIndex, selectedMonitor.OutputIndex);
            var encoder = new FrameEncoder(quality);
            var frameDuration = TimeSpan.FromMilliseconds(1000.0 / targetFps);
            uint seq = 0;

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  ✓ Server listening on port {port}. Waiting for client...");
            Console.ResetColor();

            while (!cts.Token.IsCancellationRequested)
            {
                var frameStart = DateTime.UtcNow;

                try
                {
                    // Capture frame
                    var rawFrame = capture.CaptureFrame(TimeSpan.FromMilliseconds(100));
                    if (rawFrame == null)
                    {
                        await Task.Delay(5, cts.Token);
                        continue;
                    }

                    // Encode to JPEG
                    var jpegData = encoder.EncodeToJpeg(rawFrame, selectedMonitor.Width, selectedMonitor.Height);

                    // Build protocol frame
                    var protocolFrame = Protocol.BuildFrame(jpegData, seq++, selectedMonitor.Width, selectedMonitor.Height);

                    // Broadcast to connected clients
                    await server.BroadcastFrameAsync(protocolFrame, cts.Token);

                    // Throttle to target FPS
                    var elapsed = DateTime.UtcNow - frameStart;
                    if (elapsed < frameDuration)
                    {
                        await Task.Delay(frameDuration - elapsed, cts.Token);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine($"  ⚠ Frame error: {ex.Message}");
                    Console.ResetColor();
                    await Task.Delay(50, cts.Token);
                }
            }
        }, cts.Token);

        var serverTask = server.StartAsync(cts.Token);

        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine("  Press Ctrl+C to stop.\n");
        Console.ResetColor();

        try
        {
            await Task.WhenAll(captureTask, serverTask);
        }
        catch (OperationCanceledException) { }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  ✓ Server stopped cleanly.");
        Console.ResetColor();
    }

    static void PrintBanner()
    {
        Console.ForegroundColor = ConsoleColor.Magenta;
        Console.WriteLine();
        Console.WriteLine("  ╔══════════════════════════════════════════╗");
        Console.WriteLine("  ║     ExtendDisplay — Windows Host        ║");
        Console.WriteLine("  ║     Stream your monitor to Android      ║");
        Console.WriteLine("  ╚══════════════════════════════════════════╝");
        Console.ResetColor();
        Console.WriteLine();
    }
}
