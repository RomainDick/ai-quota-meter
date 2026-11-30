import AppKit
import CryptoKit
import Foundation
import Network

struct ClaudeSession: Codable {
    var accessToken: String
    var refreshToken: String
    var expiresAt: Date
    var refreshExpiresAt: Date?
}

enum ClaudeLoginError: LocalizedError {
    case listener
    case timeout
    case cancelled
    case denied(String)
    case exchange(Int?)

    var errorDescription: String? {
        switch self {
        case .listener: return "Impossible d'ouvrir le port local qui reçoit la réponse de Claude."
        case .timeout: return "Connexion abandonnée : aucune réponse du navigateur en 5 minutes."
        case .cancelled: return "Connexion annulée."
        case .denied(let reason): return "Claude a refusé la connexion (\(reason))."
        case .exchange(let status): return "Claude n'a pas délivré de jeton (\(status.map(String.init) ?? "réseau"))."
        }
    }
}

enum ClaudeOAuth {
    enum Renewal {
        case renewed(ClaudeSession)
        case rejected
        case failed
    }

    private static let authorizeURL = URL(string: "https://claude.com/cai/oauth/authorize")!
    private static let tokenURL = URL(string: "https://platform.claude.com/v1/oauth/token")!
    private static let clientID = "9d1c250a-e61b-44d9-88ed-5944d1962f5e"
    private static let scopes = ["user:profile"]
    private static let callbackPath = "/callback"
    private static let timeout: TimeInterval = 30
    private static let loginTimeout: TimeInterval = 300

    static func login() async throws -> ClaudeSession {
        let verifier = randomToken()
        let state = randomToken()
        let challenge = base64URL(Data(SHA256.hash(data: Data(verifier.utf8))))
        let server = CallbackServer(path: callbackPath, state: state, timeout: loginTimeout)
        return try await withTaskCancellationHandler {
            let port = try await server.start()
            let redirect = "http://localhost:\(port)\(callbackPath)"
            var components = URLComponents(url: authorizeURL, resolvingAgainstBaseURL: false)!
            components.queryItems = [
                URLQueryItem(name: "code", value: "true"),
                URLQueryItem(name: "client_id", value: clientID),
                URLQueryItem(name: "response_type", value: "code"),
                URLQueryItem(name: "redirect_uri", value: redirect),
                URLQueryItem(name: "scope", value: scopes.joined(separator: " ")),
                URLQueryItem(name: "code_challenge", value: challenge),
                URLQueryItem(name: "code_challenge_method", value: "S256"),
                URLQueryItem(name: "state", value: state),
            ]
            let url = components.url!
            await MainActor.run { _ = NSWorkspace.shared.open(url) }
            let code = try await server.code()
            return try await exchange([
                "grant_type": "authorization_code",
                "code": code,
                "redirect_uri": redirect,
                "client_id": clientID,
                "code_verifier": verifier,
                "state": state,
            ], previous: nil)
        } onCancel: {
            server.cancel()
        }
    }

    static func renew(_ session: ClaudeSession) async -> Renewal {
        do {
            return .renewed(try await exchange([
                "grant_type": "refresh_token",
                "refresh_token": session.refreshToken,
                "client_id": clientID,
                "scope": scopes.joined(separator: " "),
            ], previous: session))
        } catch ClaudeLoginError.exchange(let status?) where status == 400 || status == 401 {
            return .rejected
        } catch {
            return .failed
        }
    }

    private static func exchange(_ body: [String: String], previous: ClaudeSession?) async throws -> ClaudeSession {
        var request = URLRequest(url: tokenURL, timeoutInterval: timeout)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue(Updater.userAgent, forHTTPHeaderField: "User-Agent")
        request.httpBody = try JSONSerialization.data(withJSONObject: body)
        guard let (data, response) = try? await URLSession.shared.data(for: request) else {
            throw ClaudeLoginError.exchange(nil)
        }
        let status = (response as? HTTPURLResponse)?.statusCode
        guard status == 200,
              let reply = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let accessToken = reply["access_token"] as? String,
              let expiresIn = (reply["expires_in"] as? NSNumber)?.doubleValue,
              let refreshToken = reply["refresh_token"] as? String ?? previous?.refreshToken else {
            throw ClaudeLoginError.exchange(status)
        }
        let now = Date()
        let refreshExpiresAt = (reply["refresh_token_expires_in"] as? NSNumber).map { now.addingTimeInterval($0.doubleValue) }
        return ClaudeSession(
            accessToken: accessToken,
            refreshToken: refreshToken,
            expiresAt: now.addingTimeInterval(expiresIn),
            refreshExpiresAt: [previous?.refreshExpiresAt, refreshExpiresAt].compactMap { $0 }.min()
        )
    }

    private static func randomToken() -> String {
        var bytes = [UInt8](repeating: 0, count: 32)
        _ = SecRandomCopyBytes(kSecRandomDefault, bytes.count, &bytes)
        return base64URL(Data(bytes))
    }

