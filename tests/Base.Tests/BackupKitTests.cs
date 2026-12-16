using System.Security.Cryptography;
using System.Text;
using Base.Web.Backup;

namespace Base.Tests;

/// <summary>The shared parts of an encrypted backup (decision 792): recovery key, encrypted file, target, retention.</summary>
public class BackupKitTests
{
    private static readonly KeyWrapFormat JulOs = new("JULOS-KEY-WRAP 1", "julos-key-wrap-v1");
    private static readonly byte[] Master = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();

    // ---- recovery key ----

    [Fact]
    public void The_recovery_key_is_52_characters_in_groups_of_four_and_reads_back_with_slips_of_spacing()
    {
        var key = RecoveryKey.New();
        var text = RecoveryKey.Format(key);
        Assert.Matches(@"^[A-Z2-7]{4}(-[A-Z2-7]{4}){12}$", text);
        Assert.Equal(key, RecoveryKey.Parse(text));
        Assert.Equal(key, RecoveryKey.Parse("  " + text.ToLowerInvariant().Replace('-', ' ') + "\n"));
        Assert.Null(RecoveryKey.Parse(text[..^5]));
        Assert.Null(RecoveryKey.Parse("not a key"));
        Assert.Null(RecoveryKey.Parse(null));
    }

    [Fact]
    public void The_wrapped_key_opens_with_its_recovery_key_only_and_survives_the_file_form()
    {
        var secret = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var recovery = RecoveryKey.New();
        var wrapped = RecoveryKey.Wrap(secret, recovery, JulOs);
        Assert.NotEqual(wrapped, RecoveryKey.Wrap(secret, recovery, JulOs));
        Assert.Equal(secret, RecoveryKey.Unwrap(wrapped, recovery, JulOs));
        Assert.Null(RecoveryKey.Unwrap(wrapped, RecoveryKey.New(), JulOs));
        var flipped = (byte[])wrapped.Clone();
        flipped[^1] ^= 1;
        Assert.Null(RecoveryKey.Unwrap(flipped, recovery, JulOs));
        Assert.Equal(wrapped, RecoveryKey.FromFile(RecoveryKey.ToFile(wrapped, JulOs), JulOs));
        Assert.Null(RecoveryKey.FromFile(Encoding.ASCII.GetBytes("something else\nAAAA\n"), JulOs));
        Assert.DoesNotContain(Convert.ToBase64String(secret), Encoding.ASCII.GetString(RecoveryKey.ToFile(wrapped, JulOs)));
    }

    [Fact]
    public void The_JulOS_format_is_read_and_written_as_JulOS_has_always_done_and_another_format_does_not_mix()
    {
        var secret = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var recovery = RecoveryKey.New();
        // a file as the old JulOS code wrote it: nonce (12), tag (16), cipher text; key = HKDF-SHA256(recovery key, no salt, info), the info is also the associated data
        var info = Encoding.ASCII.GetBytes("julos-key-wrap-v1");
        var old = new byte[12 + 16 + secret.Length];
        RandomNumberGenerator.Fill(old.AsSpan(0, 12));
        using (var aes = new AesGcm(HKDF.DeriveKey(HashAlgorithmName.SHA256, recovery, 32, info: info), 16))
            aes.Encrypt(old.AsSpan(0, 12), secret, old.AsSpan(28), old.AsSpan(12, 16), info);
        Assert.Equal(secret, RecoveryKey.Unwrap(old, recovery, JulOs));
        var file = RecoveryKey.ToFile(RecoveryKey.Wrap(secret, recovery, JulOs), JulOs);
        Assert.StartsWith("JULOS-KEY-WRAP 1\n", Encoding.ASCII.GetString(file));
        Assert.Equal(secret, RecoveryKey.Unwrap(RecoveryKey.FromFile(file, JulOs)!, recovery, JulOs));
        var other = new KeyWrapFormat("EXAMPLE-KEY-WRAP 1", "example-key-wrap-v1");
        Assert.Null(RecoveryKey.FromFile(file, other));
        Assert.Null(RecoveryKey.Unwrap(old, recovery, other));
    }

    // ---- encrypted stream ----

    private static async Task<byte[]> EncryptAsync(byte[] data, byte[]? key = null)
    {
        using var output = new MemoryStream();
        await EncryptedStream.EncryptAsync(new MemoryStream(data), output, key ?? Master, CancellationToken.None);
        return output.ToArray();
    }

