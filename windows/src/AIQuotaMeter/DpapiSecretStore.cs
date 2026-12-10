using System.Security.Cryptography;
using System.Text;
using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal sealed class DpapiSecretStore(string path) : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AIQuotaMeter.claude-session");

    public byte[]? Read()
    {
        try
        {
            return ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    public void Write(byte[] secret)
    {
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, ProtectedData.Protect(secret, Entropy, DataProtectionScope.CurrentUser));
        File.Move(temporary, path, true);
    }

    public void Delete() => File.Delete(path);
}
