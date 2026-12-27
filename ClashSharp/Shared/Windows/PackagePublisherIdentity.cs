using System.Security.Cryptography;
using System.Text;

namespace ClashSharp.Packaging;

/// <summary>Derives the case-sensitive Windows package publisher suffix from the canonical UTF-16 publisher.</summary>
internal static class PackagePublisherIdentity
{
    private const string PublisherAlphabet = "0123456789abcdefghjkmnpqrstvwxyz";

    internal static string DerivePublisherId(string publisher)
    {
        byte[] publisherBytes = Encoding.Unicode.GetBytes(publisher);
        Span<byte> digest = stackalloc byte[32];
        try
        {
            SHA256.HashData(publisherBytes, digest);
            Span<char> encoded = stackalloc char[13];
            for (int chunk = 0; chunk < encoded.Length; chunk++)
            {
                int value = 0;
                for (int offset = 0; offset < 5; offset++)
                {
                    int bitIndex = (chunk * 5) + offset;
                    int bit = bitIndex < 64
                        ? (digest[bitIndex / 8] >> (7 - (bitIndex % 8))) & 1
                        : 0;
                    value = (value << 1) | bit;
                }

                encoded[chunk] = PublisherAlphabet[value];
            }

            return new string(encoded);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(publisherBytes);
            CryptographicOperations.ZeroMemory(digest);
        }
    }
}
