using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Internals.Authentication;
using JetBrains.Annotations;

namespace Genbox.SimpleS3.Core.Authentication;

/// <summary>Provides the <c>HeaderWhitelist</c> API.</summary>
[PublicAPI]
public static class HeaderWhitelist
{
    //These headers are always signed
    /// <summary>Provides the <c>Whitelist</c> API.</summary>
    public static ISet<string> Whitelist { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        HttpHeaders.Host,
        HttpHeaders.ContentType,
        HttpHeaders.ContentMd5
    };

    /// <summary>Provides the <c>ShouldSignHeader</c> API.</summary>
    public static Func<string, bool> ShouldSignHeader { get; set; } = DefaultHeaderCheck;

    private static bool DefaultHeaderCheck(string header)
    {
        //Only amz headers: https://docs.aws.amazon.com/AmazonS3/latest/developerguide/sig-v4-header-based-auth.html
        if (header.StartsWith(SigningConstants.AmazonHeaderPrefix, StringComparison.Ordinal))
            return true;

        return Whitelist.Contains(header);
    }

    // S3 ignores these when they are only in the query of a presigned URL, so the signature must require the recipient to send them.
    private static readonly HashSet<string> _presignedHeaders = new HashSet<string>(StringComparer.Ordinal)
    {
        HttpHeaders.CacheControl,
        HttpHeaders.ContentDisposition,
        HttpHeaders.ContentEncoding,
        HttpHeaders.ContentLanguage,
        HttpHeaders.Expires,
        HttpHeaders.IfMatch,
        HttpHeaders.IfModifiedSince,
        HttpHeaders.IfNoneMatch,
        HttpHeaders.IfUnmodifiedSince,
        HttpHeaders.Range
    };

    internal static bool ShouldSignPresignedHeader(string header) => _presignedHeaders.Contains(header) || ShouldSignHeader(header);

    internal static IEnumerable<KeyValuePair<string, string>> FilterHeaders(IEnumerable<KeyValuePair<string, string>> headers, bool presigned = false)
    {
        // SigV4 sorts the lowercase names by character code. OrdinalIgnoreCase compares uppercase, which puts _ after letters.
        foreach (KeyValuePair<string, string> item in headers.OrderBy(x => x.Key.ToLowerInvariant(), StringComparer.Ordinal))
        {
            string loweredKey = item.Key.ToLowerInvariant();

            if (presigned ? ShouldSignPresignedHeader(loweredKey) : ShouldSignHeader(loweredKey))
                yield return new KeyValuePair<string, string>(loweredKey, item.Value);
        }
    }
}