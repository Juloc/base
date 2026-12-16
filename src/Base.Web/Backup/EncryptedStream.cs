using System.Security.Cryptography;
using Base.Accounts;

namespace Base.Web.Backup;

/// <summary>
/// An encrypted file of any size, written and read record by record: exactly the content coding aes128gcm of RFC 8188 (<see cref="Rfc8188"/>, the one implementation in the base, shared with Web Push). The master key (32 bytes) is the input keying material;
/// every file has its own random 16-byte salt, so its own key and nonce; the record size is 65536 bytes; the key id of the header is empty (idlen 0): the app knows which master key belongs to which file by its name or its own key file.
/// Faults are <see cref="BackupException"/> with <c>backup_corrupt</c> (a bad tag, a record changed, swapped, repeated, data after the last record, a wrong key), <c>backup_truncated</c> (the last record is missing) or <c>backup_format</c> (a record size this reader refuses).
/// </summary>
public static class EncryptedStream
{
    public const int RecordSize = 64 * 1024;

    public static Task EncryptAsync(Stream plain, Stream output, ReadOnlyMemory<byte> masterKey, CancellationToken ct) =>
        EncryptAsync(plain, output, masterKey, RandomNumberGenerator.GetBytes(Rfc8188.SaltSize), 0, ct);

    /// <summary>The seam for tests: a given salt, and the number of the first record.</summary>
    internal static Task EncryptAsync(Stream plain, Stream output, ReadOnlyMemory<byte> masterKey, byte[] salt, uint firstRecord, CancellationToken ct)
    {
        CheckKey(masterKey);
        return Rfc8188.EncryptAsync(plain, output, masterKey, salt, RecordSize, ReadOnlyMemory<byte>.Empty, ct, 0, firstRecord);
    }

    public static async Task DecryptAsync(Stream encrypted, Stream plain, ReadOnlyMemory<byte> masterKey, CancellationToken ct)
    {
        CheckKey(masterKey);
        try { await Rfc8188.DecryptAsync(encrypted, plain, masterKey, RecordSize, ct); }
        catch (Rfc8188Exception e)
        {
            throw new BackupException(e.Kind switch { Rfc8188Exception.Truncated => BackupException.Truncated, Rfc8188Exception.Format => BackupException.Format, _ => BackupException.Corrupt }, e.Message);
        }
    }

    private static void CheckKey(ReadOnlyMemory<byte> masterKey)
    {
        if (masterKey.Length != 32) throw new ArgumentException("The master key is 32 bytes.", nameof(masterKey));
    }
}
