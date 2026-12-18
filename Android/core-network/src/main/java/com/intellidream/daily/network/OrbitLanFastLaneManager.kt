package com.intellidream.daily.network

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import com.intellidream.daily.model.OrbitConstellationEngine
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.BufferedReader
import java.io.DataInputStream
import java.io.File
import java.io.FileOutputStream
import java.io.InputStreamReader
import java.io.OutputStream
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicBoolean
import kotlinx.coroutines.Job
import kotlinx.coroutines.isActive

/**
 * Strictly opt-in LAN Fast Lane (_orbit-mesh._tcp.) for Android.
 * Opens zero sockets and zero mDNS listeners unless start(...) is explicitly invoked.
 */
class OrbitLanFastLaneManager(private val context: Context) {
    private val serviceType = "_orbit-mesh._tcp."
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val nsdManager: NsdManager? by lazy {
        context.getSystemService(Context.NSD_SERVICE) as? NsdManager
    }

    private data class PeerEndpoint(val host: InetAddress, val port: Int)
    private data class HostedFileEntry(
        val fileName: String,
        val fileSize: Long,
        val expiresAtMs: Long,
        val openStream: () -> java.io.InputStream?
    )

    private val peers = ConcurrentHashMap<String, PeerEndpoint>()
    private val hostedFiles = ConcurrentHashMap<String, HostedFileEntry>()
    private val activeCameraTokens = ConcurrentHashMap.newKeySet<String>()
    private data class CameraSubscriber(
        val id: String,
        val token: String,
        val socket: Socket,
        val out: OutputStream,
        val isWriting: AtomicBoolean = AtomicBoolean(false)
    )
    private val cameraSubscribers = ConcurrentHashMap<String, CameraSubscriber>()
    private val _peerCount = MutableStateFlow(0)
    val peerCount: StateFlow<Int> = _peerCount.asStateFlow()

    @Volatile
    private var isEnabled = false
    val isRunning: Boolean
        get() = isEnabled
    @Volatile
    private var authToken: String = ""
    @Volatile
    private var userTag: String = ""
    @Volatile
    private var localKey: String = ""

    private var serverSocket: ServerSocket? = null
    private var registrationListener: NsdManager.RegistrationListener? = null
    private var discoveryListener: NsdManager.DiscoveryListener? = null

    var onIncomingMessage: ((event: String, payloadJson: String) -> Unit)? = null

    fun start(userId: String, localDeviceKey: String, platform: String) {
        stop()
        val token = OrbitConstellationEngine.computeLanAuthToken(userId)
        authToken = token
        userTag = token.take(12)
        localKey = localDeviceKey
        isEnabled = true

        scope.launch {
            runCatching {
                val ss = ServerSocket(0)
                serverSocket = ss
                val localPort = ss.localPort
                registerNsdService(localPort, localDeviceKey, platform)
                startNsdDiscovery()

                while (isEnabled && !ss.isClosed) {
                    val client = ss.accept()
                    launch { handleClient(client) }
                }
            }
        }
    }

    fun stop() {
        isEnabled = false
        peers.clear()
        hostedFiles.clear()
        activeCameraTokens.clear()
        cameraSubscribers.values.forEach { sub -> runCatching { sub.socket.close() } }
        cameraSubscribers.clear()
        _peerCount.value = 0
        runCatching { serverSocket?.close() }
        serverSocket = null
        registrationListener?.let { l -> runCatching { nsdManager?.unregisterService(l) } }
        registrationListener = null
        discoveryListener?.let { l -> runCatching { nsdManager?.stopServiceDiscovery(l) } }
        discoveryListener = null
    }

    fun hasPeer(deviceKey: String): Boolean = isEnabled && peers.containsKey(deviceKey)

    suspend fun probePeer(deviceKey: String): Boolean {
        if (!isEnabled || authToken.isEmpty()) return false
        val endpoint = peers[deviceKey] ?: return false
        return withContext(Dispatchers.IO) {
            val ok = runCatching {
                val pingLine = JSONObject().apply {
                    put("auth", authToken)
                    put("event", "ping")
                    put("payload", JSONObject())
                }.toString() + "\n"
                Socket().use { sock ->
                    sock.connect(InetSocketAddress(endpoint.host, endpoint.port), 650)
                    sock.soTimeout = 650
                    sock.getOutputStream().write(pingLine.toByteArray(Charsets.UTF_8))
                    sock.getOutputStream().flush()
                    val reply = BufferedReader(InputStreamReader(sock.getInputStream(), Charsets.UTF_8)).readLine()
                    !reply.isNullOrBlank()
                }
            }.getOrDefault(false)
            if (!ok) {
                peers.remove(deviceKey)
                _peerCount.value = peers.size
            }
            ok
        }
    }

