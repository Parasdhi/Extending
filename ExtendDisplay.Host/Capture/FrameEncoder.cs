using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ExtendDisplay.Host.Capture;

/// <summary>
/// Encodes raw BGRA pixel data into JPEG byte arrays.
/// </summary>
public sealed class FrameEncoder
{
    private readonly EncoderParameters _encoderParams;
    private readonly ImageCodecInfo _jpegCodec;

    public int Quality { get; set; }

    public FrameEncoder(int quality = 70)
    {
        Quality = Math.Clamp(quality, 1, 100);

        _jpegCodec = ImageCodecInfo.GetImageEncoders()
            .First(c => c.FormatID == ImageFormat.Jpeg.Guid);

        _encoderParams = new EncoderParameters(1);
        _encoderParams.Param[0] = new EncoderParameter(
            System.Drawing.Imaging.Encoder.Quality, (long)Quality
        );
    }

    /// <summary>
    /// Encodes raw BGRA pixel data to a JPEG byte array.
    /// </summary>
    /// <param name="bgraPixels">Raw BGRA pixel data (4 bytes per pixel).</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <returns>JPEG-encoded byte array.</returns>
    public byte[] EncodeToJpeg(byte[] bgraPixels, int width, int height)
    {
        // Pin the pixel array so we can create a Bitmap directly from it
        var handle = GCHandle.Alloc(bgraPixels, GCHandleType.Pinned);
        try
        {
            using var bitmap = new Bitmap(
                width, height,
                width * 4,
                PixelFormat.Format32bppArgb,
                handle.AddrOfPinnedObject()
            );

            using var ms = new MemoryStream();
            bitmap.Save(ms, _jpegCodec, _encoderParams);
            return ms.ToArray();
        }
        finally
        {
            handle.Free();
        }
    }
}
