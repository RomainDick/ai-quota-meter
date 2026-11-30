import Foundation

struct AccountQuota {
    let fiveHour: QuotaWindow?
    let weekly: QuotaWindow?
    let fetchedAt: Date
}

final class ClaudeAccountQuota {
    static let enabledKey = "claude.accountQuota"
    private static let endpoint = URL(string: "https://api.anthropic.com/api/oauth/usage")!
    private static let keychainService = "Claude Code-credentials"
    private static let securityTool = "/usr/bin/security"
    private static let betaHeader = "oauth-2025-04-20"
    private static let pollInterval: TimeInterval = 5 * 60
    private static let minimumInterval: TimeInterval = 30
    private static let timeout: TimeInterval = 20

    static var isEnabled: Bool {
        UserDefaults.standard.object(forKey: enabledKey) as? Bool ?? true
    }

    private(set) var latest: AccountQuota?
    private var lastAttempt: Date?

    func refreshIfDue(now: Date, force: Bool) async {
        guard Self.isEnabled else {
            latest = nil
            return
        }
        let interval = force ? Self.minimumInterval : Self.pollInterval
        if let lastAttempt, now.timeIntervalSince(lastAttempt) < interval { return }
        lastAttempt = now
        guard let token = Self.accessToken(now: now) else { return }
        if let quota = await Self.fetch(token: token, now: now) { latest = quota }
    }

    private static func accessToken(now: Date) -> String? {
        let process = Process()
        let output = Pipe()
        process.executableURL = URL(fileURLWithPath: securityTool)
        process.arguments = ["find-generic-password", "-s", keychainService, "-w"]
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return nil
        }
        let data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0,
              let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let oauth = object["claudeAiOauth"] as? [String: Any],
              let token = oauth["accessToken"] as? String else { return nil }
        if let expires = (oauth["expiresAt"] as? NSNumber)?.doubleValue,
           Date(timeIntervalSince1970: expires / 1000) <= now { return nil }
        return token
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
