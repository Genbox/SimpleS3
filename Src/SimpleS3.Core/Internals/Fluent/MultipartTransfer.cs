using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using Genbox.SimpleS3.Core.Abstracts.Clients;
using Genbox.SimpleS3.Core.Abstracts.Operations;
using Genbox.SimpleS3.Core.Abstracts.Transfer;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Common.Exceptions;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Authentication;
using Genbox.SimpleS3.Core.Internals.Extensions;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Internals.Network;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;
using Genbox.SimpleS3.Core.Network.Requests.Multipart;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;
using Genbox.SimpleS3.Core.Network.Responses.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Internals.Fluent;

internal class MultipartTransfer(IObjectClient objectClient, IMultipartClient multipartClient, IMultipartOperations multipartOperations, IEnumerable<IRequestWrapper> requestWrappers) : IMultipartTransfer
{
    private const int MaxParts = 10_000;

    public IAsyncEnumerable<GetObjectResponse> MultipartDownloadAsync(string bucketName, string objectKey, Stream output, int bufferSize = 16777216, int numParallelParts = 4, Action<GetObjectRequest>? config = null, CancellationToken token = default)
    {
        Validator.RequireNotNull(output);
        if (bufferSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(bufferSize), "Buffer size must be greater than zero.");

        if (numParallelParts <= 0)
            throw new ArgumentOutOfRangeException(nameof(numParallelParts), "Number of parallel parts must be greater than zero.");

        return MultipartDownloadCoreAsync(bucketName, objectKey, output, bufferSize, numParallelParts, config, token);
    }

    public Task<CompleteMultipartUploadResponse> MultipartUploadAsync(string bucketName, string objectKey, Stream data, int partSize = 16777216, int numParallelParts = 4, Action<CreateMultipartUploadRequest>? config = null, Action<UploadPartResponse>? onPartResponse = null, CancellationToken token = default)
    {
        CreateMultipartUploadRequest req = new CreateMultipartUploadRequest(bucketName, objectKey);
        config?.Invoke(req);

        return MultipartUploadAsync(req, data, partSize, numParallelParts, onPartResponse, token);
    }

