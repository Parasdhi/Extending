using System.Buffers.Binary;

namespace ExtendDisplay.Host.Network;

/// <summary>
/// Wire protocol for streaming frames between host and client.
/// 
/// Frame layout (big-endian):
/// ┌──────────────┬─────────┬──────────┬───────────┬──────────────┬────────────┬──────────────┐
/// │ Magic (4B)   │ Version │ Type     │ Seq (4B)  │ Timestamp    │ Payload    │ Payload      │
/// │ "EXTD"       │ (1B)    │ (1B)     │           │ (8B, ms)     │ Length(4B) │ Data         │
/// └──────────────┴─────────┴──────────┴───────────┴──────────────┴────────────┴──────────────┘
/// 
/// Total header size: 4 + 1 + 1 + 4 + 8 + 4 + 2 + 2 = 26 bytes
/// Width (2B) and Height (2B) are appended after PayloadLength for frame types.
/// </summary>
public static class Protocol
{
    public const int HeaderSize = 26;
    public static readonly byte[] Magic = "EXTD"u8.ToArray();
    public const byte Version = 1;

    public enum FrameType : byte
    {
        /// <summary>JPEG-encoded video frame.</summary>
        VideoFrameJpeg = 0x01,
        /// <summary>H.264-encoded video frame (future).</summary>
        VideoFrameH264 = 0x02,
        /// <summary>Touch input event from client.</summary>
        InputTouch = 0x10,
        /// <summary>Heartbeat/keep-alive ping.</summary>
        Ping = 0xFE,
        /// <summary>Heartbeat/keep-alive pong.</summary>
        Pong = 0xFF,
    }

    /// <summary>
    /// Builds a complete protocol frame (header + payload) for a JPEG video frame.
    /// </summary>
    public static byte[] BuildFrame(byte[] jpegData, uint sequenceNumber, int width, int height)
    {
        var frame = new byte[HeaderSize + jpegData.Length];
        var span = frame.AsSpan();

        // Magic
        Magic.CopyTo(span);
        // Version
        span[4] = Version;
        // Frame type
        span[5] = (byte)FrameType.VideoFrameJpeg;
        // Sequence number
        BinaryPrimitives.WriteUInt32BigEndian(span[6..], sequenceNumber);
        // Timestamp (milliseconds since epoch)
        BinaryPrimitives.WriteInt64BigEndian(span[10..], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        // Payload length
        BinaryPrimitives.WriteInt32BigEndian(span[18..], jpegData.Length);
        // Width
        BinaryPrimitives.WriteUInt16BigEndian(span[22..], (ushort)width);
        // Height
        BinaryPrimitives.WriteUInt16BigEndian(span[24..], (ushort)height);
        // Payload
        jpegData.CopyTo(span[HeaderSize..]);

        return frame;
    }

    /// <summary>
    /// Builds a ping frame.
    /// </summary>
    public static byte[] BuildPing()
    {
        var frame = new byte[HeaderSize];
        var span = frame.AsSpan();
        Magic.CopyTo(span);
        span[4] = Version;
        span[5] = (byte)FrameType.Ping;
        BinaryPrimitives.WriteInt64BigEndian(span[10..], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return frame;
    }

    /// <summary>
    /// Builds a pong frame.
    /// </summary>
    public static byte[] BuildPong()
    {
        var frame = new byte[HeaderSize];
        var span = frame.AsSpan();
        Magic.CopyTo(span);
        span[4] = Version;
        span[5] = (byte)FrameType.Pong;
        BinaryPrimitives.WriteInt64BigEndian(span[10..], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return frame;
    }

    /// <summary>
    /// Parses the header from a raw byte buffer.
    /// </summary>
    public static FrameHeader? ParseHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize) return null;

        // Validate magic
        if (data[0] != Magic[0] || data[1] != Magic[1] || data[2] != Magic[2] || data[3] != Magic[3])
            return null;

        return new FrameHeader
        {
            Version = data[4],
            Type = (FrameType)data[5],
            SequenceNumber = BinaryPrimitives.ReadUInt32BigEndian(data[6..]),
            Timestamp = BinaryPrimitives.ReadInt64BigEndian(data[10..]),
            PayloadLength = BinaryPrimitives.ReadInt32BigEndian(data[18..]),
            Width = BinaryPrimitives.ReadUInt16BigEndian(data[22..]),
            Height = BinaryPrimitives.ReadUInt16BigEndian(data[24..]),
        };
    }
}

/// <summary>
/// Parsed frame header.
/// </summary>
public class FrameHeader
{
    public byte Version { get; init; }
    public Protocol.FrameType Type { get; init; }
    public uint SequenceNumber { get; init; }
    public long Timestamp { get; init; }
    public int PayloadLength { get; init; }
    public ushort Width { get; init; }
    public ushort Height { get; init; }
}
