using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using GhPrMonitor.Models;

namespace GhPrMonitor.Services;

public sealed class SettingsService
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GhPrMonitor");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");
    private static readonly string EntropyPath = Path.Combine(SettingsDir, "entropy.bin");
    private const int EntropySizeBytes = 32;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(SettingsDir);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsPath, json);
    }

    public string EncryptToken(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return "";
        var bytes = Encoding.UTF8.GetBytes(plaintext);
        var entropy = GetOrCreateEntropy();
        var enc = ProtectedData.Protect(bytes, entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(enc);
    }

    public string DecryptToken(string base64)
    {
        if (string.IsNullOrEmpty(base64)) return "";
        byte[] enc;
        try { enc = Convert.FromBase64String(base64); }
        catch { return ""; }

        var entropy = TryReadEntropy();
        if (entropy is not null)
        {
            try
            {
                var bytes = ProtectedData.Unprotect(enc, entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch { /* fall through to legacy null-entropy blobs */ }
        }

        try
        {
            var bytes = ProtectedData.Unprotect(enc, optionalEntropy: null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return "";
        }
    }

    private static byte[] GetOrCreateEntropy()
    {
        var existing = TryReadEntropy();
        if (existing is not null) return existing;

        Directory.CreateDirectory(SettingsDir);
        var entropy = RandomNumberGenerator.GetBytes(EntropySizeBytes);
        File.WriteAllBytes(EntropyPath, entropy);
        TryLockDownAcl(EntropyPath);
        return entropy;
    }

    private static byte[]? TryReadEntropy()
    {
        try
        {
            if (!File.Exists(EntropyPath)) return null;
            var bytes = File.ReadAllBytes(EntropyPath);
            return bytes.Length >= 16 ? bytes : null;
        }
        catch
        {
            return null;
        }
    }

    private static void TryLockDownAcl(string path)
    {
        try
        {
            var user = WindowsIdentity.GetCurrent().User;
            if (user is null) return;
            var fi = new FileInfo(path);
            var sec = new FileSecurity();
            sec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            sec.AddAccessRule(new FileSystemAccessRule(
                user, FileSystemRights.FullControl, AccessControlType.Allow));
            fi.SetAccessControl(sec);
        }
        catch { /* best effort */ }
    }
}