    fun registerHostedFile(
        token: String,
        fileName: String,
        fileSize: Long,
        openStream: () -> java.io.InputStream?
    ) {
        val now = System.currentTimeMillis()
        hostedFiles.entries.removeIf { it.value.expiresAtMs <= now }
        hostedFiles[token] = HostedFileEntry(
            fileName = fileName,
            fileSize = fileSize,
            expiresAtMs = now + 900_000L,
            openStream = openStream
        )
    }

    fun unregisterHostedFile(token: String) {
        hostedFiles.remove(token)
    }

    fun registerCameraStream(token: String) {
        activeCameraTokens.add(token)
    }

    fun unregisterCameraStream(token: String) {
        activeCameraTokens.remove(token)
        val iterator = cameraSubscribers.entries.iterator()
        while (iterator.hasNext()) {
            val entry = iterator.next()
            if (entry.value.token == token) {
                runCatching { entry.value.socket.close() }
                iterator.remove()
            }
        }
    }

    fun pushCameraFrame(token: String, jpegBytes: ByteArray) {
        if (!isEnabled || !activeCameraTokens.contains(token)) return
        if (jpegBytes.isEmpty() || jpegBytes.size > 2_000_000) return
        val len = jpegBytes.size
        val header = byteArrayOf(
            ((len ushr 24) and 0xFF).toByte(),
            ((len ushr 16) and 0xFF).toByte(),
            ((len ushr 8) and 0xFF).toByte(),
            (len and 0xFF).toByte()
        )
        for ((subId, sub) in cameraSubscribers) {
            if (sub.token != token) continue
            if (!sub.isWriting.compareAndSet(false, true)) continue
            scope.launch {
                val ok = runCatching {
                    sub.out.write(header)
                    sub.out.write(jpegBytes)
                    sub.out.flush()
                    true
                }.getOrDefault(false)
                if (!ok) {
                    cameraSubscribers.remove(subId)
                    runCatching { sub.socket.close() }
                } else {
                    sub.isWriting.set(false)
                }
            }
        }
    }

    fun subscribeCameraStream(
        cameraToken: String,
        sourceDeviceKey: String,
        onFrame: (ByteArray) -> Unit,
        onConnected: (Boolean) -> Unit
    ): Job {
        return scope.launch {
            val endpoint = peers[sourceDeviceKey]
            if (!isEnabled || authToken.isEmpty() || endpoint == null) {
                onConnected(false)
                return@launch
            }
            val sock = Socket()
            try {
                sock.tcpNoDelay = true
                sock.connect(InetSocketAddress(endpoint.host, endpoint.port), 2000)
                sock.soTimeout = 10_000
                val reqObj = JSONObject().apply {
                    put("auth", authToken)
                    put("event", "cam_subscribe")
                    put("payload", JSONObject().apply { put("camera_token", cameraToken) })
                }
                val out = sock.getOutputStream()
                out.write((reqObj.toString() + "\n").toByteArray(Charsets.UTF_8))
                out.flush()

                val input = BufferedInputStream(sock.getInputStream(), 262_144)
                val headerBytes = ArrayList<Byte>(256)
                var b = input.read()
                while (b != -1 && b != '\n'.code) {
                    headerBytes.add(b.toByte())
                    if (headerBytes.size > 16_384) throw IllegalStateException("Header too large")
                    b = input.read()
                }
                val hdr = JSONObject(String(headerBytes.toByteArray(), Charsets.UTF_8))
                if (!hdr.optBoolean("ok", false)) throw IllegalStateException("Stream refused")

                onConnected(true)
                val dis = DataInputStream(input)
                while (isActive && isEnabled) {
                    val frameLen = dis.readInt()
                    if (frameLen <= 0 || frameLen > 2_000_000) break
                    val frameBuf = ByteArray(frameLen)
                    dis.readFully(frameBuf)
                    onFrame(frameBuf)
                }
            } catch (_: Throwable) {
                // Propagated via onConnected(false) in finally
            } finally {
                runCatching { sock.close() }
                onConnected(false)
            }
        }
    }

