package com.extenddisplay.client.network

import android.util.Log
import kotlinx.coroutines.*
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket

/**
 * TCP client that connects to the Windows host and receives video frames.
 * Runs on a background coroutine and delivers decoded frames via a callback.
 */
class StreamClient(
    private val onFrameReceived: (frameData: ByteArray, header: Protocol.FrameHeader) -> Unit,
    private val onConnectionStateChanged: (ConnectionState) -> Unit
) {
    companion object {
        private const val TAG = "StreamClient"
        private const val CONNECT_TIMEOUT_MS = 5000
        private const val READ_TIMEOUT_MS = 10000
    }

    enum class ConnectionState {
        DISCONNECTED,
        CONNECTING,
        CONNECTED,
        ERROR
    }

    private var socket: Socket? = null
    private var inputStream: DataInputStream? = null
    private var outputStream: DataOutputStream? = null
    private var receiveJob: Job? = null
    private var scope: CoroutineScope? = null

    @Volatile
    var isConnected = false
        private set

    var lastError: String? = null
        private set

    /**
     * Connects to the host and starts receiving frames.
     */
    fun connect(host: String, port: Int, scope: CoroutineScope) {
        this.scope = scope
        disconnect()

        receiveJob = scope.launch(Dispatchers.IO) {
            try {
                onConnectionStateChanged(ConnectionState.CONNECTING)
                Log.i(TAG, "Connecting to $host:$port...")

                val sock = Socket()
                sock.tcpNoDelay = true
                sock.receiveBufferSize = 1024 * 1024 // 1MB receive buffer
                sock.soTimeout = READ_TIMEOUT_MS
                sock.connect(InetSocketAddress(host, port), CONNECT_TIMEOUT_MS)

                socket = sock
                inputStream = DataInputStream(sock.getInputStream())
                outputStream = DataOutputStream(sock.getOutputStream())
                isConnected = true
                onConnectionStateChanged(ConnectionState.CONNECTED)
                Log.i(TAG, "Connected to $host:$port")

                // Main receive loop
                receiveLoop()

            } catch (e: IOException) {
                Log.e(TAG, "Connection error: ${e.message}")
                lastError = e.message
                onConnectionStateChanged(ConnectionState.ERROR)
            } catch (e: CancellationException) {
                Log.i(TAG, "Connection cancelled")
            } finally {
                cleanup()
                onConnectionStateChanged(ConnectionState.DISCONNECTED)
            }
        }
    }

    /**
     * Reads frames from the socket in a loop.
     */
    private suspend fun receiveLoop() {
        val headerBuffer = ByteArray(Protocol.HEADER_SIZE)

        while (isConnected && currentCoroutineContext().isActive) {
            try {
                // Read header
                readExact(headerBuffer, Protocol.HEADER_SIZE)

                val header = Protocol.parseHeader(headerBuffer)
                if (header == null) {
                    Log.w(TAG, "Invalid frame header, skipping")
                    continue
                }

                when (header.type) {
                    Protocol.FrameType.PING -> {
                        // Respond with pong
                        sendData(Protocol.buildPong())
                    }

                    Protocol.FrameType.VIDEO_FRAME_JPEG, Protocol.FrameType.VIDEO_FRAME_H264 -> {
                        if (header.payloadLength > 0) {
                            val payload = ByteArray(header.payloadLength)
                            readExact(payload, header.payloadLength)
                            onFrameReceived(payload, header)
                        }
                    }

                    else -> {
                        // Skip unknown frame types
                        if (header.payloadLength > 0) {
                            val skip = ByteArray(header.payloadLength)
                            readExact(skip, header.payloadLength)
                        }
                    }
                }
            } catch (e: IOException) {
                if (isConnected) {
                    Log.e(TAG, "Read error: ${e.message}")
                    lastError = e.message
                    isConnected = false
                }
                break
            }
        }
    }

    /**
     * Reads exactly `length` bytes into the buffer.
     */
    private fun readExact(buffer: ByteArray, length: Int) {
        var offset = 0
        while (offset < length) {
            val read = inputStream!!.read(buffer, offset, length - offset)
            if (read == -1) throw IOException("Connection closed by server")
            offset += read
        }
    }

    /**
     * Sends a touch input event to the host.
     */
    fun sendTouchEvent(action: Byte, normalizedX: Float, normalizedY: Float) {
        if (!isConnected) return
        scope?.launch(Dispatchers.IO) {
            try {
                val frame = Protocol.buildTouchFrame(action, normalizedX, normalizedY)
                sendData(frame)
            } catch (e: IOException) {
                Log.e(TAG, "Failed to send touch event: ${e.message}")
            }
        }
    }

    private fun sendData(data: ByteArray) {
        synchronized(this) {
            outputStream?.write(data)
            outputStream?.flush()
        }
    }

    /**
     * Disconnects from the host.
     */
    fun disconnect() {
        isConnected = false
        receiveJob?.cancel()
        receiveJob = null
        cleanup()
    }

    private fun cleanup() {
        isConnected = false
        try { inputStream?.close() } catch (_: Exception) {}
        try { outputStream?.close() } catch (_: Exception) {}
        try { socket?.close() } catch (_: Exception) {}
        inputStream = null
        outputStream = null
        socket = null
    }
}
