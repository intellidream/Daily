import Foundation
import Combine
#if canImport(Network)
import Network
#endif

/// Strictly opt-in local Bonjour/TCP Fast Lane (`_orbit-mesh._tcp.`) for zero-cloud-egress
/// ephemeral command routing between devices signed into the same Orbit account on the same LAN.
/// Opens zero sockets and zero mDNS listeners until `start(...)` is explicitly invoked.
@MainActor
public final class OrbitLanFastLaneService: ObservableObject {
    @Published public private(set) var isEnabled: Bool = false
    @Published public private(set) var peerCount: Int = 0
    @Published public private(set) var lanPeerKeys: Set<String> = []

    public var onIncomingMessage: (@MainActor @Sendable (_ event: String, _ payloadData: Data) -> Void)?

    #if canImport(Network)
    private let transport = LanMeshTransport()
    #endif

    public init() {}

    public func start(userId: String, localDeviceKey: String, platform: String) {
        let token = OrbitConstellationEngine.computeLanAuthToken(userId: userId)
        isEnabled = true
        #if canImport(Network)
        transport.onPeersChanged = { [weak self] keys in
            Task { @MainActor [weak self] in
                guard let self, self.isEnabled else { return }
                self.lanPeerKeys = keys
                self.peerCount = keys.count
            }
        }
        transport.onMessage = { [weak self] event, payloadData in
            Task { @MainActor [weak self] in
                guard let self, self.isEnabled else { return }
                self.onIncomingMessage?(event, payloadData)
            }
        }
        transport.start(authToken: token, localDeviceKey: localDeviceKey, platform: platform)
        #endif
    }

    public func stop() {
        isEnabled = false
        lanPeerKeys = []
        peerCount = 0
        #if canImport(Network)
        transport.stop()
        #endif
    }

    public func send(event: String, payloadJSON: Data, toDeviceKey: String) async -> Bool {
        guard isEnabled else { return false }
        #if canImport(Network)
        return await transport.send(event: event, payloadJSON: payloadJSON, toDeviceKey: toDeviceKey)
        #else
        return false
        #endif
    }
}

#if canImport(Network)
private final class OnceSendGuard: @unchecked Sendable {
    private let lock = NSLock()
    private var finished = false
    private let conn: NWConnection
    private let continuation: CheckedContinuation<Bool, Never>

    init(conn: NWConnection, continuation: CheckedContinuation<Bool, Never>) {
        self.conn = conn
        self.continuation = continuation
    }

    func complete(_ ok: Bool) {
        lock.lock()
        guard !finished else {
            lock.unlock()
            return
        }
        finished = true
        lock.unlock()
        conn.cancel()
        continuation.resume(returning: ok)
    }
}

private final class LanMeshTransport: @unchecked Sendable {
    private static let serviceType = "_orbit-mesh._tcp"
    private let queue = DispatchQueue(label: "com.intellidream.daily.orbit.lan", qos: .utility)

    private var listener: NWListener?
    private var browser: NWBrowser?
    private var authToken: String = ""
    private var userTag: String = ""
    private var localDeviceKey: String = ""
    private var discoveredPeers: [String: NWEndpoint] = [:]

    var onPeersChanged: (@Sendable (Set<String>) -> Void)?
    var onMessage: (@Sendable (_ event: String, _ payloadData: Data) -> Void)?

    func start(authToken: String, localDeviceKey: String, platform: String) {
        queue.async { [weak self] in
            self?.stopOnQueue()
            guard let self else { return }
            self.authToken = authToken
            self.userTag = String(authToken.prefix(12))
            self.localDeviceKey = localDeviceKey
            self.startListenerOnQueue(localDeviceKey: localDeviceKey, platform: platform)
            self.startBrowserOnQueue()
        }
    }

    func stop() {
        queue.async { [weak self] in
            self?.stopOnQueue()
        }
    }