    suspend fun downloadFile(
        lanToken: String,
        sourceDeviceKey: String,
        destFile: File
    ): Boolean {
        if (!isEnabled || authToken.isEmpty()) return false
        val endpoint = peers[sourceDeviceKey] ?: return false
        return withContext(Dispatchers.IO) {
            runCatching {
                val reqObj = JSONObject().apply {
                    put("auth", authToken)
                    put("event", "file_fetch")
                    put("payload", JSONObject().apply { put("lan_token", lanToken) })
                }
                Socket().use { sock ->
                    sock.connect(InetSocketAddress(endpoint.host, endpoint.port), 1500)
                    sock.soTimeout = 30_000
                    val out = sock.getOutputStream()
                    out.write((reqObj.toString() + "\n").toByteArray(Charsets.UTF_8))
                    out.flush()

                    val input = BufferedInputStream(sock.getInputStream(), 65_536)
                    val headerBytes = ArrayList<Byte>(256)
                    var b = input.read()
                    while (b != -1 && b != '\n'.code) {
                        headerBytes.add(b.toByte())
                        if (headerBytes.size > 16_384) return@runCatching false
                        b = input.read()
                    }
                    val headerStr = String(headerBytes.toByteArray(), Charsets.UTF_8)
                    val headerJson = JSONObject(headerStr)
                    if (!headerJson.optBoolean("ok", false)) return@runCatching false
                    val expected = headerJson.optLong("file_size", -1L)
                    if (expected < 0L) return@runCatching false

                    destFile.parentFile?.mkdirs()
                    var total = 0L
                    val buf = ByteArray(65_536)
                    FileOutputStream(destFile).use { fos ->
                        val bos = BufferedOutputStream(fos, 65_536)
                        while (true) {
                            val read = input.read(buf)
                            if (read <= 0) break
                            bos.write(buf, 0, read)
                            total += read
                        }
                        bos.flush()
                    }
                    total >= expected
                }
            }.getOrDefault(false)
        }
    }

    suspend fun send(event: String, payloadJson: String, targetDeviceKey: String): Boolean {
        if (!isEnabled || authToken.isEmpty()) return false
        val endpoint = peers[targetDeviceKey] ?: return false
        return withContext(Dispatchers.IO) {
            runCatching {
                val escapedEvent = JSONObject.quote(event)
                val escapedAuth = JSONObject.quote(authToken)
                val line = "{\"auth\":$escapedAuth,\"event\":$escapedEvent,\"payload\":$payloadJson}\n"
                Socket().use { sock ->
                    sock.connect(InetSocketAddress(endpoint.host, endpoint.port), 800)
                    sock.soTimeout = 800
                    sock.getOutputStream().use { out ->
                        out.write(line.toByteArray(Charsets.UTF_8))
                        out.flush()
                    }
                }
                true
            }.getOrDefault(false)
        }
    }