    private static async Task<byte[]> DecryptAsync(byte[] data, byte[]? key = null)
    {
        using var output = new MemoryStream();
        await EncryptedStream.DecryptAsync(new MemoryStream(data), output, key ?? Master, CancellationToken.None);
        return output.ToArray();
    }

    private static async Task<string> CodeOf(byte[] data, byte[]? key = null) =>
        (await Assert.ThrowsAsync<BackupException>(() => DecryptAsync(data, key))).Code;

    private const int Data = EncryptedStream.RecordSize - 17;   // plain bytes of a full record

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(Data - 1)]
    [InlineData(Data)]
    [InlineData(Data + 1)]
    [InlineData(3 * Data + 5)]
    [InlineData(5_000_000)]
    public async Task A_file_round_trips(int length)
    {
        var data = RandomNumberGenerator.GetBytes(length);
        var encrypted = await EncryptAsync(data);
        Assert.Equal(data, await DecryptAsync(encrypted));
        Assert.Equal(21 + length + 17 * Math.Max(1, (length + Data - 1) / Data), encrypted.Length);    // header 21 (no key id), one delimiter and tag per record
    }

    [Fact]
    public async Task Two_encryptions_of_the_same_input_differ_and_the_format_is_pinned_by_a_vector()
    {
        var data = "hello"u8.ToArray();
        Assert.NotEqual(await EncryptAsync(data), await EncryptAsync(data));
        var salt = Enumerable.Range(0x20, 16).Select(i => (byte)i).ToArray();
        using var output = new MemoryStream();
        await EncryptedStream.EncryptAsync(new MemoryStream(data), output, Master, salt, 0, CancellationToken.None);
        // RFC 8188 header (salt, rs = 65536, idlen 0) and one record; the construction itself is proven by the RFC's vectors in Rfc8188Tests
        Assert.Equal("202122232425262728292A2B2C2D2E2F0001000000" + "23B55378B2756529542A3B3BA86981FDCC164796C6B3", Convert.ToHexString(output.ToArray()));
        Assert.Equal(data, await DecryptAsync(output.ToArray()));
    }

    [Fact]
    public async Task Tampering_is_refused_with_a_stable_code()
    {
        var data = RandomNumberGenerator.GetBytes(3 * Data + 100);
        var e = await EncryptAsync(data);
        var rec = EncryptedStream.RecordSize;
        Assert.Equal(BackupException.Truncated, await CodeOf(e[..(21 + 3 * rec)]));            // the last record dropped
        Assert.Equal(BackupException.Corrupt, await CodeOf(e[..(e.Length - 5)]));               // cut inside the last record: its tag fails
        Assert.Equal(BackupException.Corrupt, await CodeOf([.. e, 0]));                         // data after the last record
        var flipped = (byte[])e.Clone();
        flipped[21 + 10] ^= 1;
        Assert.Equal(BackupException.Corrupt, await CodeOf(flipped));
        var swapped = e[..21].Concat(e[(21 + rec)..(21 + 2 * rec)]).Concat(e[21..(21 + rec)]).Concat(e[(21 + 2 * rec)..]).ToArray();
        Assert.Equal(BackupException.Corrupt, await CodeOf(swapped));
        var duplicated = e[..(21 + rec)].Concat(e[21..(21 + rec)]).Concat(e[(21 + rec)..]).ToArray();
        Assert.Equal(BackupException.Corrupt, await CodeOf(duplicated));
        Assert.Equal(BackupException.Corrupt, await CodeOf(e, RandomNumberGenerator.GetBytes(32)));   // the wrong master key
        var format = (byte[])e.Clone();
        format[17] = 0xFF;                                                                       // a record size above what this reader takes
        Assert.Equal(BackupException.Format, await CodeOf(format));
        Assert.Equal(BackupException.Truncated, await CodeOf([]));
    }

    [Fact]
    public async Task No_plain_text_comes_out_before_its_record_checked_and_a_bad_key_length_is_refused()
    {
        var e = await EncryptAsync(RandomNumberGenerator.GetBytes(2 * Data + 10));
        e[21 + EncryptedStream.RecordSize + 3] ^= 1;                                            // the second record
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<BackupException>(() => EncryptedStream.DecryptAsync(new MemoryStream(e), output, Master, CancellationToken.None));
        Assert.Equal(Data, output.Length);
        await Assert.ThrowsAsync<ArgumentException>(() => EncryptAsync([1], new byte[16]));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            EncryptedStream.EncryptAsync(new MemoryStream(new byte[10]), new MemoryStream(), Master, new byte[16], uint.MaxValue, CancellationToken.None));
    }

    // ---- folder target ----

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "base-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public async Task A_folder_target_puts_atomically_lists_reads_and_deletes_only_its_own_names()
    {
        var dir = TempDir();
        try
        {
            await using var target = new FolderTarget(dir, n => n.StartsWith("app-", StringComparison.Ordinal));
            await target.OpenAsync(CancellationToken.None);
            await target.PutAsync("app-1.enc", new MemoryStream("one"u8.ToArray()), CancellationToken.None);
            await target.PutAsync("app-1.enc", new MemoryStream("one!"u8.ToArray()), CancellationToken.None);   // replaced
            File.WriteAllText(Path.Combine(dir, "other.txt"), "not ours");
            File.WriteAllText(Path.Combine(dir, "app-2.enc.tmp"), "half");
            var list = await target.ListAsync(CancellationToken.None);
            var one = Assert.Single(list);
            Assert.Equal(("app-1.enc", 4), (one.Name, one.Bytes));
            Assert.True(DateTimeOffset.UtcNow - one.Time < TimeSpan.FromMinutes(5));
            Assert.Equal("one!"u8.ToArray(), await target.ReadAsync("app-1.enc", CancellationToken.None));
            Assert.Null(await target.ReadAsync("app-9.enc", CancellationToken.None));
            await using (var read = (await target.OpenReadAsync("app-1.enc", CancellationToken.None))!) Assert.Equal(4, read.Length);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(dir, "app-1.enc")));
            Assert.False(File.Exists(Path.Combine(dir, "app-1.enc.tmp")));
            foreach (var bad in new[] { "other.txt", "../app-1.enc", "app-/x", "app-1.enc.tmp", "" })
            {
                Assert.Equal("name", (await Assert.ThrowsAsync<BackupTargetException>(() => target.DeleteAsync(bad, CancellationToken.None))).Code);
                await Assert.ThrowsAsync<BackupTargetException>(() => target.PutAsync(bad, new MemoryStream(), CancellationToken.None));
            }
            await target.DeleteAsync("app-1.enc", CancellationToken.None);
            Assert.Empty(await target.ListAsync(CancellationToken.None));
            Assert.True(File.Exists(Path.Combine(dir, "other.txt")));
            Assert.Empty(Directory.GetFiles(dir, ".probe-*"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_folder_target_never_creates_its_root()
    {
        var missing = Path.Combine(Path.GetTempPath(), "base-backup-missing-" + Guid.NewGuid().ToString("N"));
        await using var target = new FolderTarget(missing);
        Assert.Equal("folder_missing", (await Assert.ThrowsAsync<BackupTargetException>(() => target.OpenAsync(CancellationToken.None))).Code);
        await Assert.ThrowsAnyAsync<Exception>(() => target.PutAsync("a.enc", new MemoryStream([1]), CancellationToken.None));
        Assert.False(Directory.Exists(missing));
    }

    // ---- retention ----

    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private static BackupSet Set(string name, int daysAgo, int hour = 3, BackupKind kind = BackupKind.Daily) =>
        new(name, Now.Date.AddDays(-daysAgo).AddHours(hour), kind);

    [Fact]
    public void Retention_keeps_the_newest_of_each_of_30_days_the_update_sets_and_the_newest_three()
    {
        var sets = new List<BackupSet>();
        for (var d = 0; d < 40; d++) sets.Add(Set($"d{d:00}", d));
        sets.Add(Set("d05-extra", 5, 2));                                   // a second daily set of a day
        sets.Add(Set("d05-update", 5, 1, BackupKind.Update));              // an update set of that day
        sets.Add(Set("d45-update", 45, 1, BackupKind.Update));             // too old
        var gone = BackupRetention.ToDelete(sets, Now);
        Assert.Equal(["d05-extra", "d30", "d31", "d32", "d33", "d34", "d35", "d36", "d37", "d38", "d39", "d45-update"], gone);
        Assert.DoesNotContain("d05-update", gone);
    }

    [Fact]
    public void Retention_never_deletes_the_newest_three_even_when_old_and_handles_nothing()
    {
        Assert.Empty(BackupRetention.ToDelete([], Now));
        var old = new[] { Set("a", 100), Set("b", 101), Set("c", 102), Set("d", 103), Set("e", 104) };
        Assert.Equal(["d", "e"], BackupRetention.ToDelete(old, Now));
        Assert.Empty(BackupRetention.ToDelete([Set("only", 400)], Now));
    }
}
