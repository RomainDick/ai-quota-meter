import Foundation

struct AccountQuota {
    let fiveHour: QuotaWindow?
    let weekly: QuotaWindow?
    let fetchedAt: Date
}

final class ClaudeAccountQuota {
    static let enabledKey = "claude.accountQuota"
    private static let endpoint = URL(string: "https://api.anthropic.com/api/oauth/usage")!
    private static let betaHeader = "oauth-2025-04-20"
    private static let pollInterval: TimeInterval = 5 * 60
    private static let minimumInterval: TimeInterval = 30
    private static let timeout: TimeInterval = 20

    static var isEnabled: Bool {
        UserDefaults.standard.object(forKey: enabledKey) as? Bool ?? true
    }

    private(set) var latest: AccountQuota?
    private(set) var problem: String?
    private(set) var loginNeed: ClaudeLoginNeed?
    private var lastAttempt: Date?

    func refreshIfDue(now: Date, force: Bool, forceRenew: Bool = false) async {
        guard Self.isEnabled else {
            latest = nil
            loginNeed = nil
            return
        }
        let interval = force ? Self.minimumInterval : Self.pollInterval
        if let lastAttempt, now.timeIntervalSince(lastAttempt) < interval { return }
        lastAttempt = now
        switch await ClaudeCredentials.accessToken(now: now, forceRenew: forceRenew) {
        case .failure(let failure):
            problem = failure.message
            loginNeed = failure.loginNeed
        case .success(let token):
            loginNeed = nil
            if let quota = await Self.fetch(token: token, now: now) {
                latest = quota
                problem = nil
            } else {
                problem = "Anthropic n'a pas renvoyé de quota pour ce compte."
            }
        }
    }

    func reset() {
        lastAttempt = nil
        latest = nil
    }

    private static func fetch(token: String, now: Date) async -> AccountQuota? {
        var request = URLRequest(url: endpoint, timeoutInterval: timeout)
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue(betaHeader, forHTTPHeaderField: "anthropic-beta")
        request.setValue(Updater.userAgent, forHTTPHeaderField: "User-Agent")
        guard let (data, response) = try? await URLSession.shared.data(for: request),
              (response as? HTTPURLResponse)?.statusCode == 200,
              let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] else { return nil }
        let quota = AccountQuota(fiveHour: window(object["five_hour"]), weekly: window(object["seven_day"]), fetchedAt: now)
        return quota.fiveHour == nil && quota.weekly == nil ? nil : quota
    }

    private static func window(_ raw: Any?) -> QuotaWindow? {
        guard let dict = raw as? [String: Any],
              let percent = (dict["utilization"] as? NSNumber)?.doubleValue,
              let reset = (dict["resets_at"] as? String).flatMap(Dates.parse) else { return nil }
        return QuotaWindow(usedPercent: percent, resetsAt: reset)
    }
}
