import Foundation
import Combine
import LocalAuthentication
import Supabase

public extension Notification.Name {
    static let dailyOpenFeedbackCapture = Notification.Name("dailyOpenFeedbackCapture")
}

/// Centralized Feedback Hub service managing user submissions, GDPR deletion,
/// curated Public Feature Board voting, and biometric-protected Admin triage.
@MainActor
public final class FeedbackService: ObservableObject {
    public static let shared = FeedbackService()

    // MARK: - Published State

    @Published public private(set) var isAdmin: Bool = false
    @Published public private(set) var isAdminUnlockedInMemory: Bool = false
    @Published public var requireAdminBiometrics: Bool = false
    @Published public var showQuickFeedbackButton: Bool = true

    @Published public private(set) var myFeedback: [MyFeedbackItem] = []
    @Published public private(set) var isLoadingMyFeedback: Bool = false

    @Published public private(set) var proposals: [FeatureProposal] = []
    @Published public private(set) var isLoadingProposals: Bool = false

    @Published public private(set) var adminInbox: [AdminFeedbackSummary] = []
    @Published public private(set) var adminTotalCount: Int = 0
    @Published public private(set) var adminNewCount: Int = 0
    @Published public private(set) var adminCriticalCount: Int = 0
    @Published public private(set) var isGeminiConfigured: Bool = false
    @Published public private(set) var isLoadingAdminInbox: Bool = false
    @Published public private(set) var adminDigest: AdminFeedbackDigest?
    @Published public private(set) var isGeneratingDigest: Bool = false

    @Published public private(set) var lastErrorMessage: String?

    private let biometricsPrefKey = "feedback_admin_require_biometrics_v1"
    private let quickButtonPrefKey = "feedback_show_quick_button_v1"
    private var lastAdminCheckUserId: String?
    private var lastMyFeedbackFetch: Date = .distantPast
    private var lastProposalsFetch: Date = .distantPast
    private let proposalsCacheTTL: TimeInterval = 600 // 10 min
    private let myFeedbackCacheTTL: TimeInterval = 300 // 5 min

    private let session: URLSession = {
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 15
        cfg.timeoutIntervalForResource = 30
        return URLSession(configuration: cfg)
    }()

    private init() {
        let defaults = GroupDefaults.shared.userDefaults
        let storedBio = defaults.bool(forKey: biometricsPrefKey)
        self.requireAdminBiometrics = storedBio
        self.isAdminUnlockedInMemory = !storedBio
        if defaults.object(forKey: quickButtonPrefKey) == nil {
            self.showQuickFeedbackButton = true
        } else {
            self.showQuickFeedbackButton = defaults.bool(forKey: quickButtonPrefKey)
        }
    }

    public func setShowQuickFeedbackButton(_ enabled: Bool) {
        showQuickFeedbackButton = enabled
        GroupDefaults.shared.userDefaults.set(enabled, forKey: quickButtonPrefKey)
    }

    // MARK: - Admin Access & Biometric Protection

    public func refreshAdminStatus(force: Bool = false) async {
        guard AuthService.shared.isAuthenticated else {
            isAdmin = false
            lastAdminCheckUserId = nil
            return
        }
        guard let sessionObj = try? await SupabaseService.shared.client.auth.session else {
            isAdmin = false
            return
        }
        let uid = sessionObj.user.id.uuidString.lowercased()
        if !force && lastAdminCheckUserId == uid {
            return
        }
        lastAdminCheckUserId = uid

        do {
            let result: Bool = try await SupabaseService.shared.client
                .rpc("check_is_feedback_admin")
                .execute()
                .value
            isAdmin = result
        } catch {
            isAdmin = false
        }
    }

    public func resetOnSignOut() {
        isAdmin = false
        lastAdminCheckUserId = nil
        myFeedback = []
        adminInbox = []
        adminDigest = nil
        lastMyFeedbackFetch = .distantPast
        lockAdmin()
    }

    public var biometryTypeString: String {
        SupabaseAdminService.shared.biometryTypeString
    }

    public var canUseBiometrics: Bool {
        SupabaseAdminService.shared.canUseBiometrics
    }

    public func lockAdmin() {
        if requireAdminBiometrics {
            isAdminUnlockedInMemory = false
        }
    }

