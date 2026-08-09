package com.extenddisplay.client.decoder

import android.graphics.Bitmap
import android.graphics.BitmapFactory

/**
 * Decodes JPEG frame data into Bitmaps for rendering.
 * V1 uses BitmapFactory for JPEG. Phase 4 will add MediaCodec H.264 support.
 */
class FrameDecoder {
    private val options = BitmapFactory.Options().apply {
        // Decode as RGB_565 for faster rendering and lower memory
        inPreferredConfig = Bitmap.Config.RGB_565
        // Allow mutable bitmap for potential in-place decoding
        inMutable = true
    }

    // Reusable bitmap for in-place decoding (reduces GC pressure)
    private var reusableBitmap: Bitmap? = null

    /**
     * Decodes JPEG data into a Bitmap.
     * Uses in-place bitmap reuse to minimize allocations.
     */
    fun decode(jpegData: ByteArray): Bitmap? {
        return try {
            // Try to reuse the previous bitmap
            options.inBitmap = reusableBitmap
            val bitmap = BitmapFactory.decodeByteArray(jpegData, 0, jpegData.size, options)
            reusableBitmap = bitmap
            bitmap
        } catch (e: IllegalArgumentException) {
            // If reuse fails (resolution change), decode without reuse
            options.inBitmap = null
            reusableBitmap?.recycle()
            val bitmap = BitmapFactory.decodeByteArray(jpegData, 0, jpegData.size, options)
            reusableBitmap = bitmap
            bitmap
        }
    }

    /**
     * Release resources.
     */
    fun release() {
        reusableBitmap?.recycle()
        reusableBitmap = null
    }
}
