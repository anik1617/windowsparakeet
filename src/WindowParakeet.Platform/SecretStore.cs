using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WindowParakeet.Core.Ai;

namespace WindowParakeet.Platform;

/// <summary>Keeps API keys encrypted with the user's Windows account. Copying the file to another PC is useless.</summary>
public sealed class SecretStore(string path) : ISecretStore
{
    private readonly Lock _lock = new();

    public string? Get(string name)
    {
        lock (_lock)
        {
            if (!Load().TryGetValue(name, out var encrypted)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null, DataProtectionScope.CurrentUser)); }
            catch (CryptographicException) { return null; } // another Windows account, so it must be entered again
        }
    }

    public void Set(string name, string? value)
    {
        lock (_lock)
        {
            var all = Load();
            if (string.IsNullOrWhiteSpace(value)) all.Remove(name);
            else all[name] = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(all));
        }
    }

    private Dictionary<string, string> Load()
    {
        if (!File.Exists(path)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? []; }
        catch (JsonException) { return []; }
    }
}
