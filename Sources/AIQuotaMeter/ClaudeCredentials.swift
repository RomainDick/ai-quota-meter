import Foundation

enum ClaudeLoginNeed: Equatable {
    case connect
    case reconnect
}

enum ClaudeCredentialProblem: Error {
    case notLoggedIn
    case loginExpired
    case renewalFailed

    var message: String {
        switch self {
        case .notLoggedIn: return "Connecte-toi à Claude pour afficher le quota."
        case .loginExpired: return "Connexion Claude expirée : reconnecte-toi."
        case .renewalFailed: return "Connexion Claude non renouvelée : nouvel essai dans quelques minutes."
        }
    }

    var loginNeed: ClaudeLoginNeed? {
        switch self {
        case .notLoggedIn: return .connect
        case .loginExpired: return .reconnect
        case .renewalFailed: return nil
        }
    }
}

enum ClaudeCredentials {
    static let expiredKey = "claude.login.expired"
    private static let service = "AI Quota Meter-claude"
    private static let claudeCodeService = "Claude Code-credentials"
    private static let renewalMargin: TimeInterval = 60

    static var isLoggedIn: Bool { session() != nil }

    static func save(_ session: ClaudeSession) {
        guard let data = try? JSONEncoder().encode(session) else { return }
        SecurityKeychain.write(data, service: service, account: NSUserName())
        UserDefaults.standard.removeObject(forKey: expiredKey)
    }

    static func logout() {
        SecurityKeychain.delete(service: service)
        UserDefaults.standard.removeObject(forKey: expiredKey)
    }

    static func accessToken(now: Date, forceRenew: Bool = false) async -> Result<String, ClaudeCredentialProblem> {
        guard let stored = session() else {
            if let token = claudeCodeToken(now: now) { return .success(token) }
            return .failure(UserDefaults.standard.bool(forKey: expiredKey) ? .loginExpired : .notLoggedIn)
        }
        if stored.expiresAt > now.addingTimeInterval(renewalMargin) && !forceRenew {
            return .success(stored.accessToken)
        }
        switch await ClaudeOAuth.renew(stored) {
        case .renewed(let renewed):
            save(renewed)
            return .success(renewed.accessToken)
        case .rejected:
            if let current = session(), current.refreshToken != stored.refreshToken {
                return .success(current.accessToken)
            }
            SecurityKeychain.delete(service: service)
            UserDefaults.standard.set(true, forKey: expiredKey)
            return claudeCodeToken(now: now).map { .success($0) } ?? .failure(.loginExpired)
        case .failed:
            return stored.expiresAt > now ? .success(stored.accessToken) : .failure(.renewalFailed)
        }
    }

    private static func session() -> ClaudeSession? {
        guard let stored = SecurityKeychain.read(service: service) else { return nil }
        return try? JSONDecoder().decode(ClaudeSession.self, from: stored.secret)
    }

    private static func claudeCodeToken(now: Date) -> String? {
        guard let stored = SecurityKeychain.read(service: claudeCodeService),
              let object = (try? JSONSerialization.jsonObject(with: stored.secret)) as? [String: Any],
              let oauth = object["claudeAiOauth"] as? [String: Any],
              let token = oauth["accessToken"] as? String,
              let expires = (oauth["expiresAt"] as? NSNumber)?.doubleValue,
              Date(timeIntervalSince1970: expires / 1000) > now.addingTimeInterval(renewalMargin) else { return nil }
        return token
    }
}