    public async Task<CompleteMultipartUploadResponse> MultipartUploadAsync(CreateMultipartUploadRequest req, Stream data, int partSize = 16777216, int numParallelParts = 4, Action<UploadPartResponse>? onPartResponse = null, CancellationToken token = default)
    {
        Validator.RequireNotNull(req);
        Validator.RequireNotNull(data);
        if (partSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(partSize), "Part size must be greater than zero.");

        if (numParallelParts <= 0)
            throw new ArgumentOutOfRangeException(nameof(numParallelParts), "Number of parallel parts must be greater than zero.");

        if (data.CanSeek && data.Length - data.Position > partSize && partSize < 5 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(partSize), "S3 multipart upload parts must be at least 5 MiB except for the final part.");

        long? length = data.CanSeek ? data.Length - data.Position : null;
        using var streams = new RequestStreams(data);
        string bucket = req.BucketName;
        string objectKey = req.ObjectKey;

        byte[]? encryptionKey = null;
        string? uploadId = null;
        bool completed = false;

        try
        {
            data = streams.Wrap(data, req, requestWrappers);
            partSize = GetPartSize(data.CanSeek ? data.Length - data.Position : length, partSize);

            bool fullObjectChecksum = req.ChecksumType == ChecksumType.FullObject || (req.ChecksumType == ChecksumType.Unknown && req.ChecksumAlgorithm == ChecksumAlgorithm.Crc64Nvme);
            using HashAlgorithm? objectChecksum = fullObjectChecksum && req.ChecksumAlgorithm != ChecksumAlgorithm.Unknown ? ChecksumHashAlgorithm.Create(req.ChecksumAlgorithm) : null;

            encryptionKey = CopyHelper.CopyWithNull(req.SseCustomerKey);

            CreateMultipartUploadResponse initResp = await multipartOperations.CreateMultipartUploadAsync(req, token);

            if (!initResp.IsSuccess)
                throw new S3RequestException(initResp, "CreateMultipartUploadRequest was unsuccessful");

            uploadId = initResp.UploadId;
            token.ThrowIfCancellationRequested();

            IAsyncEnumerable<(int PartNumber, ArraySegment<byte> Bytes)> chunks = ReadChunksAsync(data, partSize, objectChecksum, token);

            object onPartResponseLock = new object();

            IEnumerable<UploadPartResponse> responses = await ParallelHelper.ExecuteAsync(chunks, async (chunk, innerToken) =>
            {
                (int currentPartNumber, ArraySegment<byte> bytes) = chunk;
                byte[]? contentMd5 = req.CalculateContentMd5 ? CryptoHelper.Md5Hash(bytes.Array!, bytes.Offset, bytes.Count) : null;
                byte[]? checksum = null;
                if (req.ChecksumAlgorithm != ChecksumAlgorithm.Unknown)
                {
                    using HashAlgorithm algorithm = ChecksumHashAlgorithm.Create(req.ChecksumAlgorithm);
                    checksum = algorithm.ComputeHash(bytes.Array!, bytes.Offset, bytes.Count);
                }

                using MemoryStream ms = new MemoryStream(bytes.Array!, 0, bytes.Count);
                UploadPartResponse resp = await multipartClient.UploadPartAsync(bucket, objectKey, currentPartNumber, initResp.UploadId, ms, uploadPart =>
                {
                    uploadPart.ContentMd5 = contentMd5;
                    uploadPart.ChecksumAlgorithm = req.ChecksumAlgorithm;
                    uploadPart.Checksum = checksum;
                    CopyAccess(req, uploadPart);
                    CopyEncryption(req, encryptionKey, uploadPart);
                }, innerToken);

                if (!resp.IsSuccess)
                    throw new S3RequestException(resp, "UploadPartRequest was unsuccessful");

                if (string.IsNullOrEmpty(resp.ETag))
                    throw new S3RequestException(resp, "UploadPartResponse did not include an ETag");

                if (onPartResponse != null)
                {
                    lock (onPartResponseLock)
                        onPartResponse(resp);
                }

                return resp;
            }, numParallelParts, token);

            CompleteMultipartUploadResponse completeResp = await multipartClient.CompleteMultipartUploadAsync(bucket, objectKey, initResp.UploadId, responses.Select(x => new S3PartInfo(x.ETag, x.PartNumber, x.Checksum, x.ChecksumAlgorithm)).OrderBy(x => x.PartNumber), complete =>
            {
                complete.ChecksumType = req.ChecksumType;
                complete.ChecksumAlgorithm = req.ChecksumAlgorithm;
                complete.Checksum = objectChecksum?.Hash;
                CopyAccess(req, complete);
                CopyEncryption(req, encryptionKey, complete);
            }, token);
            completed = completeResp.IsSuccess;

            return completeResp;
        }
        finally
        {
            if (!completed && uploadId != null)
            {
                try
                {
                    await multipartClient.AbortMultipartUploadAsync(bucket, objectKey, uploadId, abort => CopyAccess(req, abort), CancellationToken.None);
                }
                catch
                {
                    // Preserve the original upload failure.
                }
            }

            if (encryptionKey != null)
                Array.Clear(encryptionKey, 0, encryptionKey.Length);

            req.ClearSensitiveMaterial();
        }
    }

    [SuppressMessage("Usage", "S4456", Justification = "Configuration is evaluated per enumeration so sensitive settings can be cleared in the iterator's finally block.")]
    private async IAsyncEnumerable<GetObjectResponse> MultipartDownloadCoreAsync(string bucketName, string objectKey, Stream output, int bufferSize, int numParallelParts, Action<GetObjectRequest>? config, [EnumeratorCancellation]CancellationToken token)
    {
        GetObjectRequest settings = new GetObjectRequest(bucketName, objectKey);

        try
        {
            config?.Invoke(settings);
            if (settings.Range.HasData() || settings.PartNumber != null)
                throw new ArgumentException("Multipart downloads control Range and PartNumber.", nameof(config));

            await foreach (GetObjectResponse response in DownloadConfiguredAsync(bucketName, objectKey, output, bufferSize, numParallelParts, settings, config, token))
                yield return response;
        }
        finally
        {
            settings.ClearSensitiveMaterial();
        }
    }

