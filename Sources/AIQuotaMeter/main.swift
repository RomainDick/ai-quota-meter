import Foundation

switch CommandLine.arguments.dropFirst().first {
case "--statusline":
    CLI.runStatusLine()
case "--install-hook":
    CLI.installHook()
case "--uninstall-hook":
    CLI.uninstallHook()
case "--claude-quota":
    CLI.claudeQuota()
case "--claude-login":
    CLI.claudeLogin()
case "--claude-logout":
    CLI.claudeLogout()
case "--update":
    CLI.update()
default:
    AIQuotaMeterApp.main()
}
