using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Common.Marshal;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;

namespace Genbox.SimpleS3.Core.Network.Requests.Multipart;

/// <summary>
/// This operation initiates a multipart upload and returns an upload ID. This upload ID is used to associate all of the parts in the specific multipart upload. You specify
/// this upload ID in each of your subsequent upload part requests (see Upload Part). You also include this upload ID in the final request to either complete or abort the multipart
/// upload request.
/// </summary>
public class CreateMultipartUploadRequest : UploadRequest, IHasChecksum
{
    internal CreateMultipartUploadRequest() : base(HttpMethodType.POST, new UploadSettings()) {}

    internal CreateMultipartUploadRequest(UploadSettings settings) : base(HttpMethodType.POST, settings.CopyForRequest()) {}

    /// <summary>Provides the <c>CreateMultipartUploadRequest</c> API.</summary>
    [SuppressMessage("ApiDesign", "RS0022", Justification = "UploadRequest is closed to other assemblies on purpose and has no protected members to expose.")]
    public CreateMultipartUploadRequest(string bucketName, string objectKey) : this()
    {
        Initialize(bucketName, objectKey);
    }

    /// <summary>Provides the <c>ChecksumAlgorithm</c> API.</summary>
    public ChecksumAlgorithm ChecksumAlgorithm { get; set; }

    /// <summary>Provides the <c>ChecksumType</c> API.</summary>
    public ChecksumType ChecksumType { get; set; }

    internal void Initialize(string bucketName, string objectKey)
    {
        BucketName = bucketName;
        ObjectKey = objectKey;
    }

    internal override void Reset()
    {
        ChecksumAlgorithm = ChecksumAlgorithm.Unknown;
        ChecksumType = ChecksumType.Unknown;
        base.Reset();
    }
}