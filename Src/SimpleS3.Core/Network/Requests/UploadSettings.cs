using Genbox.HttpBuilders;
using Genbox.SimpleS3.Core.Builders;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Helpers;

namespace Genbox.SimpleS3.Core.Network.Requests;

internal sealed class UploadSettings
{
    private byte[]? _sseCustomerKey;

    internal UploadSettings()
    {
        Tags = new TagBuilder(10);
        Metadata = new MetadataBuilder();
        CacheControl = new CacheControlBuilder();
        ContentDisposition = new ContentDispositionBuilder();
        ContentEncoding = new ContentEncodingBuilder();
        ContentLanguage = new ContentLanguageBuilder();
        ContentType = new ContentTypeBuilder();
        AclGrantRead = new AclBuilder();
        AclGrantReadAcp = new AclBuilder();
        AclGrantWriteAcp = new AclBuilder();
        AclGrantFullControl = new AclBuilder();
        SseContext = new KmsContextBuilder();
    }

    internal UploadSettings CopyForRequest()
    {
        // The fluent builder shares its metadata builders, but each send clears its own key.
        var copy = (UploadSettings)MemberwiseClone();
        copy._sseCustomerKey = CopyHelper.CopyWithNull(_sseCustomerKey);
        return copy;
    }

    internal bool CalculateContentMd5 { get; set; }

    public bool? BucketKeyEnabled { get; set; }

    public string BucketName { get; set; } = null!;

    public CacheControlBuilder CacheControl { get; set; }

    public ContentDispositionBuilder ContentDisposition { get; set; }

    public ContentEncodingBuilder ContentEncoding { get; set; }

    public ContentLanguageBuilder ContentLanguage { get; set; }

    public ContentTypeBuilder ContentType { get; set; }

    public DateTimeOffset? ExpiresOn { get; set; }

    public bool? LockLegalHold { get; set; }

    public LockMode LockMode { get; set; }

    public DateTimeOffset? LockRetainUntil { get; set; }

    public MetadataBuilder Metadata { get; set; }

    public ObjectCannedAcl Acl { get; set; }

    public AclBuilder AclGrantRead { get; set; }

    public AclBuilder AclGrantReadAcp { get; set; }

    public AclBuilder AclGrantWriteAcp { get; set; }

    public AclBuilder AclGrantFullControl { get; set; }

    public string ObjectKey { get; set; } = null!;

    public Payer RequestPayer { get; set; }

    public SseAlgorithm SseAlgorithm { get; set; }

    public string? SseKmsKeyId { get; set; }

    public KmsContextBuilder SseContext { get; set; }

    public SseCustomerAlgorithm SseCustomerAlgorithm { get; set; }

    public byte[]? SseCustomerKeyMd5 { get; set; }

    public byte[]? SseCustomerKey
    {
        get => _sseCustomerKey;
        set => CopyHelper.ReplaceAndClear(ref _sseCustomerKey, value);
    }

    public void ClearSensitiveMaterial()
    {
        if (_sseCustomerKey != null)
        {
            Array.Clear(_sseCustomerKey, 0, _sseCustomerKey.Length);
            _sseCustomerKey = null;
        }
    }

    public StorageClass StorageClass { get; set; }

    public TagBuilder Tags { get; set; }

    public string? WebsiteRedirectLocation { get; set; }

    internal void Reset()
    {
        ClearSensitiveMaterial();

        Tags.Reset();
        Metadata.Reset();
        CacheControl.Reset();
        ContentDisposition.Reset();
        ContentEncoding.Reset();
        ContentLanguage.Reset();
        ContentType.Reset();
        AclGrantRead.Reset();
        AclGrantReadAcp.Reset();
        AclGrantWriteAcp.Reset();
        AclGrantFullControl.Reset();
        SseContext.Reset();
        ExpiresOn = null;
        LockMode = LockMode.Unknown;
        LockRetainUntil = null;
        LockLegalHold = null;
        Acl = ObjectCannedAcl.Unknown;
        RequestPayer = Payer.Unknown;
        SseAlgorithm = SseAlgorithm.Unknown;
        BucketKeyEnabled = null;
        SseKmsKeyId = null;
        SseCustomerAlgorithm = SseCustomerAlgorithm.Unknown;
        SseCustomerKeyMd5 = null;
        WebsiteRedirectLocation = null;
        StorageClass = StorageClass.Unknown;
        CalculateContentMd5 = false;

        BucketName = null!;
        ObjectKey = null!;
    }
}