    func send(event: String, payloadJSON: Data, toDeviceKey: String) async -> Bool {
        await withCheckedContinuation { continuation in
            queue.async { [weak self] in
                guard let self,
                      let endpoint = self.discoveredPeers[toDeviceKey],
                      !self.authToken.isEmpty else {
                    continuation.resume(returning: false)
                    return
                }

                guard let payloadText = String(data: payloadJSON, encoding: .utf8),
                      let authData = try? JSONSerialization.data(withJSONObject: ["auth": self.authToken, "event": event]),
                      var header = String(data: authData, encoding: .utf8) else {
                    continuation.resume(returning: false)
                    return
                }
                if header.hasSuffix("}") {
                    header.removeLast()
                    header += ",\"payload\":\(payloadText)}\n"
                } else {
                    continuation.resume(returning: false)
                    return
                }
                guard let frameData = header.data(using: .utf8) else {
                    continuation.resume(returning: false)
                    return
                }

                let conn = NWConnection(to: endpoint, using: .tcp)
                let sendOnce = OnceSendGuard(conn: conn, continuation: continuation)

                self.queue.asyncAfter(deadline: .now() + 0.8) {
                    sendOnce.complete(false)
                }

                conn.stateUpdateHandler = { state in
                    switch state {
                    case .ready:
                        conn.send(content: frameData, completion: .contentProcessed { err in
                            sendOnce.complete(err == nil)
                        })
                    case .failed, .cancelled:
                        sendOnce.complete(false)
                    default:
                        break
                    }
                }
                conn.start(queue: self.queue)
            }
        }
    }

    private func stopOnQueue() {
        listener?.cancel()
        listener = nil
        browser?.cancel()
        browser = nil
        discoveredPeers.removeAll()
        onPeersChanged?([])
    }

    private func startListenerOnQueue(localDeviceKey: String, platform: String) {
        do {
            let params = NWParameters.tcp
            params.allowLocalEndpointReuse = true
            let listener = try NWListener(using: params)
            let txt = NWTXTRecord([
                "dk": localDeviceKey,
                "u": userTag,
                "p": platform
            ])
            listener.service = NWListener.Service(type: Self.serviceType, txtRecord: txt)
            listener.newConnectionHandler = { [weak self] conn in
                self?.handleInboundConnection(conn)
            }
            listener.stateUpdateHandler = { state in
                if case .failed = state {
                    listener.cancel()
                }
            }
            listener.start(queue: queue)
            self.listener = listener
        } catch {
            // Non-fatal on sandbox/interface restriction
        }
    }

    private func startBrowserOnQueue() {
        let params = NWParameters()
        params.includePeerToPeer = true
        let descriptor = NWBrowser.Descriptor.bonjourWithTXTRecord(type: Self.serviceType, domain: nil)
        let browser = NWBrowser(for: descriptor, using: params)
        browser.browseResultsChangedHandler = { [weak self] results, _ in
            guard let self else { return }
            var next: [String: NWEndpoint] = [:]
            for r in results {
                if case .bonjour(let txt) = r.metadata {
                    let dk = Self.txtValue(txt, key: "dk")
                    let u = Self.txtValue(txt, key: "u")
                    if let dk, !dk.isEmpty, dk != self.localDeviceKey, u == self.userTag {
                        next[dk] = r.endpoint
                    }
                }
            }
            self.discoveredPeers = next
            self.onPeersChanged?(Set(next.keys))
        }
        browser.start(queue: queue)
        self.browser = browser
    }

    private static func txtValue(_ txt: NWTXTRecord, key: String) -> String? {
        guard let entry = txt.getEntry(for: key) else { return nil }
        if case .string(let val) = entry {
            return val
        }
        return nil
    }

    private func handleInboundConnection(_ conn: NWConnection) {
        conn.start(queue: queue)
        receiveUntilNewline(conn: conn, buffer: Data())
    }

    private func receiveUntilNewline(conn: NWConnection, buffer: Data) {
        conn.receive(minimumIncompleteLength: 1, maximumLength: 65_536) { [weak self] data, _, isComplete, error in
            guard let self else {
                conn.cancel()
                return
            }
            var acc = buffer
            if let data { acc.append(data) }
            if let newlineIdx = acc.firstIndex(of: 0x0A) {
                let line = acc[..<newlineIdx]
                self.processEnvelopeData(Data(line))
                conn.cancel()
                return
            }
            if isComplete || error != nil || acc.count > 65_536 {
                if !acc.isEmpty && acc.count <= 65_536 {
                    self.processEnvelopeData(acc)
                }
                conn.cancel()
                return
            }
            self.receiveUntilNewline(conn: conn, buffer: acc)
        }
    }

    private func processEnvelopeData(_ lineData: Data) {
        guard let obj = try? JSONSerialization.jsonObject(with: lineData) as? [String: Any],
              let auth = obj["auth"] as? String,
              auth == authToken,
              let event = obj["event"] as? String,
              let payloadObj = obj["payload"],
              let payloadData = try? JSONSerialization.data(withJSONObject: payloadObj) else {
            return
        }
        onMessage?(event, payloadData)
    }
}
#endif
