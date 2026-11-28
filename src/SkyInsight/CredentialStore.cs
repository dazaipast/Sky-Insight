using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Collections.Generic;

namespace SkyInsight;

public record Credential(string Key, string Folder);
public sealed class CredentialStore
{
    private readonly string path;
    public CredentialStore(string? storagePath = null) => path = storagePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkyInsight", "credentials.dat");
    public Dictionary<string, Credential> Read()
    {
        if (!File.Exists(path)) return new();
        var clear = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<Dictionary<string, Credential>>(clear) ?? new(); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }
    public void Write(Dictionary<string, Credential> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var clear = JsonSerializer.SerializeToUtf8Bytes(items);
        try
        {
            var encrypted = ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path + ".tmp", encrypted);
            File.Move(path + ".tmp", path, true);
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }
}
