package com.extenddisplay.client.ui

import android.content.Intent
import android.os.Bundle
import android.view.View
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import com.extenddisplay.client.R
import com.extenddisplay.client.databinding.ActivityMainBinding

/**
 * Main activity — connection setup screen.
 * User enters the host IP address and port, then connects.
 */
class MainActivity : AppCompatActivity() {

    private lateinit var binding: ActivityMainBinding

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        // Set defaults
        binding.editPort.setText("9876")

        // Restore last-used IP
        val prefs = getSharedPreferences("extend_display", MODE_PRIVATE)
        val lastIp = prefs.getString("last_ip", "")
        if (!lastIp.isNullOrBlank()) {
            binding.editIp.setText(lastIp)
        }

        binding.btnConnect.setOnClickListener {
            val ip = binding.editIp.text.toString().trim()
            val portStr = binding.editPort.text.toString().trim()

            if (ip.isBlank()) {
                binding.editIp.error = "Enter the host IP address"
                return@setOnClickListener
            }

            val port = portStr.toIntOrNull()
            if (port == null || port < 1 || port > 65535) {
                binding.editPort.error = "Enter a valid port (1-65535)"
                return@setOnClickListener
            }

            // Save IP for next time
            prefs.edit().putString("last_ip", ip).apply()

            // Launch the display activity
            val intent = Intent(this, DisplayActivity::class.java).apply {
                putExtra("host", ip)
                putExtra("port", port)
            }
            startActivity(intent)
        }

        // USB info
        binding.btnUsbInfo.setOnClickListener {
            Toast.makeText(
                this,
                "To connect via USB:\n" +
                "1. Enable USB Debugging on your tablet\n" +
                "2. Connect USB cable to PC\n" +
                "3. On the PC, run: adb reverse tcp:9876 tcp:9876\n" +
                "4. Use IP: 127.0.0.1",
                Toast.LENGTH_LONG
            ).show()
        }
    }
}
