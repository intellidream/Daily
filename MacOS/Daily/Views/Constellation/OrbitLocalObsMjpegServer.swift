import Foundation
import Network
import Combine

/// Strictly localhost-only HTTP/MJPEG server (`127.0.0.1`) for feeding Orbit camera angles into
/// OBS Studio (Media Source / Browser Source) -> OBS Virtual Camera -> Zoom / Meet / Teams.
/// Uses the macOS App Sandbox `com.apple.security.network.server` entitlement on loopback only.
@MainActor
public final class OrbitLocalObsMjpegServer: ObservableObject {
    public static let shared = OrbitLocalObsMjpegServer()

    @Published public private(set) var activePort: UInt16?
    @Published public private(set) var isRunning: Bool = false

    private let core = ObsMjpegCore()

    private init() {
        core.onPortChanged = { [weak self] port in
            Task { @MainActor [weak self] in
                self?.activePort = port
                self?.isRunning = (port != nil)
            }
        }
    }

    public func ensureStarted() {
        core.ensureStarted()
    }

    public func stop() {
        core.stop()
        activePort = nil
        isRunning = false
    }

    public func setFocusedSession(_ sessionId: String?) {
        core.setFocusedSession(sessionId)
    }

    public func registerSession(sessionId: String, slug: String) {
        core.registerSession(sessionId: sessionId, slug: slug)
    }

    public func unregisterSession(_ sessionId: String) {
        core.unregisterSession(sessionId)
    }

    nonisolated public func pushFrame(sessionId: String, jpegData: Data) {
        core.pushFrame(sessionId: sessionId, jpegData: jpegData)
    }

    public func activeStreamUrl(htmlWrapper: Bool = false) -> String? {
        guard let port = activePort else { return nil }
        return htmlWrapper
            ? "http://127.0.0.1:\(port)/cam/active"
            : "http://127.0.0.1:\(port)/cam/active.mjpeg"
    }

    public func streamUrl(forSlug slug: String, htmlWrapper: Bool = false) -> String? {
        guard let port = activePort else { return nil }
        return htmlWrapper
            ? "http://127.0.0.1:\(port)/cam/\(slug)"
            : "http://127.0.0.1:\(port)/cam/\(slug).mjpeg"
    }
}

private final class ObsHttpClient: @unchecked Sendable {
    let id = UUID()
    let conn: NWConnection
    let targetSlug: String? // nil => follow focused active session
    var isWriting = false

    init(conn: NWConnection, targetSlug: String?) {
        self.conn = conn
        self.targetSlug = targetSlug
    }
}

private final class ObsMjpegCore: @unchecked Sendable {
    private let queue = DispatchQueue(label: "com.intellidream.daily.orbit.obsmjpeg", qos: .userInitiated)
    private var listener: NWListener?
    private var started = false
    private var focusedSessionId: String?
    private var sessionToSlug: [String: String] = [:]
    private var slugToSession: [String: String] = [:]
    private var clients: [UUID: ObsHttpClient] = [:]

    var onPortChanged: (@Sendable (UInt16?) -> Void)?

    func ensureStarted() {
        queue.async { [weak self] in
            guard let self, !self.started else { return }
            self.started = true
            self.startListener(preferredPort: 19847)
        }
    }

    func stop() {
        queue.async { [weak self] in
            guard let self else { return }
            self.started = false
            self.listener?.cancel()
            self.listener = nil
            for (_, c) in self.clients {
                c.conn.cancel()
            }
            self.clients.removeAll()
            self.sessionToSlug.removeAll()
            self.slugToSession.removeAll()
            self.focusedSessionId = nil
            self.onPortChanged?(nil)
        }
    }

    func setFocusedSession(_ sessionId: String?) {
        queue.async { [weak self] in
            self?.focusedSessionId = sessionId
        }
    }

    func registerSession(sessionId: String, slug: String) {
        queue.async { [weak self] in
            guard let self else { return }
            var uniqueSlug = slug
            if let existing = self.slugToSession[uniqueSlug], existing != sessionId {
                uniqueSlug = "\(slug)-\(String(sessionId.prefix(4)))"
            }
            self.sessionToSlug[sessionId] = uniqueSlug
            self.slugToSession[uniqueSlug] = sessionId
            if self.focusedSessionId == nil {
                self.focusedSessionId = sessionId
            }
        }
    }

    func unregisterSession(_ sessionId: String) {
        queue.async { [weak self] in
            guard let self else { return }
            if let slug = self.sessionToSlug.removeValue(forKey: sessionId) {
                self.slugToSession.removeValue(forKey: slug)
            }
            if self.focusedSessionId == sessionId {
                self.focusedSessionId = self.sessionToSlug.keys.first
            }
        }
    }

    func pushFrame(sessionId: String, jpegData: Data) {
        guard !jpegData.isEmpty else { return }
        let headerStr = "--orbitframe\r\nContent-Type: image/jpeg\r\nContent-Length: \(jpegData.count)\r\n\r\n"
        guard let hdrData = headerStr.data(using: .utf8),
              let crlf = "\r\n".data(using: .utf8) else { return }
        var build = Data(capacity: hdrData.count + jpegData.count + 2)
        build.append(hdrData)
        build.append(jpegData)
        build.append(crlf)
        let partPacket = build

        queue.async { [weak self] in
            guard let self, self.started, !self.clients.isEmpty else { return }
            let activeSid = self.focusedSessionId ?? self.sessionToSlug.keys.first
            for (cid, client) in self.clients {
                let matches: Bool
                if let targetSlug = client.targetSlug {
                    matches = (self.slugToSession[targetSlug] == sessionId)
                } else {
                    matches = (activeSid == sessionId)
                }
                guard matches, !client.isWriting else { continue }
                client.isWriting = true
                client.conn.send(content: partPacket, completion: .contentProcessed { [weak self] err in
                    self?.queue.async { [weak self] in
                        guard let self else { return }
                        if err != nil {
                            if let removed = self.clients.removeValue(forKey: cid) {
                                removed.conn.cancel()
                            }
                        } else if let cur = self.clients[cid] {
                            cur.isWriting = false
                        }
                    }
                })
            }
        }
    }

