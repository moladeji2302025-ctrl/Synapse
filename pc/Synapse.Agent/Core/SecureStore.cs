using System.Security.Cryptography;
using System.Text;

namespace Synapse.Agent.Core;

/// <summary>
/// Small secrets (the session tokens) encrypted with Windows DPAPI for the current user, so
/// another Windows account on the same PC cannot read them.
/// </summary>
public sealed class SecureStore
{
    private readonly string _dir;
    private static readonly byte[] Entropy = "synapse-agent"u8.ToArray();

    public SecureStore(string dataDir)
    {
        _dir = Path.Combine(dataDir, "secure");
        Directory.CreateDirectory(_dir);
    }

    public string? Get(string key)
    {
        var path = Path.Combine(_dir, key);
        if (!File.Exists(path)) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public void Put(string key, string? value)
    {
        var path = Path.Combine(_dir, key);
        if (value is null)
        {
            File.Delete(path);
            return;
        }
        File.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser));
    }
}
