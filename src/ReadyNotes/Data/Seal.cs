using System.Security.Cryptography;
using System.Text;

namespace ReadyNotes.Data;

/// <summary>
/// Makes the notes of a binder with a password unreadable outside the app: AES with a key of 256 bits, in the mode that
/// also notices when something was changed (GCM).
/// </summary>
public static class Seal
{
    private const int NonceSize = 12, TagSize = 16;
    public const int KeySize = 32;

    public static byte[] Close(byte[] key, ReadOnlySpan<byte> plain)
    {
        var all = new byte[NonceSize + TagSize + plain.Length];
        var nonce = all.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, all.AsSpan(NonceSize + TagSize), all.AsSpan(NonceSize, TagSize));
        return all;
    }

    /// <summary>Throws a CryptographicException when it was closed with another key, or isn't whole.</summary>
    public static byte[] Open(byte[] key, ReadOnlySpan<byte> closed)
    {
        if (closed.Length < NonceSize + TagSize) throw new CryptographicException("What was sealed isn't whole.");
        var plain = new byte[closed.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(closed[..NonceSize], closed[(NonceSize + TagSize)..], closed.Slice(NonceSize, TagSize), plain);
        return plain;
    }

    public static string Close(byte[] key, string text) => text.Length == 0 ? "" : Convert.ToBase64String(Close(key, Encoding.UTF8.GetBytes(text)));
    public static string Open(byte[] key, string closed) => closed.Length == 0 ? "" : Encoding.UTF8.GetString(Open(key, Convert.FromBase64String(closed)));

    /// <summary>What a picture is called in the file: its usual name would tell who has the same picture that it is in there.</summary>
    public static string NameOf(byte[] key, string picture) => Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("picture " + picture)))[..32];
}

/// <summary>
/// The lock of a binder with a password. The notes are sealed with a key of their own, and that key is kept here, sealed
/// with one that is made out of the password. The password itself is kept nowhere, so there is no way in without it.
/// </summary>
public sealed record BinderLock(string Id, int Rounds, byte[] Salt, byte[] SealedKey)
{
    /// <summary>How much work it is to try out a password. (Tests don't have the time.)</summary>
    public static int UsualRounds { get; set; } = 600_000;

    public static BinderLock Make(string password, byte[] key, string? id = null)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        int rounds = UsualRounds;
        var from = KeyFrom(password, salt, rounds);
        try { return new BinderLock(id ?? Guid.NewGuid().ToString("N"), rounds, salt, Seal.Close(from, key)); }
        finally { CryptographicOperations.ZeroMemory(from); }
    }

    /// <summary>The key of the notes, or null when this isn't the password.</summary>
    public byte[]? Open(string password)
    {
        var from = KeyFrom(password, Salt, Rounds);
        try { return Seal.Open(from, SealedKey); }
        catch (CryptographicException) { return null; }
        finally { CryptographicOperations.ZeroMemory(from); }
    }

    // The same letter can be typed in more than one way (é as one sign or as two)
    private static byte[] KeyFrom(string password, byte[] salt, int rounds) => Rfc2898DeriveBytes.Pbkdf2(password.Normalize(NormalizationForm.FormC), salt, rounds, HashAlgorithmName.SHA256, Seal.KeySize);

    public override string ToString() => $"1:{Id}:{Rounds}:{Convert.ToBase64String(Salt)}:{Convert.ToBase64String(SealedKey)}";

    public static BinderLock? Read(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Split(':') is ["1", { Length: > 0 } id, var rounds, var salt, var key] && int.TryParse(rounds, out int n) && n > 0)
            try { return new BinderLock(id, n, Convert.FromBase64String(salt), Convert.FromBase64String(key)); }
            catch (FormatException) { }
        throw new InvalidDataException("The lock of a binder can't be read.");
    }
}
