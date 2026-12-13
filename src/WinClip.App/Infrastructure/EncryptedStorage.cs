using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinClip.Core;

namespace WinClip.Infrastructure;

/// <summary>
/// DPAPI-backed history storage (current-user scope). Entries are serialised
/// to JSON — <em>without</em> source-app names, which are not persisted —
/// encrypted with <see cref="ProtectedData"/>, and written atomically.
///
/// DPAPI ties the ciphertext to this Windows user account on this machine:
/// the file is useless if copied elsewhere, and no key material is managed
/// by the app. Any decrypt/parse failure yields an empty history rather than
/// crashing the tray app.
/// </summary>
public sealed class EncryptedStorage : IHistoryStorage
{
    // Domain-separation entropy (not a secret): scopes blobs to WinClip only.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("WinClip.History.v1");

    private readonly string _filePath;

    public EncryptedStorage(string filePath)
    {
        _filePath = filePath;
    }

    public static EncryptedStorage CreateDefault()
        => new(Path.Combine(SettingsStore.DefaultDirectory, "history.dat"));

    private sealed record StoredEntry(string Text, DateTimeOffset CreatedUtc, bool IsPinned);

    public void Save(IReadOnlyList<ClipboardEntry> entries)
    {
        var stored = entries
            .Select(e => new StoredEntry(e.Text, e.CreatedUtc, e.IsPinned))
            .ToArray();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(stored);
        var ciphertext = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = _filePath + ".tmp";
        File.WriteAllBytes(tempPath, ciphertext);
        File.Move(tempPath, _filePath, overwrite: true);
    }

    public IReadOnlyList<ClipboardEntry> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return [];
            }

            var ciphertext = File.ReadAllBytes(_filePath);
            var plaintext = ProtectedData.Unprotect(ciphertext, Entropy, DataProtectionScope.CurrentUser);
            var stored = JsonSerializer.Deserialize<StoredEntry[]>(plaintext) ?? [];
            return stored
                .Select(s => new ClipboardEntry(Guid.NewGuid(), s.Text, s.CreatedUtc, s.IsPinned))
                .ToList();
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void Delete()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
        }
        catch (IOException)
        {
            // Best effort: a locked file will simply be overwritten on next save.
        }
    }
}
