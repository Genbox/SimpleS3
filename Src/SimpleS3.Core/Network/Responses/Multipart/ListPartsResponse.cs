using Genbox.SimpleS3.Core.Common.Marshal;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Responses.Interfaces;
using Genbox.SimpleS3.Core.Network.Responses.S3Types;

namespace Genbox.SimpleS3.Core.Network.Responses.Multipart;

/// <summary>Provides the <c>ListPartsResponse</c> API.</summary>
public class ListPartsResponse : BaseResponse, IHasRequestCharged, IHasAbort, IHasTruncated, IHasStorageClass, IHasUploadId, IHasBucketName, IHasObjectKey
{
    /// <summary>Provides the <c>ListPartsResponse</c> API.</summary>
    public ListPartsResponse()
    {
        Parts = new List<S3Part>();
    }

    /// <summary>
    /// When a list is truncated, this element specifies the last part in the list, as well as the value to use for the part-number-marker request parameter in a subsequent
    /// request.
    /// </summary>
    public int PartNumberMarker { get; internal set; }

    /// <summary>
    /// When a list is truncated, this element specifies the last part in the list, as well as the value to use for the part-number-marker request parameter in a subsequent
    /// request.
    /// </summary>
    public int NextPartNumberMarker { get; internal set; }

    /// <summary>Maximum number of parts that were allowed in the response.</summary>
    public int MaxParts { get; internal set; }

    /// <summary>Identifies the object owner, after the object is created. If multipart upload is initiated by an IAM user, this element provides the parent account ID and display name.</summary>
    public S3Identity? Owner { get; internal set; }

    /// <summary>
    /// Identifies who initiated the multipart upload. If the initiator is an AWS account, this element provides the same information as the Owner element. If the initiator is an
    /// IAM User, then this element provides the user ARN and display name.
    /// </summary>
    public S3Identity? Initiator { get; internal set; }

    /// <summary>The checksum algorithm selected when the multipart upload was initiated.</summary>
    public ChecksumAlgorithm ChecksumAlgorithm { get; internal set; }

    /// <summary>How part checksums are combined into the completed object's checksum.</summary>
    public ChecksumType ChecksumType { get; internal set; }

    /// <summary>The list of parts</summary>
    public IList<S3Part> Parts { get; }

    /// <summary>Provides the <c>AbortsOn</c> API.</summary>
    public DateTimeOffset? AbortsOn { get; internal set; }

    /// <summary>Provides the <c>AbortRuleId</c> API.</summary>
    public string? AbortRuleId { get; internal set; }

    /// <summary>Name of the bucket to which the multipart upload was initiated.</summary>
    public string BucketName { get; internal set; } = null!;

    /// <summary>Object key for which the multipart upload was initiated.</summary>
    public string ObjectKey { get; internal set; } = null!;

    /// <summary>Provides the <c>RequestCharged</c> API.</summary>
    public bool RequestCharged { get; internal set; }

    /// <summary>Provides the <c>StorageClass</c> API.</summary>
    public StorageClass StorageClass { get; internal set; }

    /// <summary>Provides the <c>IsTruncated</c> API.</summary>
    public bool IsTruncated { get; internal set; }

    /// <summary>Provides the <c>EncodingType</c> API.</summary>
    public EncodingType EncodingType { get; internal set; }

    /// <summary>Provides the <c>UploadId</c> API.</summary>
    public string UploadId { get; internal set; } = null!;
}