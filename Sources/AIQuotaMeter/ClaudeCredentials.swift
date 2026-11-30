import Foundation

enum ClaudeCredentials {
    private static let service = "Claude Code-credentials"
    private static let securityTool = "/usr/bin/security"
    private static let tokenURL = URL(string: "https://platform.claude.com/v1/oauth/token")!
    private static let clientID = "9d1c250a-e61b-44d9-88ed-5944d1962f5e"
    private static let oauthKey = "claudeAiOauth"
    private static let timeout: TimeInterval = 30
    private static let stdinLimit = 4000

    private struct Stored {
        let account: String
        let object: [String: Any]
        var oauth: [String: Any] { object[oauthKey] as? [String: Any] ?? [:] }
        var accessToken: String? { oauth["accessToken"] as? String }
        var refreshToken: String? { oauth["refreshToken"] as? String }

        func isValid(at now: Date) -> Bool {
            guard accessToken != nil else { return false }
            guard let expires = (oauth["expiresAt"] as? NSNumber)?.doubleValue else { return true }
            return Date(timeIntervalSince1970: expires / 1000) > now
        }
    }

    static func problem(now: Date) -> String? {
        guard let stored = read() else {
            return "Aucune connexion Claude Code trouvée dans le trousseau : lance claude une fois dans un terminal pour te connecter."
        }
        if stored.isValid(at: now) { return nil }
        if let expires = (stored.oauth["refreshTokenExpiresAt"] as? NSNumber)?.doubleValue,
           Date(timeIntervalSince1970: expires / 1000) <= now {
            return "Connexion Claude Code expirée : lance claude dans un terminal puis /login."
        }
        return "Connexion Claude Code non renouvelée : réessaie plus tard ou lance claude dans un terminal."
    }

    static func accessToken(now: Date, forceRenew: Bool = false) async -> String? {
        guard let stored = read() else { return nil }
        if stored.isValid(at: now) && !forceRenew { return stored.accessToken }
        return await renew(stored, now: now)
    }

    private static func renew(_ stored: Stored, now: Date) async -> String? {
        guard let refreshToken = stored.refreshToken else { return nil }
        var body: [String: Any] = ["grant_type": "refresh_token", "refresh_token": refreshToken, "client_id": clientID]
        if let scopes = stored.oauth["scopes"] as? [String], !scopes.isEmpty { body["scope"] = scopes.joined(separator: " ") }
        var request = URLRequest(url: tokenURL, timeoutInterval: timeout)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue(Updater.userAgent, forHTTPHeaderField: "User-Agent")
        request.httpBody = try? JSONSerialization.data(withJSONObject: body)
        guard let (data, response) = try? await URLSession.shared.data(for: request),
              (response as? HTTPURLResponse)?.statusCode == 200,
              let reply = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let accessToken = reply["access_token"] as? String,
              let expiresIn = (reply["expires_in"] as? NSNumber)?.doubleValue else { return nil }

        guard let current = read(), current.refreshToken == refreshToken else {
            return read().flatMap { $0.isValid(at: now) ? $0.accessToken : nil }
        }
        var oauth = current.oauth
        oauth["accessToken"] = accessToken
        oauth["refreshToken"] = reply["refresh_token"] as? String ?? refreshToken
        oauth["expiresAt"] = Int64((now.timeIntervalSince1970 + expiresIn) * 1000)
        if let refreshExpiresIn = (reply["refresh_token_expires_in"] as? NSNumber)?.doubleValue {
            let renewed = Int64((now.timeIntervalSince1970 + refreshExpiresIn) * 1000)
            let previous = (oauth["refreshTokenExpiresAt"] as? NSNumber)?.int64Value
            oauth["refreshTokenExpiresAt"] = previous.map { min($0, renewed) } ?? renewed
        }
        var object = current.object
        object[oauthKey] = oauth
        return write(object, account: current.account) ? accessToken : nil
    }

    private static func read() -> Stored? {
        guard let attributes = run(["find-generic-password", "-s", service]),
              let account = accountName(in: attributes),
              let secret = run(["find-generic-password", "-s", service, "-w"]),
              let object = (try? JSONSerialization.jsonObject(with: secret)) as? [String: Any] else { return nil }
        return Stored(account: account, object: object)
    }

    private static func accountName(in attributes: Data) -> String? {
        let text = String(decoding: attributes, as: UTF8.self)
        let marker = "\"acct\"<blob>=\""
        guard let start = text.range(of: marker)?.upperBound,
              let end = text[start...].firstIndex(of: "\"") else { return nil }
        let account = String(text[start..<end])
        return account.isEmpty ? nil : account
    }

    private static func write(_ object: [String: Any], account: String) -> Bool {
        guard let data = try? JSONSerialization.data(withJSONObject: object) else { return false }
        let hex = data.map { String(format: "%02x", $0) }.joined()
        let arguments = ["add-generic-password", "-U", "-a", account, "-s", service, "-X", hex]
        let line = "add-generic-password -U -a \"\(account)\" -s \"\(service)\" -X \(hex)\n"
        if line.utf8.count < stdinLimit && !account.contains("\"") {
            return run(["-i"], input: Data(line.utf8)) != nil
        }
        return run(arguments) != nil
    }

    @discardableResult
    private static func run(_ arguments: [String], input: Data? = nil) -> Data? {
        let process = Process()
        let output = Pipe()
        let stdin = Pipe()
        process.executableURL = URL(fileURLWithPath: securityTool)
        process.arguments = arguments
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        if input != nil { process.standardInput = stdin }
        do {
            try process.run()
        } catch {
            return nil
        }
        if let input {
            stdin.fileHandleForWriting.write(input)
            try? stdin.fileHandleForWriting.close()
        }
        let data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return process.terminationStatus == 0 ? data : nil
    }
}
