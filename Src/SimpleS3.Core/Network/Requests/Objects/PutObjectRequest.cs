using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Features;
using Genbox.SimpleS3.Core.Common.Marshal;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;

namespace Genbox.SimpleS3.Core.Network.Requests.Objects;

/// <summary>
/// This implementation of the PUT operation adds an object to a bucket. You must have WRITE permissions on a bucket to add an object to it. Amazon S3 never adds partial
/// objects; if you receive a success response, Amazon S3 added the entire object to the bucket.
/// </summary>
public sealed class PutObjectRequest : UploadRequest, IHasContent, ISupportStreaming, IContentMd5Config, IHasChecksumProperties
{
    internal PutObjectRequest() : base(HttpMethodType.PUT, new UploadSettings()) {}

    internal PutObjectRequest(UploadSettings settings, Stream? content) : base(HttpMethodType.PUT, settings.CopyForRequest())
    {
        Content = content;
    }

    /// <summary>Provides the <c>PutObjectRequest</c> API.</summary>
    public PutObjectRequest(string bucketName, string objectKey, Stream? content) : this()
    {
        Initialize(bucketName, objectKey, content);
    }

    /// <summary>Write only if the destination object's ETag matches this HTTP entity-tag value.</summary>
    public string? IfMatch { get; set; }

    /// <summary>Write only if the destination does not match this condition. Use * to require that no object exists.</summary>
    public string? IfNoneMatch { get; set; }

    /// <summary>Provides the <c>ContentMd5</c> API.</summary>
    public byte[]? ContentMd5 { get; set; }

    Func<bool> IContentMd5Config.ForceContentMd5 => () => CalculateContentMd5 || LockLegalHold == true || LockMode != LockMode.Unknown;

    /// <summary>Provides the <c>ChecksumAlgorithm</c> API.</summary>
    /// <remarks>If Checksum is omitted, the digest is calculated from the remaining content. Non-streaming requests require seekable or buffered content.</remarks>
    public ChecksumAlgorithm ChecksumAlgorithm { get; set; }

    /// <summary>Provides the <c>Checksum</c> API.</summary>
    public byte[]? Checksum { get; set; }

    /// <summary>Provides the <c>Content</c> API.</summary>
    public Stream? Content { get; internal set; }

    internal void Initialize(string bucketName, string objectKey, Stream? content)
    {
        Content = content;
        BucketName = bucketName;
        ObjectKey = objectKey;
    }

    internal override void Reset()
    {
        ChecksumAlgorithm = ChecksumAlgorithm.Unknown;
        Checksum = null;

        Content = null;
        ContentMd5 = null;
        IfMatch = null;
        IfNoneMatch = null;

        base.Reset();
    }
}