    private fun handleClient(socket: Socket) {
        var keepOpenForStream = false
        try {
            runCatching {
                socket.soTimeout = 30_000
                val rawIn = BufferedInputStream(socket.getInputStream(), 65_536)
                val lineBuf = ArrayList<Byte>(1024)
                var b = rawIn.read()
                while (b != -1 && b != '\n'.code) {
                    lineBuf.add(b.toByte())
                    if (lineBuf.size > 65_536) return
                    b = rawIn.read()
                }
                val line = String(lineBuf.toByteArray(), Charsets.UTF_8)
                if (line.isBlank()) return
                val obj = JSONObject(line)
                if (obj.optString("auth") != authToken) return
                val event = obj.optString("event")
                val payloadObj = obj.optJSONObject("payload") ?: return
                if (event == "ping") {
                    val out = socket.getOutputStream()
                    out.write("{\"ok\":true}\n".toByteArray(Charsets.UTF_8))
                    out.flush()
                    return
                }
                if (event == "cam_subscribe") {
                    val token = payloadObj.optString("camera_token")
                    val out = BufferedOutputStream(socket.getOutputStream(), 131_072)
                    if (token.isBlank() || !activeCameraTokens.contains(token)) {
                        out.write("{\"ok\":false,\"error\":\"not_found\"}\n".toByteArray(Charsets.UTF_8))
                        out.flush()
                        return
                    }
                    socket.tcpNoDelay = true
                    socket.soTimeout = 0
                    out.write("{\"ok\":true,\"codec\":\"mjpeg\"}\n".toByteArray(Charsets.UTF_8))
                    out.flush()
                    val subId = UUID.randomUUID().toString()
                    cameraSubscribers[subId] = CameraSubscriber(subId, token, socket, out)
                    keepOpenForStream = true
                    // Block this handler coroutine until remote disconnects or stream unregisters
                    val sentinel = ByteArray(64)
                    while (isEnabled && activeCameraTokens.contains(token) && !socket.isClosed) {
                        val r = runCatching { rawIn.read(sentinel) }.getOrDefault(-1)
                        if (r < 0) break
                    }
                    cameraSubscribers.remove(subId)
                    return
                }
                if (event == "file_fetch") {
                    val token = payloadObj.optString("lan_token")
                    val entry = hostedFiles[token]?.takeIf { it.expiresAtMs > System.currentTimeMillis() }
                    val out = socket.getOutputStream()
                    if (entry == null) {
                        out.write("{\"ok\":false,\"error\":\"not_found\"}\n".toByteArray(Charsets.UTF_8))
                        out.flush()
                        return
                    }
                    val stream = entry.openStream()
                    if (stream == null) {
                        out.write("{\"ok\":false,\"error\":\"unreadable\"}\n".toByteArray(Charsets.UTF_8))
                        out.flush()
                        return
                    }
                    stream.use { src ->
                        val hdr = JSONObject().apply {
                            put("ok", true)
                            put("file_size", entry.fileSize)
                            put("file_name", entry.fileName)
                        }.toString() + "\n"
                        out.write(hdr.toByteArray(Charsets.UTF_8))
                        val buf = ByteArray(65_536)
                        while (true) {
                            val r = src.read(buf)
                            if (r <= 0) break
                            out.write(buf, 0, r)
                        }
                        out.flush()
                    }
                    return
                }
                onIncomingMessage?.invoke(event, payloadObj.toString())
            }
        } finally {
            if (!keepOpenForStream || !socket.isClosed) {
                runCatching { socket.close() }
            }
        }
    }

    private fun registerNsdService(port: Int, deviceKey: String, platform: String) {
        val mgr = nsdManager ?: return
        val info = NsdServiceInfo().apply {
            serviceName = "Orbit-${deviceKey.takeLast(6)}"
            serviceType = this@OrbitLanFastLaneManager.serviceType
            setPort(port)
            setAttribute("dk", deviceKey)
            setAttribute("u", userTag)
            setAttribute("p", platform)
        }
        val listener = object : NsdManager.RegistrationListener {
            override fun onServiceRegistered(serviceInfo: NsdServiceInfo) {}
            override fun onRegistrationFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {}
            override fun onServiceUnregistered(serviceInfo: NsdServiceInfo) {}
            override fun onUnregistrationFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {}
        }
        registrationListener = listener
        runCatching { mgr.registerService(info, NsdManager.PROTOCOL_DNS_SD, listener) }
    }

    private fun startNsdDiscovery() {
        val mgr = nsdManager ?: return
        val listener = object : NsdManager.DiscoveryListener {
            override fun onDiscoveryStarted(regType: String) {}
            override fun onDiscoveryStopped(serviceType: String) {}
            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                runCatching { mgr.stopServiceDiscovery(this) }
            }
            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {
                runCatching { mgr.stopServiceDiscovery(this) }
            }
            override fun onServiceFound(serviceInfo: NsdServiceInfo) {
                if (!isEnabled) return
                @Suppress("DEPRECATION")
                runCatching {
                    mgr.resolveService(serviceInfo, object : NsdManager.ResolveListener {
                        override fun onResolveFailed(info: NsdServiceInfo, errorCode: Int) {}
                        override fun onServiceResolved(info: NsdServiceInfo) {
                            val attrs = info.attributes ?: return
                            val dk = attrs["dk"]?.toString(Charsets.UTF_8) ?: return
                            val u = attrs["u"]?.toString(Charsets.UTF_8) ?: return
                            val host = info.host ?: return
                            if (dk.isNotBlank() && dk != localKey && u == userTag && info.port > 0) {
                                peers[dk] = PeerEndpoint(host, info.port)
                                _peerCount.value = peers.size
                            }
                        }
                    })
                }
            }
            override fun onServiceLost(serviceInfo: NsdServiceInfo) {
                val dk = serviceInfo.attributes?.get("dk")?.toString(Charsets.UTF_8)
                if (!dk.isNullOrBlank()) {
                    peers.remove(dk)
                    _peerCount.value = peers.size
                }
            }
        }
        discoveryListener = listener
        runCatching { mgr.discoverServices(serviceType, NsdManager.PROTOCOL_DNS_SD, listener) }
    }
}