    @discardableResult
    public func setRequireBiometrics(_ enabled: Bool) async -> Bool {
        let context = LAContext()
        context.localizedCancelTitle = "Cancel"
        var authError: NSError?
        let policy: LAPolicy = context.canEvaluatePolicy(.deviceOwnerAuthenticationWithBiometrics, error: &authError)
            ? .deviceOwnerAuthenticationWithBiometrics
            : .deviceOwnerAuthentication

        if context.canEvaluatePolicy(policy, error: &authError) {
            let prompt = enabled
                ? "Authenticate with \(biometryTypeString) to protect Feedback Admin Hub"
                : "Authenticate with \(biometryTypeString) to disable Feedback Admin protection"
            do {
                let ok = try await context.evaluatePolicy(policy, localizedReason: prompt)
                guard ok else { return false }
            } catch {
                return false
            }
        }

        requireAdminBiometrics = enabled
        GroupDefaults.shared.userDefaults.set(enabled, forKey: biometricsPrefKey)
        isAdminUnlockedInMemory = true
        return true
    }

    @discardableResult
    public func unlockAdminIfNeeded() async -> Bool {
        guard requireAdminBiometrics else {
            isAdminUnlockedInMemory = true
            return true
        }
        if isAdminUnlockedInMemory { return true }

        let context = LAContext()
        context.localizedCancelTitle = "Cancel"
        var authError: NSError?
        let policy: LAPolicy = context.canEvaluatePolicy(.deviceOwnerAuthenticationWithBiometrics, error: &authError)
            ? .deviceOwnerAuthenticationWithBiometrics
            : .deviceOwnerAuthentication

        guard context.canEvaluatePolicy(policy, error: &authError) else {
            isAdminUnlockedInMemory = false
            return false
        }

        do {
            let ok = try await context.evaluatePolicy(
                policy,
                localizedReason: "Unlock DayOne Feedback Admin Hub"
            )
            isAdminUnlockedInMemory = ok
            return ok
        } catch {
            isAdminUnlockedInMemory = false
            return false
        }
    }

    // MARK: - User Submission & Media Upload

    public func submitFeedback(draft: FeedbackSubmissionDraft) async throws -> FeedbackIngestResponse {
        lastErrorMessage = nil
        let trimmedBody = draft.body.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedBody.isEmpty else {
            throw NSError(domain: "FeedbackService", code: 400, userInfo: [NSLocalizedDescriptionKey: "Please describe your feedback before sending."])
        }

        let diagnostics = FeedbackDiagnosticsBuffer.shared.buildDiagnosticsPayload(
            module: draft.module,
            includeBasicContext: draft.includeBasicContext,
            includeLogs: draft.includeDiagnostics
        )

        var attachmentSpecs: [[String: Any]] = []
        for att in draft.attachments {
            var item: [String: Any] = [
                "client_id": att.id.uuidString,
                "kind": att.kind.rawValue,
                "mime_type": att.mimeType,
                "size_bytes": att.data.count,
                "is_redacted": att.isRedacted,
                "has_thumbnail": att.thumbnailData != nil
            ]
            if let w = att.width { item["width"] = w }
            if let h = att.height { item["height"] = h }
            if let dur = att.durationSec { item["duration_sec"] = dur }
            attachmentSpecs.append(item)
        }

        var bodyDict: [String: Any] = [
            "kind": draft.kind.rawValue,
            "module": draft.module.rawValue,
            "platform": FeedbackPlatform.currentApplePlatform.rawValue,
            "app_version": draft.includeBasicContext ? FeedbackDiagnosticsBuffer.currentAppVersion() : "",
            "os_version": draft.includeBasicContext ? FeedbackDiagnosticsBuffer.currentOSVersion() : "",
            "device_class": FeedbackDiagnosticsBuffer.currentDeviceClass(),
            "title": draft.title.trimmingCharacters(in: .whitespacesAndNewlines),
            "body": trimmedBody,
            "input_method": draft.inputMethod.rawValue,
            "is_anonymous": draft.isAnonymous,
            "allow_followup": draft.isAnonymous ? false : draft.allowFollowup,
            "allow_public_promotion": draft.allowPublicPromotion,
            "ai_consent": draft.aiConsent,
            "attachments": attachmentSpecs
        ]

        if let diagnostics,
           let diagData = try? JSONEncoder().encode(diagnostics),
           let diagObj = try? JSONSerialization.jsonObject(with: diagData) {
            bodyDict["diagnostics_json"] = diagObj
        }

        let ingest: FeedbackIngestResponse = try await invokeEdgeFunction(name: "feedback-ingest", payload: bodyDict)

        // Upload each attachment binary directly to its Signed Upload URL
        for upload in ingest.uploadUrls {
            guard let draftAtt = draft.attachments.first(where: { $0.id.uuidString == upload.clientId }) else {
                continue
            }
            try await uploadToSignedUrl(upload.signedUploadUrl, data: draftAtt.data, contentType: draftAtt.mimeType)
            if let thumbUrl = upload.thumbSignedUploadUrl, let thumbData = draftAtt.thumbnailData {
                try? await uploadToSignedUrl(thumbUrl, data: thumbData, contentType: "image/jpeg")
            }
        }

        if !draft.isAnonymous {
            lastMyFeedbackFetch = .distantPast
            Task { await self.fetchMyFeedback(forceRefresh: true) }
        }

        return ingest
    }

