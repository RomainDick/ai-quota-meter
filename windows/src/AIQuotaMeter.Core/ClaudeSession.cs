using System.Text.Json;

namespace AIQuotaMeter.Core;

public sealed record ClaudeSession(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, DateTimeOffset? RefreshExpiresAt)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    public static ClaudeSession? Deserialize(byte[] data)
    {
        try
        {
            return JsonSerializer.Deserialize<ClaudeSession>(data, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public interface ISecretStore
{
    byte[]? Read();

    void Write(byte[] secret);

    void Delete();
}

public enum ClaudeLoginFailure
{
    Listener,
    Timeout,
    Cancelled,
    Denied,
    Exchange,
}

public sealed class ClaudeLoginException(ClaudeLoginFailure failure, string? reason = null, int? status = null) : Exception(Describe(failure, reason, status))
{
    public ClaudeLoginFailure Failure { get; } = failure;
    public int? Status { get; } = status;

    private static string Describe(ClaudeLoginFailure failure, string? reason, int? status) => failure switch
    {
        ClaudeLoginFailure.Listener => "Impossible d'ouvrir le port local qui reçoit la réponse de Claude.",
        ClaudeLoginFailure.Timeout => "Connexion abandonnée : aucune réponse du navigateur en 5 minutes.",
        ClaudeLoginFailure.Cancelled => "Connexion annulée.",
        ClaudeLoginFailure.Denied => $"Claude a refusé la connexion ({reason}).",
        _ => $"Claude n'a pas délivré de jeton ({status?.ToString() ?? "réseau"}).",
    };
}
