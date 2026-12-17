using System.Text;
using Genbox.HttpBuilders;
using Genbox.HttpBuilders.Enums;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Operations;
using Genbox.SimpleS3.Core.Abstracts.Transfer;
using Genbox.SimpleS3.Core.Builders;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests;
using Genbox.SimpleS3.Core.Network.Requests.Multipart;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Internals.Fluent;

internal sealed class Upload : IUpload
{
    private readonly IMultipartTransfer _multipartTransfer;
    private readonly IObjectOperations _objectOperations;
    private readonly UploadSettings _settings;

    internal Upload(IObjectOperations objectOperations, IMultipartTransfer multipartTransfer, string bucket, string objectKey)
    {
        _objectOperations = objectOperations;
        _multipartTransfer = multipartTransfer;

        _settings = new UploadSettings { BucketName = bucket, ObjectKey = objectKey };
    }

    public IUpload WithCacheControl(CacheControlBuilder cacheControl)
    {
        _settings.CacheControl = cacheControl;
        return this;
    }

    public IUpload WithCacheControl(CacheControlType type, int seconds = -1)
    {
        _settings.CacheControl.Add(type, seconds);
        return this;
    }

    public IUpload WithContentDisposition(ContentDispositionBuilder builder)
    {
        _settings.ContentDisposition = builder;
        return this;
    }

    public IUpload WithContentDisposition(ContentDispositionType type, string? filename = null)
    {
        _settings.ContentDisposition.Set(type, filename);
        return this;
    }

    public IUpload WithContentType(ContentTypeBuilder builder)
    {
        _settings.ContentType = builder;
        return this;
    }

    public IUpload WithContentType(string mediaType, string? charset = null, string? boundary = null)
    {
        _settings.ContentType.Set(mediaType, charset, boundary);
        return this;
    }

    public IUpload WithContentType(MediaType mediaType, Charset charset = Charset.Utf_8, string? boundary = null)
    {
        _settings.ContentType.Set(mediaType, charset, boundary);
        return this;
    }

    public IUpload WithContentEncoding(ContentEncodingBuilder builder)
    {
        _settings.ContentEncoding = builder;
        return this;
    }

    public IUpload WithContentEncoding(ContentEncodingType type)
    {
        _settings.ContentEncoding.Add(type);
        return this;
    }

    /// <summary>Enables Server Side Encryption (SSE) using AES. The key is automatically created and maintained on the server.</summary>
    public IUpload WithEncryption()
    {
        _settings.SseAlgorithm = SseAlgorithm.Aes256;
        return this;
    }

    /// <summary>Enables Server Side Encryption (SSE) with Amazon's Key Management Service (KMS)</summary>
    /// <param name="kmsKeyId">You can use this specify which KMS master key you want to use.</param>
    /// <param name="kmsContext">Here you can specify the encryption context.</param>
    public IUpload WithEncryptionKms(string? kmsKeyId = null, KmsContextBuilder? kmsContext = null)
    {
        _settings.SseAlgorithm = SseAlgorithm.AwsKms;

        if (kmsKeyId != null)
            _settings.SseKmsKeyId = kmsKeyId;

        if (kmsContext != null)
            _settings.SseContext = kmsContext;

        return this;
    }

    /// <summary>Enables server-side encryption with AWS KMS and selects whether to use an S3 Bucket Key.</summary>
    public IUpload WithEncryptionKms(string? kmsKeyId, KmsContextBuilder? kmsContext, bool bucketKeyEnabled)
    {
        WithEncryptionKms(kmsKeyId, kmsContext);
        _settings.BucketKeyEnabled = bucketKeyEnabled;
        return this;
    }

    /// <summary>Enabled Server Side Encryption (SSE) with the provided key.</summary>
    public IUpload WithEncryptionCustomerKey(byte[] encryptionKey)
    {
        _settings.SseCustomerAlgorithm = SseCustomerAlgorithm.Aes256;
        _settings.SseCustomerKey = encryptionKey;
        _settings.SseCustomerKeyMd5 = CryptoHelper.Md5Hash(encryptionKey);
        return this;
    }

    public IUpload WithMetadata(MetadataBuilder metadata)
    {
        _settings.Metadata = metadata;
        return this;
    }

    public IUpload WithMetadata(string key, string value)
    {
        _settings.Metadata.Add(key, value);
        return this;
    }

    public IUpload WithStorageClass(StorageClass storageClass)
    {
        _settings.StorageClass = storageClass;
        return this;
    }

    public IUpload WithTag(TagBuilder tags)
    {
        _settings.Tags = tags;
        return this;
    }

    public IUpload WithTag(string key, string value)
    {
        _settings.Tags.Add(key, value);
        return this;
    }

    public IUpload WithAccessControl(ObjectCannedAcl acl)
    {
        _settings.Acl = acl;
        return this;
    }

    public IUpload WithAccessControl(ObjectAclBuilder acl)
    {
        Validator.RequireNotNull(acl);

        _settings.AclGrantRead = acl.ReadObject;
        _settings.AclGrantReadAcp = acl.ReadAcl;
        _settings.AclGrantWriteAcp = acl.WriteAcl;
        _settings.AclGrantFullControl = acl.FullControl;
        return this;
    }

    public IUpload CalculateContentMd5()
    {
        // Defer hashing until marshalling, after content-transforming request wrappers have run.
        _settings.CalculateContentMd5 = true;
        return this;
    }

    public IUpload WithLock(LockMode lockMode, DateTimeOffset retainUntil)
    {
        _settings.LockMode = lockMode;
        _settings.LockRetainUntil = retainUntil;
        return this;
    }

    public IUpload WithLegalHold()
    {
        _settings.LockLegalHold = true;
        return this;
    }

    public IUpload RemoveLegalHold()
    {
        _settings.LockLegalHold = false;
        return this;
    }

    public Task<CompleteMultipartUploadResponse> UploadMultipartAsync(Stream data, CancellationToken token = default) =>
        _multipartTransfer.MultipartUploadAsync(new CreateMultipartUploadRequest(_settings), data, token: token);

    public Task<PutObjectResponse> UploadAsync(Stream? data, CancellationToken token = default) =>
        _objectOperations.PutObjectAsync(new PutObjectRequest(_settings, data), token);

    public async Task<PutObjectResponse> UploadFileAsync(string filePath, CancellationToken token = default)
    {
        using FileStream fs = File.OpenRead(filePath);
        return await UploadAsync(fs, token);
    }

    public async Task<PutObjectResponse> UploadDataAsync(byte[] data, CancellationToken token = default)
    {
        using MemoryStream ms = new MemoryStream(data);
        return await UploadAsync(ms, token);
    }

    public Task<PutObjectResponse> UploadStringAsync(string data, Encoding? encoding = null, CancellationToken token = default)
    {
        encoding ??= Constants.Utf8NoBom;

        return UploadDataAsync(encoding.GetBytes(data), token);
    }

    public IUpload WithWebsiteRedirectLocation(string url)
    {
        _settings.WebsiteRedirectLocation = url;
        return this;
    }
}