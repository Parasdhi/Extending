using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ExtendDisplay.Host.Capture;

/// <summary>
/// Information about a display output available for capture.
/// </summary>
public record MonitorInfo(
    string Name,
    int Width,
    int Height,
    int RefreshRate,
    uint AdapterIndex,
    uint OutputIndex
);

/// <summary>
/// Captures frames from a specific monitor using the DXGI Desktop Duplication API.
/// </summary>
public sealed class ScreenCapture : IDisposable
{
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIOutputDuplication _duplication;
    private readonly ID3D11Texture2D _stagingTexture;
    private readonly int _width;
    private readonly int _height;
    private bool _disposed;

    public ScreenCapture(uint adapterIndex, uint outputIndex)
    {
        // Get the DXGI factory and adapter
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        var adapterResult = factory.EnumAdapters1(adapterIndex, out var adapter);
        if (adapterResult.Failure || adapter == null)
            throw new InvalidOperationException($"Failed to get adapter at index {adapterIndex}");

        using (adapter)
        {
            // Create D3D11 device
            D3D11.D3D11CreateDevice(
                adapter,
                DriverType.Unknown,
                DeviceCreationFlags.BgraSupport,
                new[] { FeatureLevel.Level_11_0 },
                out _device!,
                out _context!
            );

            // Get the output
            var outputResult = adapter.EnumOutputs(outputIndex, out var output);
            if (outputResult.Failure || output == null)
                throw new InvalidOperationException($"Failed to get output at index {outputIndex}");

            using (output)
            {
                var outputDesc = output.Description;
                _width = outputDesc.DesktopCoordinates.Right - outputDesc.DesktopCoordinates.Left;
                _height = outputDesc.DesktopCoordinates.Bottom - outputDesc.DesktopCoordinates.Top;

                // Get Output1 for DuplicateOutput
                using var output1 = output.QueryInterface<IDXGIOutput1>();
                _duplication = output1.DuplicateOutput(_device);
            }
        }

        // Create staging texture for CPU read-back
        var stagingDesc = new Texture2DDescription
        {
            Width = (uint)_width,
            Height = (uint)_height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None
        };
        _stagingTexture = _device.CreateTexture2D(stagingDesc);
    }

    /// <summary>
    /// Enumerates all available monitors and their metadata.
    /// </summary>
    public static List<MonitorInfo> EnumerateMonitors()
    {
        var monitors = new List<MonitorInfo>();

        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint ai = 0; ; ai++)
        {
            var adapterResult = factory.EnumAdapters1(ai, out var adapter);
            if (adapterResult.Failure || adapter == null) break;

            using (adapter)
            {
                for (uint oi = 0; ; oi++)
                {
                    var outputResult = adapter.EnumOutputs(oi, out var output);
                    if (outputResult.Failure || output == null) break;

                    using (output)
                    {
                        var desc = output.Description;
                        int w = desc.DesktopCoordinates.Right - desc.DesktopCoordinates.Left;
                        int h = desc.DesktopCoordinates.Bottom - desc.DesktopCoordinates.Top;

                        // Try to get refresh rate from the most common mode
                        int refreshRate = 60; // default
                        try
                        {
                            var modes = output.GetDisplayModeList(Format.B8G8R8A8_UNorm, 0);
                            if (modes != null && modes.Length > 0)
                            {
                                // Find the mode matching current resolution
                                var match = modes.FirstOrDefault(m => m.Width == (uint)w && m.Height == (uint)h);
                                if (match.RefreshRate.Denominator > 0)
                                    refreshRate = (int)(match.RefreshRate.Numerator / match.RefreshRate.Denominator);
                            }
                        }
                        catch { /* Use default */ }

                        monitors.Add(new MonitorInfo(
                            desc.DeviceName,
                            w, h, refreshRate, ai, oi
                        ));
                    }
                }
            }
        }

        return monitors;
    }

    /// <summary>
    /// Captures a single frame. Returns raw BGRA pixel data, or null if no new frame is available.
    /// </summary>
    public byte[]? CaptureFrame(TimeSpan timeout)
    {
        IDXGIResource? desktopResource = null;
        try
        {
            var result = _duplication.AcquireNextFrame(
                (uint)timeout.TotalMilliseconds,
                out var frameInfo,
                out desktopResource
            );

            if (result.Failure || desktopResource == null)
                return null;

            using var desktopTexture = desktopResource.QueryInterface<ID3D11Texture2D>();

            // Copy to staging texture
            _context.CopyResource(_stagingTexture, desktopTexture);

            // Map and read pixels
            var mapped = _context.Map(_stagingTexture, 0, MapMode.Read);
            try
            {
                int rowPitch = (int)mapped.RowPitch;
                int dataSize = _width * _height * 4; // BGRA
                byte[] pixels = new byte[dataSize];

                // Copy row by row to handle pitch alignment
                for (int y = 0; y < _height; y++)
                {
                    Marshal.Copy(
                        mapped.DataPointer + y * rowPitch,
                        pixels,
                        y * _width * 4,
                        _width * 4
                    );
                }

                return pixels;
            }
            finally
            {
                _context.Unmap(_stagingTexture, 0);
            }
        }
        finally
        {
            desktopResource?.Dispose();
            _duplication.ReleaseFrame();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _stagingTexture?.Dispose();
        _duplication?.Dispose();
        _context?.Dispose();
        _device?.Dispose();
    }
}
