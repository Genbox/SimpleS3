using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Common.Marshal;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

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

    internal IReadOnlyList<KeyValuePair<string, string>>? CopiedContentHeaders { get; private set; }

    /// <summary>
    /// Copies the Cache-Control, Content-Disposition, Content-Encoding, Content-Language and Content-Type values of an existing object verbatim, for example the source of a
    /// server-side multipart copy. The builders cannot represent every valid header value, so the copied values take precedence over them.
    /// </summary>
    /// <param name="source">The HEAD response of the object to copy from.</param>
    public void CopyContentHeaders(HeadObjectResponse source)
    {
        Validator.RequireNotNull(source);

        List<KeyValuePair<string, string>> headers = new List<KeyValuePair<string, string>>(5);
        Add(HttpHeaders.CacheControl, source.CacheControl);
        Add(HttpHeaders.ContentDisposition, source.ContentDisposition);
        Add(HttpHeaders.ContentEncoding, source.ContentEncoding);
        Add(HttpHeaders.ContentLanguage, source.ContentLanguage);
        Add(HttpHeaders.ContentType, source.ContentType);
        CopiedContentHeaders = headers;

        void Add(string name, string? value)
        {
            if (value != null)
                headers.Add(new KeyValuePair<string, string>(name, value));
        }
    }

    internal void Initialize(string bucketName, string objectKey)
    {
        BucketName = bucketName;
        ObjectKey = objectKey;
    }

    internal override void Reset()
    {
        ChecksumAlgorithm = ChecksumAlgorithm.Unknown;
        ChecksumType = ChecksumType.Unknown;
        CopiedContentHeaders = null;
        base.Reset();
    }
}