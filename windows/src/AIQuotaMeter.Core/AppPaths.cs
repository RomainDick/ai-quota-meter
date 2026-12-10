namespace AIQuotaMeter.Core;

public sealed record AppPaths(string DataDir, string ClaudeDir, string CodexDir)
{
    public string HistoryFile => Path.Combine(DataDir, "history.json");
    public string PreferencesFile => Path.Combine(DataDir, "preferences.json");
    public string ClaudeSessionFile => Path.Combine(DataDir, "claude-session.bin");
    public string ClaudeProjectsDir => Path.Combine(ClaudeDir, "projects");
    public string ClaudeCodeCredentialsFile => Path.Combine(ClaudeDir, ".credentials.json");
    public string CodexSessionsDir => Path.Combine(CodexDir, "sessions");

    public static AppPaths Default()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new AppPaths(
            Path.Combine(local, "AIQuotaMeter"),
            Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } claude ? claude : Path.Combine(home, ".claude"),
            Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } codex ? codex : Path.Combine(home, ".codex"));
    }
}
