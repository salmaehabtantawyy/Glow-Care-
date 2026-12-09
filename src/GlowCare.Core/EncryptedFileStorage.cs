using System.Security.Cryptography;

namespace GlowCare.Core;

/// <summary>Documents encrypted at rest with AES-256-GCM. Swap IDocumentStorage to use Azure Blob Storage.</summary>
public sealed class EncryptedFileStorage : IDocumentStorage
{
    private const int NonceSize = 12, TagSize = 16;
    private readonly string _root;
    private readonly byte[] _key;

    public EncryptedFileStorage(string root, byte[] key)
    {
        if (key.Length != 32) throw new ArgumentException("Document key must be 32 bytes.", nameof(key));
        _root = root;
        _key = key;
        Directory.CreateDirectory(root);
    }

    public async Task<string> SaveAsync(byte[] content, CancellationToken ct = default)
    {
        var key = Guid.NewGuid().ToString("N");
        var output = new byte[NonceSize + TagSize + content.Length];
        RandomNumberGenerator.Fill(output.AsSpan(0, NonceSize));
        using (var aes = new AesGcm(_key, TagSize))
            aes.Encrypt(output.AsSpan(0, NonceSize), content, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        await File.WriteAllBytesAsync(PathFor(key), output, ct);
        return key;
    }

    public async Task<byte[]> ReadAsync(string key, CancellationToken ct = default)
    {
        var input = await File.ReadAllBytesAsync(PathFor(key), ct);
        var plain = new byte[input.Length - NonceSize - TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain);
        return plain;
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        File.Delete(PathFor(key));
        return Task.CompletedTask;
    }

    private string PathFor(string key) => Path.Combine(_root, Guid.ParseExact(key, "N").ToString("N"));
}
