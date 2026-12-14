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
import java.io.BufferedReader
import java.io.InputStreamReader
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.concurrent.ConcurrentHashMap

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

    private val peers = ConcurrentHashMap<String, PeerEndpoint>()
    private val _peerCount = MutableStateFlow(0)
    val peerCount: StateFlow<Int> = _peerCount.asStateFlow()

    @Volatile
    private var isEnabled = false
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
        _peerCount.value = 0
        runCatching { serverSocket?.close() }
        serverSocket = null
        registrationListener?.let { l -> runCatching { nsdManager?.unregisterService(l) } }
        registrationListener = null
        discoveryListener?.let { l -> runCatching { nsdManager?.stopServiceDiscovery(l) } }
        discoveryListener = null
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
        socket.use { sock ->
            runCatching {
                sock.soTimeout = 1000
                val line = BufferedReader(InputStreamReader(sock.getInputStream(), Charsets.UTF_8)).readLine() ?: return
                val obj = JSONObject(line)
                if (obj.optString("auth") != authToken) return
                val event = obj.optString("event")
                val payload = obj.optJSONObject("payload")?.toString() ?: return
                onIncomingMessage?.invoke(event, payload)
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
