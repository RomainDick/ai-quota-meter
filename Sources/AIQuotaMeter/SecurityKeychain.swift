import Foundation

enum SecurityKeychain {
    private static let tool = "/usr/bin/security"
    private static let stdinLimit = 4000

    static func read(service: String) -> (account: String, secret: Data)? {
        guard let attributes = run(["find-generic-password", "-s", service]),
              let account = accountName(in: attributes),
              let secret = run(["find-generic-password", "-s", service, "-w"]) else { return nil }
        return (account, secret)
    }

    @discardableResult
    static func write(_ secret: Data, service: String, account: String) -> Bool {
        let hex = secret.map { String(format: "%02x", $0) }.joined()
        let line = "add-generic-password -U -a \"\(account)\" -s \"\(service)\" -X \(hex)\n"
        if line.utf8.count < stdinLimit && !account.contains("\"") && !service.contains("\"") {
            return run(["-i"], input: Data(line.utf8)) != nil
        }
        return run(["add-generic-password", "-U", "-a", account, "-s", service, "-X", hex]) != nil
    }

    static func delete(service: String) {
        run(["delete-generic-password", "-s", service])
    }

    private static func accountName(in attributes: Data) -> String? {
        let text = String(decoding: attributes, as: UTF8.self)
        let marker = "\"acct\"<blob>=\""
        guard let start = text.range(of: marker)?.upperBound,
              let end = text[start...].firstIndex(of: "\"") else { return nil }
        let account = String(text[start..<end])
        return account.isEmpty ? nil : account
    }

    @discardableResult
    private static func run(_ arguments: [String], input: Data? = nil) -> Data? {
        let process = Process()
        let output = Pipe()
        let stdin = Pipe()
        process.executableURL = URL(fileURLWithPath: tool)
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
