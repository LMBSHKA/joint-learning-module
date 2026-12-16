using System.Security.Cryptography;
using Models;

namespace Data;

public sealed record StoredPdf(Guid Key, int SizeBytes, string Sha256);

public interface IPdfStore
{
    Task<StoredPdf> SaveAsync(Stream source, CancellationToken ct);
    void Delete(Guid key);
}

public sealed class PdfStore(string directory) : IPdfStore
{
    private string Location(Guid key) => Path.Combine(directory, key.ToString("N"));

    public async Task<StoredPdf> SaveAsync(Stream source, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        var key = Guid.NewGuid();
        var output = new FileStream(Location(key), FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 65536, useAsync: true);
        try
        {
            await using (output)
            {
                var buffer = new byte[65536];
                var read = await source.ReadAtLeastAsync(buffer, 5, throwOnEndOfStream: false, cancellationToken: ct);
                if (!buffer.AsSpan(0, read).StartsWith("%PDF-"u8))
                    throw DomainException.UnsupportedFile();

                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var size = 0;
                while (read > 0)
                {
                    size += read;
                    if (size > Artifact.MaxSize)
                        throw DomainException.FileTooLarge();
                    hash.AppendData(buffer.AsSpan(0, read));
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    read = await source.ReadAsync(buffer, ct);
                }
                await output.FlushAsync(ct);
                return new StoredPdf(key, size, Convert.ToHexStringLower(hash.GetHashAndReset()));
            }
        }
        catch
        {
            Delete(key);
            throw;
        }
    }

    public void Delete(Guid key) => File.Delete(Location(key));
}
