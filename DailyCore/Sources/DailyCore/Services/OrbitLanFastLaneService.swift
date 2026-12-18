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

    public func hasPeer(_ deviceKey: String) -> Bool {
        isEnabled && lanPeerKeys.contains(deviceKey)
    }

    public func probePeer(_ deviceKey: String) async -> Bool {
        guard isEnabled else { return false }
        #if canImport(Network)
        return await transport.probePeer(deviceKey: deviceKey)
        #else
        return false
        #endif
    }

    public func refreshDiscovery() {
        guard isEnabled else { return }
        #if canImport(Network)
        transport.refreshBrowser()
        #endif
    }

    public func registerHostedFile(token: String, url: URL, fileName: String, fileSize: Int64) {
        #if canImport(Network)
        transport.registerHostedFile(token: token, url: url, fileName: fileName, fileSize: fileSize)
        #endif
    }

    public func unregisterHostedFile(token: String) {
        #if canImport(Network)
        transport.unregisterHostedFile(token: token)
        #endif
    }

    public func registerCameraStream(token: String) {
        #if canImport(Network)
        transport.registerCameraStream(token: token)
        #endif
    }

    public func unregisterCameraStream(token: String) {
        #if canImport(Network)
        transport.unregisterCameraStream(token: token)
        #endif
    }

    public func pushCameraFrame(token: String, jpegData: Data) {
        guard isEnabled, !jpegData.isEmpty, jpegData.count <= 2_000_000 else { return }
        #if canImport(Network)
        transport.pushCameraFrame(token: token, jpegData: jpegData)
        #endif
    }

    public func subscribeCameraStream(
        cameraToken: String,
        fromDeviceKey: String,
        onFrame: @escaping @Sendable (Data) -> Void,
        onStateChanged: @escaping @Sendable (Bool) -> Void
    ) -> UUID {
        #if canImport(Network)
        return transport.subscribeCameraStream(
            cameraToken: cameraToken,
            fromDeviceKey: fromDeviceKey,
            onFrame: onFrame,
            onStateChanged: onStateChanged
        )
        #else
        return UUID()
        #endif
    }

    public func unsubscribeCameraStream(id: UUID) {
        #if canImport(Network)
        transport.unsubscribeCameraStream(id: id)
        #endif
    }

    public func downloadFile(
        lanToken: String,
        fromDeviceKey: String,
        destinationURL: URL,
        onProgress: (@Sendable (Double) -> Void)? = nil
    ) async -> Bool {
        guard isEnabled else { return false }
        #if canImport(Network)
        return await transport.downloadFile(
            lanToken: lanToken,
            fromDeviceKey: fromDeviceKey,
            destinationURL: destinationURL,
            onProgress: onProgress
        )
        #else
        return false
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

    private struct HostedFileEntry {
        let url: URL
        let fileName: String
        let fileSize: Int64
        let expiresAt: Date
    }

    private final class CameraSubscriber: @unchecked Sendable {
        let id = UUID()
        let token: String
        let conn: NWConnection
        var isWriting = false

        init(token: String, conn: NWConnection) {
            self.token = token
            self.conn = conn
        }
    }

    private final class CameraStreamClient: @unchecked Sendable {
        let id: UUID
        let conn: NWConnection
        var cancelled = false
        let onFrame: @Sendable (Data) -> Void
        let onStateChanged: @Sendable (Bool) -> Void

        init(id: UUID, conn: NWConnection, onFrame: @escaping @Sendable (Data) -> Void, onStateChanged: @escaping @Sendable (Bool) -> Void) {
            self.id = id
            self.conn = conn
            self.onFrame = onFrame
            self.onStateChanged = onStateChanged
        }
    }

    private var listener: NWListener?
    private var browser: NWBrowser?
    private var authToken: String = ""
    private var userTag: String = ""
    private var localDeviceKey: String = ""
    private var discoveredPeers: [String: NWEndpoint] = [:]
    private var hostedFiles: [String: HostedFileEntry] = [:]
    private var activeCameraTokens: Set<String> = []
    private var cameraSubscribers: [UUID: CameraSubscriber] = [:]
    private var activeStreamClients: [UUID: CameraStreamClient] = [:]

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

    func refreshBrowser() {
        queue.async { [weak self] in
            guard let self, self.listener != nil else { return }
            self.browser?.cancel()
            self.browser = nil
            self.startBrowserOnQueue()
        }
    }

    func registerHostedFile(token: String, url: URL, fileName: String, fileSize: Int64) {
        queue.async { [weak self] in
            guard let self else { return }
            let now = Date()
            let expired = self.hostedFiles.filter { $0.value.expiresAt <= now }
            for (_, entry) in expired {
                Self.cleanupStagedFileIfNeeded(entry.url)
            }
            self.hostedFiles = self.hostedFiles.filter { $0.value.expiresAt > now }
            self.hostedFiles[token] = HostedFileEntry(
                url: url,
                fileName: fileName,
                fileSize: fileSize,
                expiresAt: now.addingTimeInterval(900)
            )
        }
    }

    func unregisterHostedFile(token: String) {
        queue.async { [weak self] in
            if let removed = self?.hostedFiles.removeValue(forKey: token) {
                Self.cleanupStagedFileIfNeeded(removed.url)
            }
        }
    }

    func registerCameraStream(token: String) {
        queue.async { [weak self] in
            self?.activeCameraTokens.insert(token)
        }
    }

    func unregisterCameraStream(token: String) {
        queue.async { [weak self] in
            guard let self else { return }
            self.activeCameraTokens.remove(token)
            let matchingIds = self.cameraSubscribers.filter { $0.value.token == token }.map(\.key)
            for id in matchingIds {
                if let sub = self.cameraSubscribers.removeValue(forKey: id) {
                    sub.conn.cancel()
                }
            }
        }
    }

    func pushCameraFrame(token: String, jpegData: Data) {
        var build = Data(capacity: 4 + jpegData.count)
        var lenBE = UInt32(jpegData.count).bigEndian
        withUnsafeBytes(of: &lenBE) { build.append(contentsOf: $0) }
        build.append(jpegData)
        let packet = build

        queue.async { [weak self] in
            guard let self, self.activeCameraTokens.contains(token) else { return }
            for (subId, sub) in self.cameraSubscribers where sub.token == token {
                if sub.isWriting { continue } // Zero-lag frame drop on slow links
                sub.isWriting = true
                sub.conn.send(content: packet, completion: .contentProcessed { [weak self] err in
                    self?.queue.async { [weak self] in
                        guard let self else { return }
                        if err != nil {
                            if let removed = self.cameraSubscribers.removeValue(forKey: subId) {
                                removed.conn.cancel()
                            }
                        } else if let current = self.cameraSubscribers[subId] {
                            current.isWriting = false
                        }
                    }
                })
            }
        }
    }

    func subscribeCameraStream(
        cameraToken: String,
        fromDeviceKey: String,
        onFrame: @escaping @Sendable (Data) -> Void,
        onStateChanged: @escaping @Sendable (Bool) -> Void
    ) -> UUID {
        let clientId = UUID()
        queue.async { [weak self] in
            guard let self,
                  let endpoint = self.discoveredPeers[fromDeviceKey],
                  !self.authToken.isEmpty,
                  let reqData = try? JSONSerialization.data(withJSONObject: [
                      "auth": self.authToken,
                      "event": "cam_subscribe",
                      "payload": ["camera_token": cameraToken]
                  ]),
                  var reqText = String(data: reqData, encoding: .utf8) else {
                onStateChanged(false)
                return
            }
            reqText += "\n"
            guard let frameData = reqText.data(using: .utf8) else {
                onStateChanged(false)
                return
            }

            let params = NWParameters.tcp
            if let tcp = params.defaultProtocolStack.transportProtocol as? NWProtocolTCP.Options {
                tcp.noDelay = true
            }
            let conn = NWConnection(to: endpoint, using: params)
            let client = CameraStreamClient(id: clientId, conn: conn, onFrame: onFrame, onStateChanged: onStateChanged)
            self.activeStreamClients[clientId] = client

            conn.stateUpdateHandler = { [weak self] state in
                guard let self else { return }
                switch state {
                case .ready:
                    conn.send(content: frameData, completion: .contentProcessed { [weak self] err in
                        guard let self else { return }
                        if err != nil || client.cancelled {
                            self.finishStreamClient(clientId, notifyDisconnected: true)
                            return
                        }
                        self.readCameraStreamHandshake(client: client, buffer: Data())
                    })
                case .failed, .cancelled:
                    self.finishStreamClient(clientId, notifyDisconnected: true)
                default:
                    break
                }
            }
            conn.start(queue: self.queue)
        }
        return clientId
    }

    func unsubscribeCameraStream(id: UUID) {
        queue.async { [weak self] in
            self?.finishStreamClient(id, notifyDisconnected: false)
        }
    }

    private func finishStreamClient(_ id: UUID, notifyDisconnected: Bool) {
        guard let client = activeStreamClients.removeValue(forKey: id) else { return }
        client.cancelled = true
        client.conn.cancel()
        if notifyDisconnected {
            client.onStateChanged(false)
        }
    }

    private func readCameraStreamHandshake(client: CameraStreamClient, buffer: Data) {
        guard !client.cancelled else { return }
        client.conn.receive(minimumIncompleteLength: 1, maximumLength: 16_384) { [weak self] data, _, isComplete, error in
            guard let self, !client.cancelled else { return }
            if error != nil {
                self.finishStreamClient(client.id, notifyDisconnected: true)
                return
            }
            var acc = buffer
            if let data, !data.isEmpty { acc.append(data) }
            if let nl = acc.firstIndex(of: 0x0A) {
                let headerData = Data(acc[..<nl])
                let remainder = Data(acc[acc.index(after: nl)...])
                guard let obj = try? JSONSerialization.jsonObject(with: headerData) as? [String: Any],
                      (obj["ok"] as? Bool) == true else {
                    self.finishStreamClient(client.id, notifyDisconnected: true)
                    return
                }
                client.onStateChanged(true)
                self.readCameraFrames(client: client, buffer: remainder)
                return
            }
            if isComplete || acc.count > 16_384 {
                self.finishStreamClient(client.id, notifyDisconnected: true)
                return
            }
            self.readCameraStreamHandshake(client: client, buffer: acc)
        }
    }

    private func readCameraFrames(client: CameraStreamClient, buffer: Data) {
        guard !client.cancelled else { return }
        var acc = buffer
        while acc.count >= 4 {
            let b0 = Int(acc[acc.startIndex])
            let b1 = Int(acc[acc.index(acc.startIndex, offsetBy: 1)])
            let b2 = Int(acc[acc.index(acc.startIndex, offsetBy: 2)])
            let b3 = Int(acc[acc.index(acc.startIndex, offsetBy: 3)])
            let frameLen = (b0 << 24) | (b1 << 16) | (b2 << 8) | b3
            if frameLen <= 0 || frameLen > 2_000_000 {
                finishStreamClient(client.id, notifyDisconnected: true)
                return
            }
            guard acc.count >= 4 + frameLen else { break }
            let startIdx = acc.index(acc.startIndex, offsetBy: 4)
            let endIdx = acc.index(startIdx, offsetBy: frameLen)
            let frameData = Data(acc[startIdx..<endIdx])
            acc.removeSubrange(acc.startIndex..<endIdx)
            client.onFrame(frameData)
        }
        let pendingBuffer = acc.isEmpty ? Data() : acc
        client.conn.receive(minimumIncompleteLength: 1, maximumLength: 262_144) { [weak self] data, _, isComplete, error in
            guard let self, !client.cancelled else { return }
            var nextBuf = pendingBuffer
            if let data, !data.isEmpty {
                nextBuf.append(data)
            }
            if error != nil || (isComplete && nextBuf.count < 4) {
                self.finishStreamClient(client.id, notifyDisconnected: true)
                return
            }
            self.readCameraFrames(client: client, buffer: nextBuf)
        }
    }

    func probePeer(deviceKey: String) async -> Bool {
        await withCheckedContinuation { continuation in
            queue.async { [weak self] in
                guard let self,
                      let endpoint = self.discoveredPeers[deviceKey],
                      !self.authToken.isEmpty,
                      let pingData = try? JSONSerialization.data(withJSONObject: [
                          "auth": self.authToken,
                          "event": "ping",
                          "payload": [String: String]()
                      ]),
                      var pingText = String(data: pingData, encoding: .utf8) else {
                    self?.evictPeerOnQueue(deviceKey)
                    continuation.resume(returning: false)
                    return
                }
                pingText += "\n"
                guard let frameData = pingText.data(using: .utf8) else {
                    continuation.resume(returning: false)
                    return
                }

                let conn = NWConnection(to: endpoint, using: .tcp)
                let sendOnce = OnceSendGuard(conn: conn, continuation: continuation)

                self.queue.asyncAfter(deadline: .now() + 0.65) { [weak self] in
                    self?.evictPeerOnQueue(deviceKey)
                    sendOnce.complete(false)
                }

                conn.stateUpdateHandler = { [weak self] state in
                    switch state {
                    case .ready:
                        conn.send(content: frameData, completion: .contentProcessed { err in
                            if err != nil {
                                self?.evictPeerOnQueue(deviceKey)
                                sendOnce.complete(false)
                                return
                            }
                            conn.receive(minimumIncompleteLength: 1, maximumLength: 512) { data, _, _, recvErr in
                                if recvErr == nil, let data, !data.isEmpty {
                                    sendOnce.complete(true)
                                } else {
                                    self?.evictPeerOnQueue(deviceKey)
                                    sendOnce.complete(false)
                                }
                            }
                        })
                    case .failed, .cancelled:
                        self?.evictPeerOnQueue(deviceKey)
                        sendOnce.complete(false)
                    default:
                        break
                    }
                }
                conn.start(queue: self.queue)
            }
        }
    }

    private func evictPeerOnQueue(_ deviceKey: String) {
        if discoveredPeers.removeValue(forKey: deviceKey) != nil {
            onPeersChanged?(Set(discoveredPeers.keys))
        }
    }

    private static func cleanupStagedFileIfNeeded(_ url: URL) {
        guard url.path.contains("/OrbitHosted/") else { return }
        try? FileManager.default.removeItem(at: url.deletingLastPathComponent())
    }

    func downloadFile(
        lanToken: String,
        fromDeviceKey: String,
        destinationURL: URL,
        onProgress: (@Sendable (Double) -> Void)?
    ) async -> Bool {
        await withCheckedContinuation { continuation in
            queue.async { [weak self] in
                guard let self,
                      let endpoint = self.discoveredPeers[fromDeviceKey],
                      !self.authToken.isEmpty,
                      let reqData = try? JSONSerialization.data(withJSONObject: [
                          "auth": self.authToken,
                          "event": "file_fetch",
                          "payload": ["lan_token": lanToken]
                      ]),
                      var reqText = String(data: reqData, encoding: .utf8) else {
                    continuation.resume(returning: false)
                    return
                }
                reqText += "\n"
                guard let frameData = reqText.data(using: .utf8) else {
                    continuation.resume(returning: false)
                    return
                }

                let conn = NWConnection(to: endpoint, using: .tcp)
                let sendOnce = OnceSendGuard(conn: conn, continuation: continuation)

                self.queue.asyncAfter(deadline: .now() + 90.0) {
                    sendOnce.complete(false)
                }

                conn.stateUpdateHandler = { state in
                    switch state {
                    case .ready:
                        conn.send(content: frameData, completion: .contentProcessed { err in
                            if err != nil {
                                sendOnce.complete(false)
                                return
                            }
                            self.receiveFileStream(
                                conn: conn,
                                destinationURL: destinationURL,
                                headerBuffer: Data(),
                                expectedBytes: nil,
                                writtenBytes: 0,
                                fileHandle: nil,
                                onProgress: onProgress,
                                finish: { ok in sendOnce.complete(ok) }
                            )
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
        for (_, entry) in hostedFiles {
            Self.cleanupStagedFileIfNeeded(entry.url)
        }
        hostedFiles.removeAll()
        activeCameraTokens.removeAll()
        for (_, sub) in cameraSubscribers {
            sub.conn.cancel()
        }
        cameraSubscribers.removeAll()
        for (_, client) in activeStreamClients {
            client.cancelled = true
            client.conn.cancel()
        }
        activeStreamClients.removeAll()
        onPeersChanged?([])
    }

    private func startListenerOnQueue(localDeviceKey: String, platform: String) {
        do {
            let params = NWParameters.tcp
            params.allowLocalEndpointReuse = true
            params.includePeerToPeer = true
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
                self.processEnvelopeData(Data(line), replyConn: conn)
                return
            }
            if isComplete || error != nil || acc.count > 65_536 {
                if !acc.isEmpty && acc.count <= 65_536 {
                    self.processEnvelopeData(acc, replyConn: nil)
                }
                conn.cancel()
                return
            }
            self.receiveUntilNewline(conn: conn, buffer: acc)
        }
    }

    private func processEnvelopeData(_ lineData: Data, replyConn: NWConnection?) {
        guard let obj = try? JSONSerialization.jsonObject(with: lineData) as? [String: Any],
              let auth = obj["auth"] as? String,
              auth == authToken,
              let event = obj["event"] as? String,
              let payloadObj = obj["payload"] else {
            replyConn?.cancel()
            return
        }
        if event == "ping", let conn = replyConn {
            let pongData = "{\"ok\":true}\n".data(using: .utf8) ?? Data()
            conn.send(content: pongData, completion: .contentProcessed { _ in conn.cancel() })
            return
        }
        if event == "file_fetch", let conn = replyConn {
            let payloadMap = payloadObj as? [String: Any]
            let token = (payloadMap?["lan_token"] as? String) ?? ""
            streamHostedFile(token: token, over: conn)
            return
        }
        if event == "cam_subscribe", let conn = replyConn {
            let payloadMap = payloadObj as? [String: Any]
            let token = (payloadMap?["camera_token"] as? String) ?? ""
            attachCameraSubscriber(token: token, over: conn)
            return
        }
        replyConn?.cancel()
        guard let payloadData = try? JSONSerialization.data(withJSONObject: payloadObj) else { return }
        onMessage?(event, payloadData)
    }

    private func attachCameraSubscriber(token: String, over conn: NWConnection) {
        guard !token.isEmpty, activeCameraTokens.contains(token) else {
            let errData = "{\"ok\":false,\"error\":\"not_found\"}\n".data(using: .utf8) ?? Data()
            conn.send(content: errData, completion: .contentProcessed { _ in conn.cancel() })
            return
        }
        let okData = "{\"ok\":true,\"codec\":\"mjpeg\"}\n".data(using: .utf8) ?? Data()
        let sub = CameraSubscriber(token: token, conn: conn)
        conn.stateUpdateHandler = { [weak self] state in
            if case .failed = state {
                self?.queue.async { [weak self] in
                    self?.cameraSubscribers.removeValue(forKey: sub.id)
                }
            } else if case .cancelled = state {
                self?.queue.async { [weak self] in
                    self?.cameraSubscribers.removeValue(forKey: sub.id)
                }
            }
        }
        conn.send(content: okData, completion: .contentProcessed { [weak self] err in
            self?.queue.async { [weak self] in
                guard let self, err == nil, self.activeCameraTokens.contains(token) else {
                    conn.cancel()
                    return
                }
                self.cameraSubscribers[sub.id] = sub
            }
        })
    }

    private func streamHostedFile(token: String, over conn: NWConnection) {
        let now = Date()
        guard let entry = hostedFiles[token], entry.expiresAt > now else {
            let errData = "{\"ok\":false,\"error\":\"not_found\"}\n".data(using: .utf8) ?? Data()
            conn.send(content: errData, completion: .contentProcessed { _ in conn.cancel() })
            return
        }
        guard let handle = try? FileHandle(forReadingFrom: entry.url) else {
            let errData = "{\"ok\":false,\"error\":\"unreadable\"}\n".data(using: .utf8) ?? Data()
            conn.send(content: errData, completion: .contentProcessed { _ in conn.cancel() })
            return
        }
        let headerObj: [String: Any] = ["ok": true, "file_size": entry.fileSize, "file_name": entry.fileName]
        guard let hData = try? JSONSerialization.data(withJSONObject: headerObj),
              var hStr = String(data: hData, encoding: .utf8) else {
            try? handle.close()
            conn.cancel()
            return
        }
        hStr += "\n"
        guard let headerBytes = hStr.data(using: .utf8) else {
            try? handle.close()
            conn.cancel()
            return
        }

        conn.send(content: headerBytes, completion: .contentProcessed { [weak self] err in
            guard let self, err == nil else {
                try? handle.close()
                conn.cancel()
                return
            }
            self.sendNextFileChunk(handle: handle, conn: conn)
        })
    }

    private func sendNextFileChunk(handle: FileHandle, conn: NWConnection) {
        queue.async { [weak self] in
            guard let self else {
                try? handle.close()
                conn.cancel()
                return
            }
            let chunk = (try? handle.read(upToCount: 65_536)) ?? Data()
            if chunk.isEmpty {
                try? handle.close()
                conn.send(content: nil, contentContext: .finalMessage, isComplete: true, completion: .contentProcessed { _ in
                    conn.cancel()
                })
                return
            }
            conn.send(content: chunk, completion: .contentProcessed { [weak self] err in
                if err != nil {
                    try? handle.close()
                    conn.cancel()
                    return
                }
                self?.sendNextFileChunk(handle: handle, conn: conn)
            })
        }
    }

    private func receiveFileStream(
        conn: NWConnection,
        destinationURL: URL,
        headerBuffer: Data,
        expectedBytes: Int64?,
        writtenBytes: Int64,
        fileHandle: FileHandle?,
        onProgress: (@Sendable (Double) -> Void)?,
        finish: @escaping @Sendable (Bool) -> Void
    ) {
        conn.receive(minimumIncompleteLength: 1, maximumLength: 65_536) { [weak self] data, _, isComplete, error in
            guard let self else {
                try? fileHandle?.close()
                finish(false)
                return
            }
            if let error {
                _ = error
                try? fileHandle?.close()
                finish(false)
                return
            }
            var handle = fileHandle
            var expected = expectedBytes
            var written = writtenBytes
            var acc = headerBuffer

            if let data, !data.isEmpty {
                if expected == nil {
                    acc.append(data)
                    if let newlineIdx = acc.firstIndex(of: 0x0A) {
                        let headerLine = Data(acc[..<newlineIdx])
                        let rest = Data(acc[acc.index(after: newlineIdx)...])
                        guard let json = try? JSONSerialization.jsonObject(with: headerLine) as? [String: Any],
                              (json["ok"] as? Bool) == true,
                              let total = (json["file_size"] as? NSNumber)?.int64Value, total >= 0 else {
                            finish(false)
                            return
                        }
                        expected = total
                        try? FileManager.default.createDirectory(at: destinationURL.deletingLastPathComponent(), withIntermediateDirectories: true)
                        FileManager.default.createFile(atPath: destinationURL.path, contents: nil)
                        guard let newHandle = try? FileHandle(forWritingTo: destinationURL) else {
                            finish(false)
                            return
                        }
                        handle = newHandle
                        acc.removeAll()
                        if !rest.isEmpty {
                            try? newHandle.write(contentsOf: rest)
                            written += Int64(rest.count)
                        }
                    } else if acc.count > 16_384 {
                        finish(false)
                        return
                    }
                } else if let h = handle {
                    try? h.write(contentsOf: data)
                    written += Int64(data.count)
                }
            }

            if let exp = expected, exp > 0 {
                onProgress?(min(1.0, Double(written) / Double(exp)))
            }

            if let exp = expected, written >= exp {
                try? handle?.close()
                finish(true)
                return
            }
            if isComplete {
                try? handle?.close()
                let ok = expected != nil && (expected == 0 || written >= expected!)
                finish(ok)
                return
            }

            self.receiveFileStream(
                conn: conn,
                destinationURL: destinationURL,
                headerBuffer: acc,
                expectedBytes: expected,
                writtenBytes: written,
                fileHandle: handle,
                onProgress: onProgress,
                finish: finish
            )
        }
    }
}
#endif