    [SuppressMessage("Usage", "S4456", Justification = "The seek requirement depends on metadata obtained asynchronously during enumeration.")]
    private async IAsyncEnumerable<GetObjectResponse> DownloadConfiguredAsync(string bucketName, string objectKey, Stream output, int bufferSize, int numParallelParts, GetObjectRequest settings, Action<GetObjectRequest>? config, [EnumeratorCancellation]CancellationToken token)
    {
        long initialPosition = output.CanSeek ? output.Position : 0;

        //Use a HEAD request on the object key to determine if the file was originally uploaded with multipart
        HeadObjectResponse headResp = await objectClient.HeadObjectAsync(bucketName, objectKey, req => ConfigureHead(req, 1), token);
        if (!headResp.IsSuccess)
            throw new S3RequestException(headResp);

        string? versionId = settings.VersionId ?? headResp.VersionId;
        string? etag = string.IsNullOrEmpty(versionId) || versionId == "null" ? headResp.ETag : null;

        void PinObject(HeadObjectRequest request)
        {
            request.VersionId = versionId;
            if (!string.IsNullOrEmpty(etag))
                request.IfETagMatch.Set(etag);
        }

        void ConfigureGet(GetObjectRequest request)
        {
            int? partNumber = request.PartNumber;
            config?.Invoke(request);
            PinObject(request);
            request.PartNumber = partNumber;
        }

        void ConfigureHead(HeadObjectRequest request, int partNumber)
        {
            request.PartNumber = partNumber;
            request.VersionId = settings.VersionId;
            request.ExpectedBucketOwner = settings.ExpectedBucketOwner;
            request.RequestPayer = settings.RequestPayer;
            request.SseCustomerAlgorithm = settings.SseCustomerAlgorithm;
            request.SseCustomerKey = settings.SseCustomerKey;
            request.SseCustomerKeyMd5 = settings.SseCustomerKeyMd5;
            request.EnableChecksum = settings.EnableChecksum;
            request.IfModifiedSince = settings.IfModifiedSince;
            request.IfUnmodifiedSince = settings.IfUnmodifiedSince;
            if (settings.IfETagMatch.HasData())
                request.IfETagMatch.Set(settings.IfETagMatch.Build());
            if (settings.IfETagNotMatch.HasData())
                request.IfETagNotMatch.Set(settings.IfETagNotMatch.Build());
        }

        if (headResp.NumberOfParts == null)
        {
            GetObjectResponse getResp = await objectClient.GetObjectAsync(bucketName, objectKey, ConfigureGet, token);

            if (!getResp.IsSuccess)
                throw new S3RequestException(getResp);

            try
            {
                await getResp.Content.CopyToAsync(output, 81920, token);
            }
            catch
            {
#pragma warning disable IDISP007 // The response owns the content stream and this failed transfer must release it.
                getResp.Content.Dispose();
#pragma warning restore IDISP007
                throw;
            }

            yield return getResp;
        }
        else
        {
            if (!output.CanSeek)
                throw new ArgumentException("Multipart downloads require a seekable output stream.", nameof(output));

            int parts = headResp.NumberOfParts.Value;
            long[] partOffsets = new long[parts];
            partOffsets[0] = initialPosition;
            long nextOffset = initialPosition + headResp.ContentLength;

            for (int i = 2; i <= parts; i++)
            {
                partOffsets[i - 1] = nextOffset;
                HeadObjectResponse partHeadResp = await objectClient.HeadObjectAsync(bucketName, objectKey, req =>
                {
                    ConfigureHead(req, i);
                    PinObject(req);
                }, token);
                if (!partHeadResp.IsSuccess)
                    throw new S3RequestException(partHeadResp);
                nextOffset += partHeadResp.ContentLength;
            }

            CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            SemaphoreSlim semaphore = new SemaphoreSlim(numParallelParts);
            SemaphoreSlim writeLock = new SemaphoreSlim(1, 1);
            List<Task<GetObjectResponse>> tasks = new List<Task<GetObjectResponse>>(parts);
            ExceptionDispatchInfo? firstFailure = null;

            try
            {
                for (int i = 1; i <= parts; i++)
                {
                    try
                    {
                        await semaphore.WaitAsync(cancellation.Token);
                    }
                    catch (OperationCanceledException) when (firstFailure != null)
                    {
                        firstFailure.Throw();
                        throw;
                    }

                    // The finally block awaits every task before disposing these captured synchronization objects.
#pragma warning disable CA2025
                    tasks.Add(DownloadPartAsync(bucketName, objectKey, output, partOffsets[i - 1], i, bufferSize, semaphore, writeLock, ConfigureGet, cancellation, ex => Interlocked.CompareExchange(ref firstFailure, ExceptionDispatchInfo.Capture(ex), null)));
#pragma warning restore CA2025
                }

                foreach (Task<GetObjectResponse> task in tasks)
                {
                    GetObjectResponse response;

                    try
                    {
                        response = await task;
                    }
                    catch (OperationCanceledException) when (firstFailure != null)
                    {
                        firstFailure.Throw();
                        throw;
                    }

                    yield return response;
                }

                // The last writer may be an earlier part. Match sequential-copy positioning
                // so subsequent writes append after the downloaded object.
                output.Seek(nextOffset, SeekOrigin.Begin);
            }
            finally
            {
                cancellation.Cancel();

                foreach (Task<GetObjectResponse> task in tasks)
                {
                    try
                    {
                        await task;
                    }
                    catch
                    {
                        // Preserve the original cancellation or download failure.
                    }
                }

                writeLock.Dispose();
                semaphore.Dispose();
                cancellation.Dispose();
            }
        }
    }

