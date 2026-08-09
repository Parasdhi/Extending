package com.extenddisplay.client.ui

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Matrix
import android.graphics.Paint
import android.util.AttributeSet
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.SurfaceView

/**
 * Custom SurfaceView that renders received video frames as fast as possible
 * and captures touch events to send back to the host.
 */
class DisplaySurfaceView @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null,
    defStyleAttr: Int = 0
) : SurfaceView(context, attrs, defStyleAttr), SurfaceHolder.Callback {

    interface TouchListener {
        fun onTouchAction(action: Byte, normalizedX: Float, normalizedY: Float)
    }

    var touchListener: TouchListener? = null

    private val renderMatrix = Matrix()
    private val paint = Paint(Paint.FILTER_BITMAP_FLAG)
    private var surfaceReady = false
    private var currentBitmap: Bitmap? = null
    private var sourceWidth = 0
    private var sourceHeight = 0

    // Performance stats
    var framesRendered: Long = 0
        private set
    var lastFrameTimeMs: Long = 0
        private set

    init {
        holder.addCallback(this)
        // Keep screen on while streaming
        keepScreenOn = true
    }

    override fun surfaceCreated(holder: SurfaceHolder) {
        surfaceReady = true
    }

    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {
        surfaceReady = true
        updateRenderMatrix(width, height)
    }

    override fun surfaceDestroyed(holder: SurfaceHolder) {
        surfaceReady = false
    }

    /**
     * Renders a decoded bitmap frame to the surface.
     * Called from the network/decode thread — this method is thread-safe.
     */
    fun renderFrame(bitmap: Bitmap) {
        if (!surfaceReady) return

        currentBitmap = bitmap
        if (sourceWidth != bitmap.width || sourceHeight != bitmap.height) {
            sourceWidth = bitmap.width
            sourceHeight = bitmap.height
            updateRenderMatrix(width, height)
        }

        var canvas: Canvas? = null
        try {
            canvas = holder.lockCanvas()
            if (canvas != null) {
                canvas.drawColor(Color.BLACK)
                canvas.drawBitmap(bitmap, renderMatrix, paint)
                framesRendered++
                lastFrameTimeMs = System.currentTimeMillis()
            }
        } finally {
            if (canvas != null) {
                try {
                    holder.unlockCanvasAndPost(canvas)
                } catch (_: Exception) {}
            }
        }
    }

    /**
     * Calculates the transform matrix to fit the source frame into the surface
     * while maintaining aspect ratio (letterboxing if needed).
     */
    private fun updateRenderMatrix(surfaceWidth: Int, surfaceHeight: Int) {
        if (sourceWidth == 0 || sourceHeight == 0 || surfaceWidth == 0 || surfaceHeight == 0) return

        renderMatrix.reset()

        val scaleX = surfaceWidth.toFloat() / sourceWidth
        val scaleY = surfaceHeight.toFloat() / sourceHeight
        val scale = minOf(scaleX, scaleY)

        val dx = (surfaceWidth - sourceWidth * scale) / 2f
        val dy = (surfaceHeight - sourceHeight * scale) / 2f

        renderMatrix.setScale(scale, scale)
        renderMatrix.postTranslate(dx, dy)
    }

    /**
     * Captures touch events and translates them to normalized coordinates
     * relative to the source frame (0.0-1.0).
     */
    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (sourceWidth == 0 || sourceHeight == 0) return true
        val listener = touchListener ?: return true

        // Calculate the rendered frame bounds
        val scaleX = width.toFloat() / sourceWidth
        val scaleY = height.toFloat() / sourceHeight
        val scale = minOf(scaleX, scaleY)
        val dx = (width - sourceWidth * scale) / 2f
        val dy = (height - sourceHeight * scale) / 2f

        // Convert screen coordinates to normalized frame coordinates
        val normalizedX = ((event.x - dx) / (sourceWidth * scale)).coerceIn(0f, 1f)
        val normalizedY = ((event.y - dy) / (sourceHeight * scale)).coerceIn(0f, 1f)

        val touchAction: Byte = when (event.action) {
            MotionEvent.ACTION_DOWN -> 0x01
            MotionEvent.ACTION_MOVE -> 0x02
            MotionEvent.ACTION_UP -> 0x03
            else -> return true
        }

        listener.onTouchAction(touchAction, normalizedX, normalizedY)
        return true
    }
}
