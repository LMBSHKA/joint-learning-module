using System.Security.Cryptography;
using Application.Interfaces.Storage;
using Application.Records;
using Models.Entities;
using Models.Exceptions;

namespace Data.Storage;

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

    public async Task<Stream> OpenVerifiedAsync(Artifact artifact, CancellationToken ct)
    {
        if (!Guid.TryParseExact(artifact.ObjectKey, "N", out var key) ||
            artifact.SizeBytes is < 1 or > Artifact.MaxSize || artifact.MediaType != Artifact.PdfMediaType)
            throw new InvalidDataException();

        var stream = new FileStream(Location(key), FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 65536, useAsync: true);
        try
        {
            if (stream.Length != artifact.SizeBytes)
                throw new InvalidDataException();
            var hash = await SHA256.HashDataAsync(stream, ct);
            if (!string.Equals(Convert.ToHexStringLower(hash), artifact.Sha256, StringComparison.Ordinal))
                throw new InvalidDataException();

            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }
}
