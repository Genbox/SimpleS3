using Genbox.HttpBuilders;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Builders;
using Genbox.SimpleS3.Core.Common.Marshal;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;

namespace Genbox.SimpleS3.Core.Network.Requests;

/// <summary>Object settings shared by single and multipart uploads.</summary>
public abstract class UploadRequest : BaseRequest, IHasContentProps, IHasExpiresOn, IHasCacheControl, IHasStorageClass, IHasLock, IHasObjectAcl, IHasSse, IHasBucketKeyEnabled, IHasSseCustomerKey, IHasRequestPayer, IHasBucketName, IHasObjectKey, IHasWebsiteRedirect, IHasMetadata, IHasTags, IHasLegalHold
{
    private readonly UploadSettings _settings;

    private protected UploadRequest(HttpMethodType method, UploadSettings settings) : base(method) => _settings = settings;

    internal bool CalculateContentMd5 { get => _settings.CalculateContentMd5; set => _settings.CalculateContentMd5 = value; }

    // S3 rejects uploads with Object Lock headers unless they carry a checksum.
    internal bool RequiresContentMd5 => CalculateContentMd5 || LockLegalHold.HasValue || LockMode != LockMode.Unknown;

    /// <summary>Specifies whether Amazon S3 should use an S3 Bucket Key for server-side encryption with AWS KMS.</summary>
    public bool? BucketKeyEnabled { get => _settings.BucketKeyEnabled; set => _settings.BucketKeyEnabled = value; }

    /// <summary>Provides the <c>BucketName</c> API.</summary>
    public string BucketName { get => _settings.BucketName; set => _settings.BucketName = value; }

    /// <summary>Provides the <c>CacheControl</c> API.</summary>
    public CacheControlBuilder CacheControl { get => _settings.CacheControl; internal set => _settings.CacheControl = value; }

    /// <summary>Provides the <c>ContentDisposition</c> API.</summary>
    public ContentDispositionBuilder ContentDisposition { get => _settings.ContentDisposition; internal set => _settings.ContentDisposition = value; }

    /// <summary>Provides the <c>ContentEncoding</c> API.</summary>
    public ContentEncodingBuilder ContentEncoding { get => _settings.ContentEncoding; internal set => _settings.ContentEncoding = value; }

    /// <summary>Provides the <c>ContentLanguage</c> API.</summary>
    public ContentLanguageBuilder ContentLanguage { get => _settings.ContentLanguage; internal set => _settings.ContentLanguage = value; }

    /// <summary>Provides the <c>ContentType</c> API.</summary>
    public ContentTypeBuilder ContentType { get => _settings.ContentType; internal set => _settings.ContentType = value; }

    /// <summary>Provides the <c>ExpiresOn</c> API.</summary>
    public DateTimeOffset? ExpiresOn { get => _settings.ExpiresOn; set => _settings.ExpiresOn = value; }

    /// <summary>Provides the <c>LockLegalHold</c> API.</summary>
    public bool? LockLegalHold { get => _settings.LockLegalHold; set => _settings.LockLegalHold = value; }

    /// <summary>Provides the <c>LockMode</c> API.</summary>
    public LockMode LockMode { get => _settings.LockMode; set => _settings.LockMode = value; }

    /// <summary>Provides the <c>LockRetainUntil</c> API.</summary>
    public DateTimeOffset? LockRetainUntil { get => _settings.LockRetainUntil; set => _settings.LockRetainUntil = value; }

    /// <summary>Provides the <c>Metadata</c> API.</summary>
    public MetadataBuilder Metadata { get => _settings.Metadata; internal set => _settings.Metadata = value; }

    /// <summary>Provides the <c>Acl</c> API.</summary>
    public ObjectCannedAcl Acl { get => _settings.Acl; set => _settings.Acl = value; }

    /// <summary>Provides the <c>AclGrantRead</c> API.</summary>
    public AclBuilder AclGrantRead { get => _settings.AclGrantRead; internal set => _settings.AclGrantRead = value; }

    /// <summary>Provides the <c>AclGrantReadAcp</c> API.</summary>
    public AclBuilder AclGrantReadAcp { get => _settings.AclGrantReadAcp; internal set => _settings.AclGrantReadAcp = value; }

    /// <summary>Provides the <c>AclGrantWriteAcp</c> API.</summary>
    public AclBuilder AclGrantWriteAcp { get => _settings.AclGrantWriteAcp; internal set => _settings.AclGrantWriteAcp = value; }

    /// <summary>Provides the <c>AclGrantFullControl</c> API.</summary>
    public AclBuilder AclGrantFullControl { get => _settings.AclGrantFullControl; internal set => _settings.AclGrantFullControl = value; }

    /// <summary>Provides the <c>ObjectKey</c> API.</summary>
    public string ObjectKey { get => _settings.ObjectKey; set => _settings.ObjectKey = value; }

    /// <summary>Provides the <c>RequestPayer</c> API.</summary>
    public Payer RequestPayer { get => _settings.RequestPayer; set => _settings.RequestPayer = value; }

    /// <summary>Provides the <c>SseAlgorithm</c> API.</summary>
    public SseAlgorithm SseAlgorithm { get => _settings.SseAlgorithm; set => _settings.SseAlgorithm = value; }

    /// <summary>Provides the <c>SseKmsKeyId</c> API.</summary>
    public string? SseKmsKeyId { get => _settings.SseKmsKeyId; set => _settings.SseKmsKeyId = value; }

    /// <summary>Provides the <c>SseContext</c> API.</summary>
    public KmsContextBuilder SseContext { get => _settings.SseContext; internal set => _settings.SseContext = value; }

    /// <summary>Provides the <c>SseCustomerAlgorithm</c> API.</summary>
    public SseCustomerAlgorithm SseCustomerAlgorithm { get => _settings.SseCustomerAlgorithm; set => _settings.SseCustomerAlgorithm = value; }

    /// <summary>Provides the <c>SseCustomerKeyMd5</c> API.</summary>
    public byte[]? SseCustomerKeyMd5 { get => _settings.SseCustomerKeyMd5; set => _settings.SseCustomerKeyMd5 = value; }

    /// <summary>Provides the <c>SseCustomerKey</c> API.</summary>
    public byte[]? SseCustomerKey { get => _settings.SseCustomerKey; set => _settings.SseCustomerKey = value; }

    /// <summary>Provides the <c>ClearSensitiveMaterial</c> API.</summary>
    public void ClearSensitiveMaterial() => _settings.ClearSensitiveMaterial();

    /// <summary>Provides the <c>StorageClass</c> API.</summary>
    public StorageClass StorageClass { get => _settings.StorageClass; set => _settings.StorageClass = value; }

    /// <summary>Provides the <c>Tags</c> API.</summary>
    public TagBuilder Tags { get => _settings.Tags; internal set => _settings.Tags = value; }

    /// <summary>Provides the <c>WebsiteRedirectLocation</c> API.</summary>
    public string? WebsiteRedirectLocation { get => _settings.WebsiteRedirectLocation; set => _settings.WebsiteRedirectLocation = value; }

    internal override void Reset()
    {
        _settings.Reset();
        base.Reset();
    }
}