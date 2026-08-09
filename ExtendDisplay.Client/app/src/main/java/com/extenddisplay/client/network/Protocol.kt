package com.extenddisplay.client.network

import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Wire protocol matching the Windows host.
 *
 * Frame layout (big-endian):
 * ┌──────────────┬─────────┬──────────┬───────────┬──────────────┬────────────┬────────┬────────┬──────────────┐
 * │ Magic (4B)   │ Version │ Type     │ Seq (4B)  │ Timestamp    │ Payload    │ Width  │ Height │ Payload      │
 * │ "EXTD"       │ (1B)    │ (1B)     │           │ (8B, ms)     │ Length(4B) │ (2B)   │ (2B)   │ Data         │
 * └──────────────┴─────────┴──────────┴───────────┴──────────────┴────────────┴────────┴────────┴──────────────┘
 */
object Protocol {
    const val HEADER_SIZE = 26
    val MAGIC = byteArrayOf('E'.code.toByte(), 'X'.code.toByte(), 'T'.code.toByte(), 'D'.code.toByte())
    const val VERSION: Byte = 1

    object FrameType {
        const val VIDEO_FRAME_JPEG: Byte = 0x01
        const val VIDEO_FRAME_H264: Byte = 0x02
        const val INPUT_TOUCH: Byte = 0x10
        const val PING: Byte = 0xFE.toByte()
        const val PONG: Byte = 0xFF.toByte()
    }

    data class FrameHeader(
        val version: Byte,
        val type: Byte,
        val sequenceNumber: Long, // uint32 stored as long to avoid sign issues
        val timestamp: Long,
        val payloadLength: Int,
        val width: Int,
        val height: Int
    )

    /**
     * Parses a frame header from a byte array.
     */
    fun parseHeader(data: ByteArray): FrameHeader? {
        if (data.size < HEADER_SIZE) return null

        // Validate magic
        if (data[0] != MAGIC[0] || data[1] != MAGIC[1] || data[2] != MAGIC[2] || data[3] != MAGIC[3])
            return null

        val buf = ByteBuffer.wrap(data).order(ByteOrder.BIG_ENDIAN)
        buf.position(4) // skip magic

        val version = buf.get()
        val type = buf.get()
        val seq = buf.int.toLong() and 0xFFFFFFFFL
        val timestamp = buf.long
        val payloadLength = buf.int
        val width = buf.short.toInt() and 0xFFFF
        val height = buf.short.toInt() and 0xFFFF

        return FrameHeader(version, type, seq, timestamp, payloadLength, width, height)
    }

    /**
     * Builds a touch input frame to send to the host.
     *
     * Touch payload layout:
     * ┌──────────┬──────────┬──────────┐
     * │ Action   │ X (f32)  │ Y (f32)  │
     * │ (1B)     │ (4B)     │ (4B)     │
     * └──────────┴──────────┴──────────┘
     */
    fun buildTouchFrame(action: Byte, x: Float, y: Float): ByteArray {
        val payload = ByteBuffer.allocate(9).order(ByteOrder.BIG_ENDIAN)
        payload.put(action)
        payload.putFloat(x)
        payload.putFloat(y)

        val frame = ByteBuffer.allocate(HEADER_SIZE + 9).order(ByteOrder.BIG_ENDIAN)
        frame.put(MAGIC)
        frame.put(VERSION)
        frame.put(FrameType.INPUT_TOUCH)
        frame.putInt(0) // sequence (not critical for input)
        frame.putLong(System.currentTimeMillis())
        frame.putInt(9) // payload length
        frame.putShort(0) // width (unused for input)
        frame.putShort(0) // height (unused for input)
        frame.put(payload.array())

        return frame.array()
    }

    /**
     * Builds a pong response frame.
     */
    fun buildPong(): ByteArray {
        val frame = ByteBuffer.allocate(HEADER_SIZE).order(ByteOrder.BIG_ENDIAN)
        frame.put(MAGIC)
        frame.put(VERSION)
        frame.put(FrameType.PONG)
        frame.putInt(0)
        frame.putLong(System.currentTimeMillis())
        frame.putInt(0) // no payload
        frame.putShort(0)
        frame.putShort(0)
        return frame.array()
    }

    object TouchAction {
        const val DOWN: Byte = 0x01
        const val MOVE: Byte = 0x02
        const val UP: Byte = 0x03
    }
}