    private func startListener(preferredPort: UInt16) {
        do {
            let params = NWParameters.tcp
            params.allowLocalEndpointReuse = true
            let port = preferredPort > 0 ? (NWEndpoint.Port(rawValue: preferredPort) ?? .any) : .any
            params.requiredLocalEndpoint = NWEndpoint.hostPort(host: .ipv4(.loopback), port: port)
            let listener = try NWListener(using: params)
            listener.newConnectionHandler = { [weak self] conn in
                self?.handleInboundHttp(conn)
            }
            listener.stateUpdateHandler = { [weak self] state in
                guard let self else { return }
                switch state {
                case .ready:
                    if let assigned = listener.port?.rawValue {
                        self.onPortChanged?(assigned)
                    }
                case .failed:
                    listener.cancel()
                    if preferredPort != 0 && self.started {
                        self.startListener(preferredPort: 0)
                    }
                default:
                    break
                }
            }
            listener.start(queue: queue)
            self.listener = listener
        } catch {
            if preferredPort != 0 && started {
                startListener(preferredPort: 0)
            }
        }
    }

    private func handleInboundHttp(_ conn: NWConnection) {
        conn.start(queue: queue)
        readHttpRequest(conn: conn, buffer: Data())
    }

    private func readHttpRequest(conn: NWConnection, buffer: Data) {
        conn.receive(minimumIncompleteLength: 1, maximumLength: 8192) { [weak self] data, _, isComplete, error in
            guard let self else { conn.cancel(); return }
            var acc = buffer
            if let data { acc.append(data) }
            if let text = String(data: acc, encoding: .utf8),
               text.contains("\r\n\r\n") || text.contains("\n\n") || isComplete || error != nil {
                self.dispatchHttpRequest(text, conn: conn)
                return
            }
            if acc.count > 16_384 {
                conn.cancel()
                return
            }
            self.readHttpRequest(conn: conn, buffer: acc)
        }
    }

    private func dispatchHttpRequest(_ rawHttp: String, conn: NWConnection) {
        let firstLine = rawHttp.components(separatedBy: .newlines).first ?? ""
        let parts = firstLine.split(separator: " ")
        let rawPath = parts.count >= 2 ? String(parts[1]) : "/"
        let cleanPath = rawPath.split(separator: "?").first.map(String.init) ?? "/"

        if cleanPath.hasSuffix(".mjpeg") {
            let trimmed = cleanPath.replacingOccurrences(of: "/cam/", with: "")
                .replacingOccurrences(of: ".mjpeg", with: "")
            let targetSlug: String? = (trimmed == "active" || trimmed.isEmpty) ? nil : trimmed
            if let targetSlug, slugToSession[targetSlug] == nil {
                sendTextResponse(conn: conn, status: "404 Not Found", contentType: "text/plain", body: "Camera stream not active")
                return
            }
            let headers = "HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=orbitframe\r\nCache-Control: no-cache, no-store, must-revalidate\r\nPragma: no-cache\r\nConnection: close\r\n\r\n"
            guard let headerData = headers.data(using: .utf8) else { conn.cancel(); return }
            let client = ObsHttpClient(conn: conn, targetSlug: targetSlug)
            conn.stateUpdateHandler = { [weak self] st in
                if case .failed = st {
                    self?.queue.async { [weak self] in self?.clients.removeValue(forKey: client.id) }
                } else if case .cancelled = st {
                    self?.queue.async { [weak self] in self?.clients.removeValue(forKey: client.id) }
                }
            }
            conn.send(content: headerData, completion: .contentProcessed { [weak self] err in
                self?.queue.async { [weak self] in
                    guard let self, err == nil, self.started else { conn.cancel(); return }
                    self.clients[client.id] = client
                }
            })
            return
        }

        // Serve lightweight HTML wrapper for OBS Browser Source
        let streamTarget: String
        if cleanPath.hasPrefix("/cam/") {
            let slug = String(cleanPath.dropFirst(5)).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            streamTarget = "/cam/\(slug.isEmpty ? "active" : slug).mjpeg"
        } else {
            streamTarget = "/cam/active.mjpeg"
        }
        let html = """
        <!doctype html><html><head><meta charset="utf-8"><style>html,body{margin:0;padding:0;width:100%;height:100%;background:#000;overflow:hidden}img{width:100%;height:100%;object-fit:contain;display:block}</style></head><body><img src="\(streamTarget)"/></body></html>
        """
        sendTextResponse(conn: conn, status: "200 OK", contentType: "text/html; charset=utf-8", body: html)
    }

    private func sendTextResponse(conn: NWConnection, status: String, contentType: String, body: String) {
        let bodyData = body.data(using: .utf8) ?? Data()
        let resp = "HTTP/1.1 \(status)\r\nContent-Type: \(contentType)\r\nContent-Length: \(bodyData.count)\r\nConnection: close\r\n\r\n"
        var full = resp.data(using: .utf8) ?? Data()
        full.append(bodyData)
        conn.send(content: full, completion: .contentProcessed { _ in conn.cancel() })
    }
}