    private static func base64URL(_ data: Data) -> String {
        data.base64EncodedString()
            .replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_")
            .replacingOccurrences(of: "=", with: "")
    }
}

private final class CallbackServer: @unchecked Sendable {
    private let path: String
    private let state: String
    private let timeout: TimeInterval
    private let queue = DispatchQueue(label: "AIQuotaMeter.claude-login")
    private var listener: NWListener?
    private var portWaiter: CheckedContinuation<UInt16, Error>?
    private var codeWaiter: CheckedContinuation<String, Error>?
    private var outcome: Result<String, Error>?

    init(path: String, state: String, timeout: TimeInterval) {
        self.path = path
        self.state = state
        self.timeout = timeout
    }

    func start() async throws -> UInt16 {
        try await withCheckedThrowingContinuation { continuation in
            queue.async {
                let parameters = NWParameters.tcp
                parameters.requiredInterfaceType = .loopback
                guard let listener = try? NWListener(using: parameters, on: .any) else {
                    continuation.resume(throwing: ClaudeLoginError.listener)
                    return
                }
                self.listener = listener
                self.portWaiter = continuation
                listener.stateUpdateHandler = { [weak self] state in self?.listenerChanged(state) }
                listener.newConnectionHandler = { [weak self] connection in self?.accept(connection) }
                listener.start(queue: self.queue)
                self.queue.asyncAfter(deadline: .now() + self.timeout) { self.finish(.failure(ClaudeLoginError.timeout)) }
            }
        }
    }

    func code() async throws -> String {
        try await withCheckedThrowingContinuation { continuation in
            queue.async {
                if let outcome = self.outcome {
                    continuation.resume(with: outcome)
                } else {
                    self.codeWaiter = continuation
                }
            }
        }
    }

    func cancel() {
        queue.async { self.finish(.failure(ClaudeLoginError.cancelled)) }
    }

    private func listenerChanged(_ state: NWListener.State) {
        switch state {
        case .ready:
            if let port = listener?.port?.rawValue {
                portWaiter?.resume(returning: port)
                portWaiter = nil
            }
        case .failed, .cancelled:
            portWaiter?.resume(throwing: ClaudeLoginError.listener)
            portWaiter = nil
        default:
            break
        }
    }

    private func accept(_ connection: NWConnection) {
        connection.start(queue: queue)
        connection.receive(minimumIncompleteLength: 1, maximumLength: 16_384) { [weak self] data, _, _, _ in
            guard let self else { return connection.cancel() }
            let requestLine = data.flatMap { String(data: $0, encoding: .utf8) }?
                .components(separatedBy: "\r\n").first?
                .split(separator: " ")
            guard let target = requestLine.flatMap({ $0.count >= 2 ? String($0[1]) : nil }),
                  let components = URLComponents(string: target),
                  components.path == self.path else {
                return self.respond(connection, status: "404 Not Found", title: "Page introuvable", message: "")
            }
            let items = components.queryItems ?? []
            let value = { (name: String) in items.first { $0.name == name }?.value }
            guard value("state") == self.state else {
                return self.respond(connection, status: "400 Bad Request", title: "Réponse inattendue", message: "Relance la connexion depuis AI Quota Meter.")
            }
            if let code = value("code") {
                self.respond(connection, status: "200 OK", title: "AI Quota Meter est connecté à Claude", message: "Tu peux fermer cet onglet.")
                self.finish(.success(code))
            } else {
                let reason = value("error_description") ?? value("error") ?? "sans code"
                self.respond(connection, status: "200 OK", title: "Connexion refusée", message: reason)
                self.finish(.failure(ClaudeLoginError.denied(reason)))
            }
        }
    }

    private func respond(_ connection: NWConnection, status: String, title: String, message: String) {
        let body = """
        <!doctype html><html lang="fr"><head><meta charset="utf-8"><title>AI Quota Meter</title></head>
        <body style="font-family:-apple-system,sans-serif;text-align:center;margin-top:20vh">
        <h2>\(escape(title))</h2><p>\(escape(message))</p></body></html>
        """
        let bytes = Data(body.utf8)
        let head = "HTTP/1.1 \(status)\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: \(bytes.count)\r\nConnection: close\r\n\r\n"
        connection.send(content: Data(head.utf8) + bytes, completion: .contentProcessed { _ in connection.cancel() })
    }

    private func escape(_ text: String) -> String {
        text.replacingOccurrences(of: "&", with: "&amp;")
            .replacingOccurrences(of: "<", with: "&lt;")
            .replacingOccurrences(of: ">", with: "&gt;")
    }

    private func finish(_ result: Result<String, Error>) {
        guard outcome == nil else { return }
        outcome = result
        if case .failure(let error) = result {
            portWaiter?.resume(throwing: error)
            portWaiter = nil
        }
        codeWaiter?.resume(with: result)
        codeWaiter = nil
        queue.asyncAfter(deadline: .now() + 1) { self.listener?.cancel() }
    }
}
