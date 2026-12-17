using System.Globalization;
using System.Security.Cryptography;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Authentication;
using Genbox.SimpleS3.Core.Internals.Extensions;
using Genbox.SimpleS3.Core.Network.Requests;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;

namespace Genbox.SimpleS3.Core.Internals.Helpers;

internal static class ChecksumHelper
{
    private static readonly (ChecksumAlgorithm Algorithm, string Header)[] _algorithms =
    [
        (ChecksumAlgorithm.Crc32, AmzHeaders.XAmzChecksumCrc32),
        (ChecksumAlgorithm.Crc32C, AmzHeaders.XAmzChecksumCrc32C),
        (ChecksumAlgorithm.Crc64Nvme, AmzHeaders.XAmzChecksumCrc64Nvme),
        (ChecksumAlgorithm.Sha1, AmzHeaders.XAmzChecksumSha1),
        (ChecksumAlgorithm.Sha256, AmzHeaders.XAmzChecksumSha256),
        (ChecksumAlgorithm.Sha512, AmzHeaders.XAmzChecksumSha512),
        (ChecksumAlgorithm.Md5, AmzHeaders.XAmzChecksumMd5),
        (ChecksumAlgorithm.XxHash64, AmzHeaders.XAmzChecksumXxHash64),
        (ChecksumAlgorithm.XxHash3, AmzHeaders.XAmzChecksumXxHash3),
        (ChecksumAlgorithm.XxHash128, AmzHeaders.XAmzChecksumXxHash128)
    ];

    public static (ChecksumAlgorithm Algorithm, byte[]? Checksum) ReadHeaders(IDictionary<string, string> headers) => ReadHeaders(headers, out _);

    public static (ChecksumAlgorithm Algorithm, byte[]? Checksum) ReadHeaders(IDictionary<string, string> headers, out bool composite)
    {
        composite = false;

        foreach ((ChecksumAlgorithm Algorithm, string Header) algorithm in _algorithms)
        {
            if (headers.TryGetHeader(algorithm.Header, out string? value))
                return (algorithm.Algorithm, Decode(value, out composite));
        }

        return (ChecksumAlgorithm.Unknown, null);
    }

    public static string GetHeaderName(ChecksumAlgorithm algorithm)
    {
        foreach ((ChecksumAlgorithm Algorithm, string Header) candidate in _algorithms)
        {
            if (candidate.Algorithm == algorithm)
                return candidate.Header;
        }

        throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported checksum algorithm.");
    }

    public static ChecksumAlgorithm GetXmlAlgorithm(string elementName) => elementName switch
    {
        "ChecksumCRC32" => ChecksumAlgorithm.Crc32,
        "ChecksumCRC32C" => ChecksumAlgorithm.Crc32C,
        "ChecksumCRC64NVME" => ChecksumAlgorithm.Crc64Nvme,
        "ChecksumSHA1" => ChecksumAlgorithm.Sha1,
        "ChecksumSHA256" => ChecksumAlgorithm.Sha256,
        "ChecksumSHA512" => ChecksumAlgorithm.Sha512,
        "ChecksumMD5" => ChecksumAlgorithm.Md5,
        "ChecksumXXHASH64" => ChecksumAlgorithm.XxHash64,
        "ChecksumXXHASH3" => ChecksumAlgorithm.XxHash3,
        "ChecksumXXHASH128" => ChecksumAlgorithm.XxHash128,
        _ => ChecksumAlgorithm.Unknown
    };

    public static byte[] ParseHash(string value) => Decode(value, out _);

    public static void ApplyContentChecksum(IRequest request, Stream? content)
    {
        // Completion checksums describe the assembled object, not the XML completion body.
        // Only requests carrying object/part content are eligible for automatic calculation here.
        if (request is not IHasContent || request is not IHasChecksumProperties { ChecksumAlgorithm: not ChecksumAlgorithm.Unknown } checksum)
            return;

        string header = GetHeaderName(checksum.ChecksumAlgorithm);
        if (request.Headers.ContainsKey(header))
            return;

        // A streaming wrapper already configured the on-wire checksum trailer.
        if (request.Headers.TryGetValue(AmzHeaders.XAmzTrailer, out string? trailers) && trailers.Split(',').Any(x => x.Trim().Equals(header, StringComparison.OrdinalIgnoreCase)))
            return;

        byte[] value;
        if (checksum.Checksum != null)
            value = checksum.Checksum;
        else
        {
            if (content != null && !content.CanSeek)
                throw new NotSupportedException("Automatic content checksum calculation requires a seekable stream. Supply a precalculated Checksum, enable streaming signatures, or use a buffering stream wrapper.");

            using HashAlgorithm algorithm = ChecksumHashAlgorithm.Create(checksum.ChecksumAlgorithm);
            if (content == null)
                value = algorithm.ComputeHash([]);
            else
            {
                long position = content.Position;
                try
                {
                    value = algorithm.ComputeHash(content);
                }
                finally
                {
                    content.Position = position;
                }
            }
        }

        SetHeaders(request, checksum.ChecksumAlgorithm, value);
    }

    public static void ApplyRequest(BaseRequest request, IHasChecksumProperties checksum, byte[] body)
    {
        if (checksum.ChecksumAlgorithm == ChecksumAlgorithm.Unknown)
            return;

        byte[] value;

        if (checksum.Checksum == null)
        {
            using HashAlgorithm algorithm = ChecksumHashAlgorithm.Create(checksum.ChecksumAlgorithm);
            value = algorithm.ComputeHash(body);
        }
        else
            value = checksum.Checksum;

        SetHeaders(request, checksum.ChecksumAlgorithm, value);
    }

    private static void SetHeaders(IRequest request, ChecksumAlgorithm algorithm, byte[] value)
    {
        request.SetHeader(AmzHeaders.XAmzSdkCheckumAlgorithm, algorithm.GetDisplayName());
        request.SetHeader(GetHeaderName(algorithm), Convert.ToBase64String(value));
    }

    public static byte[] Decode(string value, out bool composite)
    {
        int separator = value.LastIndexOf('-');
        composite = separator >= 0;
        if (!composite)
            return Convert.FromBase64String(value);
        if (separator == 0 || !int.TryParse(value.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int parts) || parts <= 0)
            throw new FormatException("Invalid multipart checksum part count.");
        return Convert.FromBase64String(value.Substring(0, separator));
    }
}