using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ExtendDisplay.Host.Network;

/// <summary>
/// Manages network connections (Wi-Fi and USB) and provides status information.
/// For V1, this detects available interfaces and helps the user connect.
/// Dual-connection bonding will be added in Phase 3.
/// </summary>
public class ConnectionManager
{
    /// <summary>
    /// Describes a network interface available for streaming.
    /// </summary>
    public record NetworkInterfaceInfo(
        string Name,
        string IpAddress,
        NetworkInterfaceType Type,
        long SpeedMbps
    );

    /// <summary>
    /// Gets all active IPv4 network interfaces suitable for streaming.
    /// </summary>
    public static List<NetworkInterfaceInfo> GetAvailableInterfaces()
    {
        var result = new List<NetworkInterfaceInfo>();

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

            foreach (var addr in ni.GetIPProperties().UnicastAddresses)
            {
                if (addr.Address.AddressFamily != AddressFamily.InterNetwork) continue;

                result.Add(new NetworkInterfaceInfo(
                    ni.Name,
                    addr.Address.ToString(),
                    ni.NetworkInterfaceType,
                    ni.Speed / 1_000_000
                ));
            }
        }

        return result;
    }

    /// <summary>
    /// Checks if ADB is available and a device is connected via USB.
    /// </summary>
    public static async Task<bool> IsAdbDeviceConnectedAsync()
    {
        try
        {
            var psi = new ProcessStartInfo("adb", "devices")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null) return false;

            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();

            // Parse "adb devices" output — look for a device line
            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            return lines.Any(l => l.Contains("device") && !l.StartsWith("List"));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Sets up ADB port forwarding so the Android device can connect to the host via USB.
    /// Forwards tcp:&lt;port&gt; on the Android device to tcp:&lt;port&gt; on the PC.
    /// </summary>
    public static async Task<bool> SetupAdbForwardAsync(int port)
    {
        try
        {
            var psi = new ProcessStartInfo("adb", $"reverse tcp:{port} tcp:{port}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null) return false;

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Removes the ADB port forwarding.
    /// </summary>
    public static async Task RemoveAdbForwardAsync(int port)
    {
        try
        {
            var psi = new ProcessStartInfo("adb", $"reverse --remove tcp:{port}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process != null) await process.WaitForExitAsync();
        }
        catch { /* Best effort */ }
    }
}