    private func uploadToSignedUrl(_ signedUrl: String, data: Data, contentType: String) async throws {
        guard let url = URL(string: signedUrl) else { return }
        var req = URLRequest(url: url)
        req.httpMethod = "PUT"
        req.setValue(contentType, forHTTPHeaderField: "Content-Type")
        req.setValue("true", forHTTPHeaderField: "x-upsert")
        req.httpBody = data
        let (_, response) = try await session.data(for: req)
        if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
            throw NSError(
                domain: "FeedbackService",
                code: http.statusCode,
                userInfo: [NSLocalizedDescriptionKey: "Attachment upload failed (HTTP \(http.statusCode))."]
            )
        }
    }

    // MARK: - User "My Feedback" & GDPR Delete

    public func fetchMyFeedback(forceRefresh: Bool = false) async {
        guard AuthService.shared.isAuthenticated else {
            myFeedback = []
            return
        }
        if !forceRefresh && Date().timeIntervalSince(lastMyFeedbackFetch) < myFeedbackCacheTTL && !myFeedback.isEmpty {
            return
        }
        guard let sessionObj = try? await SupabaseService.shared.client.auth.session else { return }

        isLoadingMyFeedback = true
        defer { isLoadingMyFeedback = false }

        do {
            // Explicit column projection (strictly excludes `admin_notes`)
            let rows: [MyFeedbackItem] = try await SupabaseService.shared.client
                .from("feedback_items")
                .select("id,created_at,updated_at,kind,module,platform,title,body,input_method,status,severity,public_reply,public_reply_at,ai_summary,ai_tags,linked_proposal_id")
                .eq("user_id", value: sessionObj.user.id.uuidString.lowercased())
                .order("created_at", ascending: false)
                .limit(50)
                .execute()
                .value

            myFeedback = rows
            lastMyFeedbackFetch = Date()
        } catch {
            lastErrorMessage = error.localizedDescription
        }
    }

    public func deleteMyFeedback(id: String) async throws {
        let _: [String: AnyCodableValue] = try await invokeEdgeFunction(
            name: "feedback-gdpr-delete",
            payload: ["feedback_id": id]
        )
        myFeedback.removeAll { $0.id == id }
        adminInbox.removeAll { $0.id == id }
    }

    // MARK: - Public Curated Feature Board & Voting

    public func fetchProposals(forceRefresh: Bool = false) async {
        guard AuthService.shared.isAuthenticated else {
            proposals = []
            return
        }
        if !forceRefresh && Date().timeIntervalSince(lastProposalsFetch) < proposalsCacheTTL && !proposals.isEmpty {
            return
        }
        guard let sessionObj = try? await SupabaseService.shared.client.auth.session else { return }

        isLoadingProposals = true
        defer { isLoadingProposals = false }

        do {
            async let propsReq: [FeatureProposal] = SupabaseService.shared.client
                .from("feedback_proposals")
                .select("id,title,description,module,status,vote_count,source_feedback_count,created_at,updated_at,shipped_at")
                .order("vote_count", ascending: false)
                .order("created_at", ascending: false)
                .limit(100)
                .execute()
                .value

            async let votesReq: [FeatureProposalVoteRow] = SupabaseService.shared.client
                .from("feedback_proposal_votes")
                .select("proposal_id")
                .eq("user_id", value: sessionObj.user.id.uuidString.lowercased())
                .execute()
                .value

            var fetched = try await propsReq
            let votes = try await votesReq
            let votedIds = Set(votes.map(\.proposalId))
            for idx in fetched.indices {
                fetched[idx].hasUserVoted = votedIds.contains(fetched[idx].id)
            }

            proposals = fetched
            lastProposalsFetch = Date()
        } catch {
            lastErrorMessage = error.localizedDescription
        }
    }

    public func toggleVote(proposalId: String) async {
        guard let idx = proposals.firstIndex(where: { $0.id == proposalId }) else { return }
        let prevVoted = proposals[idx].hasUserVoted
        let prevCount = proposals[idx].voteCount

        // Optimistic update
        proposals[idx].hasUserVoted = !prevVoted
        proposals[idx].voteCount = max(0, prevCount + (prevVoted ? -1 : 1))

        do {
            let res: VoteToggleResponse = try await SupabaseService.shared.client
                .rpc("toggle_proposal_vote", params: ["p_proposal_id": proposalId])
                .execute()
                .value
            if let liveIdx = proposals.firstIndex(where: { $0.id == proposalId }) {
                proposals[liveIdx].hasUserVoted = res.voted
                proposals[liveIdx].voteCount = res.voteCount
            }
        } catch {
            if let liveIdx = proposals.firstIndex(where: { $0.id == proposalId }) {
                proposals[liveIdx].hasUserVoted = prevVoted
                proposals[liveIdx].voteCount = prevCount
            }
            lastErrorMessage = error.localizedDescription
        }
    }

    // MARK: - Admin Console Actions

    public func fetchAdminInbox(
        status: String = "all",
        kind: String = "all",
        module: String = "all",
        platform: String = "all",
        severity: String = "all",
        search: String = "",
        offset: Int = 0,
        limit: Int = 25
    ) async {
        guard isAdmin else { return }
        isLoadingAdminInbox = true
        defer { isLoadingAdminInbox = false }

        do {
            let page: AdminFeedbackInboxPage = try await invokeEdgeFunction(
                name: "feedback-admin",
                payload: [
                    "action": "list",
                    "status": status,
                    "kind": kind,
                    "module": module,
                    "platform": platform,
                    "severity": severity,
                    "search": search,
                    "offset": offset,
                    "limit": limit
                ]
            )
            adminInbox = page.items
            adminTotalCount = page.totalCount
            adminNewCount = page.newCount
            adminCriticalCount = page.criticalCount
            isGeminiConfigured = page.geminiConfigured
        } catch {
            lastErrorMessage = error.localizedDescription
        }
    }

    public func fetchAdminDetail(feedbackId: String) async throws -> AdminFeedbackDetailResponse {
        try await invokeEdgeFunction(
            name: "feedback-admin",
            payload: ["action": "detail", "feedback_id": feedbackId]
        )
    }

    public func fetchSignedMediaUrls(feedbackId: String) async throws -> [AdminSignedMediaItem] {
        let res: AdminSignedMediaResponse = try await invokeEdgeFunction(
            name: "feedback-admin",
            payload: ["action": "signed_media_urls", "feedback_id": feedbackId]
        )
        return res.media
    }

    public func updateFeedback(
        feedbackId: String,
        status: FeedbackStatus? = nil,
        severity: FeedbackSeverity? = nil,
        adminNotes: String? = nil,
        publicReply: String? = nil
    ) async throws -> AdminFeedbackDetailItem {
        var payload: [String: Any] = [
            "action": "update",
            "feedback_id": feedbackId
        ]
        if let status { payload["status"] = status.rawValue }
        if let severity { payload["severity"] = severity.rawValue }
        if let adminNotes { payload["admin_notes"] = adminNotes }
        if let publicReply { payload["public_reply"] = publicReply }

        struct UpdateWrapper: Codable {
            let ok: Bool
            let item: AdminFeedbackDetailItem
        }
        let res: UpdateWrapper = try await invokeEdgeFunction(name: "feedback-admin", payload: payload)
        return res.item
    }

    public func retriageFeedback(feedbackId: String) async throws -> (item: AdminFeedbackDetailItem?, aiEngine: String, error: String?) {
        struct RetriageWrapper: Codable {
            let ok: Bool
            let aiEngine: String
            let model: String?
            let item: AdminFeedbackDetailItem?
            let error: String?

            enum CodingKeys: String, CodingKey {
                case ok
                case aiEngine = "ai_engine"
                case model
                case item
                case error
            }
        }
        let res: RetriageWrapper = try await invokeEdgeFunction(
            name: "feedback-admin",
            payload: ["action": "retriage", "feedback_id": feedbackId]
        )
        return (res.item, res.aiEngine, res.error)
    }

    public func promoteToProposal(
        feedbackId: String,
        title: String,
        description: String,
        module: FeedbackModule,
        status: ProposalStatus = .planned,
        forceCleanManual: Bool = false
    ) async throws -> FeatureProposal {
        struct PromoteWrapper: Codable {
            let ok: Bool
            let proposal: FeatureProposal
        }
        let res: PromoteWrapper = try await invokeEdgeFunction(
            name: "feedback-admin",
            payload: [
                "action": "promote_to_proposal",
                "feedback_id": feedbackId,
                "title": title,
                "description": description,
                "module": module.rawValue,
                "status": status.rawValue,
                "force_clean_manual": forceCleanManual
            ]
        )
        lastProposalsFetch = .distantPast
        await fetchProposals(forceRefresh: true)
        return res.proposal
    }

    public func updateProposalStatus(proposalId: String, status: ProposalStatus) async throws {
        let _: [String: AnyCodableValue] = try await invokeEdgeFunction(
            name: "feedback-admin",
            payload: [
                "action": "manage_proposal",
                "proposal_op": "update",
                "proposal_id": proposalId,
                "status": status.rawValue
            ]
        )
        lastProposalsFetch = .distantPast
        await fetchProposals(forceRefresh: true)
    }

    public func generateAIDigest() async {
        guard isAdmin else { return }
        isGeneratingDigest = true
        defer { isGeneratingDigest = false }

        do {
            let digest: AdminFeedbackDigest = try await invokeEdgeFunction(
                name: "feedback-admin",
                payload: ["action": "ai_digest"]
            )
            adminDigest = digest
            isGeminiConfigured = digest.geminiConfigured
        } catch {
            lastErrorMessage = error.localizedDescription
        }
    }

    public func sweepExpiredMedia() async throws -> (purgedAttachments: Int, removedObjects: Int) {
        struct SweepResp: Codable {
            let ok: Bool
            let purgedAttachments: Int
            let removedObjects: Int
            enum CodingKeys: String, CodingKey {
                case ok
                case purgedAttachments = "purged_attachments"
                case removedObjects = "removed_objects"
            }
        }
        let res: SweepResp = try await invokeEdgeFunction(
            name: "feedback-admin",
            payload: ["action": "sweep_expired_media"]
        )
        return (res.purgedAttachments, res.removedObjects)
    }

    // MARK: - Authenticated Edge Function Transport

    private func invokeEdgeFunction<T: Decodable>(name: String, payload: [String: Any]) async throws -> T {
        guard let sessionObj = try? await SupabaseService.shared.client.auth.session else {
            throw NSError(
                domain: "FeedbackService",
                code: 401,
                userInfo: [NSLocalizedDescriptionKey: "Sign in to DayOne to use Feedback Hub."]
            )
        }

        let endpoint = SupabaseService.shared.supabaseUrl
            .appendingPathComponent("functions")
            .appendingPathComponent("v1")
            .appendingPathComponent(name)

        var req = URLRequest(url: endpoint)
        req.httpMethod = "POST"
        req.setValue("Bearer \(sessionObj.accessToken)", forHTTPHeaderField: "Authorization")
        req.setValue(SupabaseService.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = try JSONSerialization.data(withJSONObject: payload, options: [])

        let (data, response) = try await session.data(for: req)
        guard let http = response as? HTTPURLResponse else {
            throw NSError(domain: "FeedbackService", code: -1, userInfo: [NSLocalizedDescriptionKey: "Invalid server response."])
        }

        if !(200...299).contains(http.statusCode) {
            if let errObj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let msg = errObj["error"] as? String {
                throw NSError(domain: "FeedbackService", code: http.statusCode, userInfo: [NSLocalizedDescriptionKey: msg])
            }
            let raw = String(data: data, encoding: .utf8) ?? "HTTP \(http.statusCode)"
            throw NSError(domain: "FeedbackService", code: http.statusCode, userInfo: [NSLocalizedDescriptionKey: raw])
        }

        return try JSONDecoder().decode(T.self, from: data)
    }
}
