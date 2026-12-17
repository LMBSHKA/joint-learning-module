namespace Review.Api.Authentication;

internal sealed class SigningSettings
{
    public string SigningKey { get; set; } = "";

    public bool IsValid()
    {
        Span<byte> key = stackalloc byte[32];
        return Convert.TryFromBase64String(SigningKey, key, out var length) && length == key.Length &&
            key.ContainsAnyExcept(key[0]);
    }
}