    private async Task<GetObjectResponse> DownloadPartAsync(string bucketName, string objectKey, Stream output, long offset, int partNumber, int bufferSize, SemaphoreSlim semaphore, SemaphoreSlim writeLock, Action<GetObjectRequest>? config, CancellationTokenSource cancellation, Action<Exception> onFailure)
    {
        CancellationToken token = cancellation.Token;

        try
        {
            GetObjectResponse getResp = await objectClient.GetObjectAsync(bucketName, objectKey, req =>
            {
                req.PartNumber = partNumber;
                config?.Invoke(req);
            }, token);

#pragma warning disable IDISP007 // The response owns the content stream and the completed part is no longer exposed to callers.
            using (getResp.Content)
#pragma warning restore IDISP007
            {
                if (!getResp.IsSuccess)
                    throw new S3RequestException(getResp);

                byte[] buffer = new byte[bufferSize];

                while (true)
                {
                    int read = await getResp.Content.ReadUpToAsync(buffer, 0, bufferSize, token);

                    if (read > 0)
                    {
                        await writeLock.WaitAsync(token);

                        try
                        {
                            output.Seek(offset, SeekOrigin.Begin);
                            await output.WriteAsync(buffer, 0, read, token);
                            offset += read;
                        }
                        finally
                        {
                            writeLock.Release();
                        }
                    }
                    else
                        break;
                }
            }

            return getResp;
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested || ex is not OperationCanceledException)
                onFailure(ex);

            cancellation.Cancel();
            throw;
        }
        finally
        {
            semaphore.Release();
        }
    }

    private static void CopyAccess<T>(CreateMultipartUploadRequest source, T target) where T : IHasRequestPayer, IHasExpectedBucketOwner
    {
        target.RequestPayer = source.RequestPayer;
        target.ExpectedBucketOwner = source.ExpectedBucketOwner;
    }

    // Sending a request clears its key, so the later requests use the copy taken before initiation.
    private static void CopyEncryption(CreateMultipartUploadRequest source, byte[]? key, IHasSseCustomerKey target)
    {
        target.SseCustomerAlgorithm = source.SseCustomerAlgorithm;
        target.SseCustomerKey = key;
        target.SseCustomerKeyMd5 = source.SseCustomerKeyMd5;
    }

    /// <summary>Raises the part size when the content would otherwise need more parts than S3 allows.</summary>
    internal static int GetPartSize(long? length, int partSize)
    {
        if (length == null)
            return partSize;

        long required = Math.DivRem(length.Value, MaxParts, out long remainder);
        if (remainder != 0)
            required++;

        // Each part is buffered in one array, which cannot be larger than this.
        if (required > 0x7FFFFFC7)
            throw new NotSupportedException($"Content of {length.Value.ToString(NumberFormatInfo.InvariantInfo)} bytes cannot be uploaded in {MaxParts.ToString(NumberFormatInfo.InvariantInfo)} parts.");

        return Math.Max(partSize, (int)required);
    }

    private static async IAsyncEnumerable<(int PartNumber, ArraySegment<byte> Bytes)> ReadChunksAsync(Stream data, int chunkSize, HashAlgorithm? objectChecksum, [EnumeratorCancellation]CancellationToken token = default)
    {
        int partNumber = 0;

        while (true)
        {
            byte[] chunkData = new byte[chunkSize];
            int read = await data.ReadUpToAsync(chunkData, 0, chunkData.Length, token);

            if (read == 0)
            {
                // S3 requires at least one part, but permits an empty final part.
                if (partNumber == 0)
                    yield return (1, new ArraySegment<byte>(chunkData, 0, 0));
                break;
            }

            objectChecksum?.TransformBlock(chunkData, 0, read, null, 0);
            yield return (++partNumber, new ArraySegment<byte>(chunkData, 0, read));
        }

        objectChecksum?.TransformFinalBlock([], 0, 0);
    }
}