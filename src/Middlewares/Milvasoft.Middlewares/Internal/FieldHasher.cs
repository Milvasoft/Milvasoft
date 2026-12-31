using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Milvasoft.Middlewares.Internal;

/// <summary>
/// SHA-256 of a list of texts. Every text is preceded by its length, so that different lists never give the same input.
/// </summary>
internal sealed class FieldHasher : IDisposable
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>
    /// Adds a text. Null and empty are different.
    /// </summary>
    internal void Append(string value)
    {
        var bytes = value == null ? null : Encoding.UTF8.GetBytes(value);

        Span<byte> length = stackalloc byte[sizeof(int)];

        BinaryPrimitives.WriteInt32LittleEndian(length, bytes?.Length ?? -1);

        _hash.AppendData(length);

        if (bytes != null)
            _hash.AppendData(bytes);
    }

    /// <summary>
    /// Adds bytes without their length. Only for the end of the input.
    /// </summary>
    internal void AppendRaw(ReadOnlySpan<byte> value) => _hash.AppendData(value);

    /// <summary>
    /// Returns the hash as lower case hexadecimal text.
    /// </summary>
    internal string GetHash() => Convert.ToHexStringLower(_hash.GetHashAndReset());

    /// <inheritdoc/>
    public void Dispose() => _hash.Dispose();
}
