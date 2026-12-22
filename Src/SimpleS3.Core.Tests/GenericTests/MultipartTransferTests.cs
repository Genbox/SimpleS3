using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Genbox.SimpleS3.Core.Abstracts.Clients;
using Genbox.SimpleS3.Core.Abstracts.Operations;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Builders;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Fluent;
using Genbox.SimpleS3.Core.Network.Requests.Multipart;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;
using Genbox.SimpleS3.Core.Network.Responses.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class MultipartTransferTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("Usage", "IDISP011", Justification = "Wrapper callbacks are consumed before the awaited upload completes and before test cleanup.")]
    public async Task MultipartUploadDisposesAllWrapperLayers(bool failUpload)
    {
        FakeMultipartApi api = new FakeMultipartApi();
        await using MemoryStream data = new MemoryStream([1, 2, 3]);
        await using TrackingWrapperStream inner = new TrackingWrapperStream(data);
        await using TrackingWrapperStream outer = new TrackingWrapperStream(inner);
        MultipartTransfer transfer = new MultipartTransfer(null!, api, api, [new TestWrapper(_ => inner), new TestWrapper(_ => outer)]);
        InvalidOperationException failure = new InvalidOperationException("Upload failed");

        if (failUpload)
        {
            Exception actual = await Assert.ThrowsAsync<InvalidOperationException>(() => transfer.MultipartUploadAsync("bucket", "key", data,
                onPartResponse: _ => throw failure, token: TestContext.Current.CancellationToken));
            Assert.Same(failure, actual);
        }
        else
            await transfer.MultipartUploadAsync("bucket", "key", data, token: TestContext.Current.CancellationToken);

        Assert.True(inner.Disposed);
        Assert.True(outer.Disposed);
        Assert.True(data.CanRead);
        Assert.Equal(new byte[] { 1, 2, 3 }, api.Parts[1]);
    }

    [Fact]
    [SuppressMessage("Usage", "IDISP011", Justification = "Wrapper callbacks are consumed before the awaited upload completes and before test cleanup.")]
    public async Task MultipartUploadDisposesEarlierWrapperWhenLaterWrapperThrows()
    {
        FakeMultipartApi api = new FakeMultipartApi();
        await using MemoryStream data = new MemoryStream([1]);
        await using TrackingWrapperStream wrapped = new TrackingWrapperStream(data);
        InvalidOperationException failure = new InvalidOperationException("Wrapper failed");
        MultipartTransfer transfer = new MultipartTransfer(null!, api, api, [new TestWrapper(_ => wrapped), new TestWrapper(_ => throw failure)]);

        Exception actual = await Assert.ThrowsAsync<InvalidOperationException>(() => transfer.MultipartUploadAsync("bucket", "key", data, token: TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        Assert.True(wrapped.Disposed);
        Assert.True(data.CanRead);
        Assert.Null(api.CreateRequest);
    }

    [Theory]
    [InlineData(null, 16777216, 16777216)]
    [InlineData(0L, 16777216, 16777216)]
    [InlineData(167772160000L, 16777216, 16777216)]
    [InlineData(167772160001L, 16777216, 16777217)]
    [InlineData(1099511627776L, 16777216, 109951163)]
    public void PartSizeKeepsUploadWithinPartLimit(long? length, int partSize, int expected) => Assert.Equal(expected, MultipartTransfer.GetPartSize(length, partSize));

    [Fact]
    public void ContentTooLargeForBufferedPartsIsRejected() => Assert.Throws<NotSupportedException>(() => MultipartTransfer.GetPartSize(long.MaxValue, 16777216));

    [Fact]
    public async Task MultipartUploadNumbersChunksInSourceOrder()
    {
        FakeMultipartApi multipartApi = new FakeMultipartApi();
        MultipartTransfer transfer = new MultipartTransfer(null!, multipartApi, multipartApi, []);
        byte[] bytes = Enumerable.Range(1, 100).Select(x => (byte)x).ToArray();
        await using NonSeekableDataStream data = new NonSeekableDataStream(bytes);

        await transfer.MultipartUploadAsync("bucket", "object", data, 1, 8, token: TestContext.Current.CancellationToken);

        Assert.Equal(bytes, multipartApi.Parts.OrderBy(x => x.Key).SelectMany(x => x.Value).ToArray());
        Assert.Equal(Enumerable.Range(1, bytes.Length), multipartApi.Parts.Keys.Order());
    }

    [Fact]
    public async Task FluentMultipartUploadPreservesEncryptionAndRedirectOptions()
    {
        FakeMultipartApi multipartApi = new FakeMultipartApi();
        MultipartTransfer transfer = new MultipartTransfer(null!, multipartApi, multipartApi, []);
        Upload upload = new Upload(null!, transfer, "bucket", "object");
        KmsContextBuilder context = new KmsContextBuilder();
        context.AddEntry("purpose", "test");
        upload.WithEncryptionKms("kms-key", context, true);
        upload.WithWebsiteRedirectLocation("/target");
        await using MemoryStream data = new MemoryStream([1]);

        await upload.UploadMultipartAsync(data, TestContext.Current.CancellationToken);

        CreateMultipartUploadRequest request = Assert.IsType<CreateMultipartUploadRequest>(multipartApi.CreateRequest);
        Assert.Equal("kms-key", request.SseKmsKeyId);
        Assert.Equal(context.Build(), request.SseContext.Build());
        Assert.True(request.BucketKeyEnabled);
        Assert.Equal("/target", request.WebsiteRedirectLocation);
    }

    [Fact]
    public async Task MultipartDownloadAsyncStopsSchedulingPartsWhenPartFails()
    {
        FailingObjectClient objectClient = new FailingObjectClient();
        MultipartTransfer transfer = new MultipartTransfer(objectClient, null!, null!, []);

        await using MemoryStream output = new MemoryStream();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (GetObjectResponse response in transfer.MultipartDownloadAsync("bucket", "object", output, 1, 2, token: TestContext.Current.CancellationToken))
                await response.Content.DisposeAsync();
        });

        Assert.True(objectClient.GetPartRequests < 10);
    }

    [Fact]
    [SuppressMessage("Usage", "S2925", Justification = "The synchronous response callback deliberately stays active briefly to expose overlapping callbacks in this serialization regression test.")]
    public async Task MultipartUploadAsyncSerializesPartResponseCallbacks()
    {
        FakeMultipartApi multipartApi = new FakeMultipartApi();
        MultipartTransfer transfer = new MultipartTransfer(null!, multipartApi, multipartApi, []);
        await using NonSeekableDataStream data = new NonSeekableDataStream([1, 2, 3, 4]);
        int activeCallbacks = 0;
        int maxActiveCallbacks = 0;

        CompleteMultipartUploadResponse response = await transfer.MultipartUploadAsync("bucket", "object", data, 1, onPartResponse: _ =>
        {
            int active = Interlocked.Increment(ref activeCallbacks);
            SetMax(ref maxActiveCallbacks, active);

            Thread.Sleep(20);
            Interlocked.Decrement(ref activeCallbacks);
        }, token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        Assert.Equal(1, Volatile.Read(ref maxActiveCallbacks));
    }

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003", Justification = "The test starts the upload, waits for its read signal, and then cancels and observes the upload.")]
    [SuppressMessage("Usage", "CA2025", Justification = "The finally block cancels and awaits the upload before disposing its input stream and cancellation source.")]
    [SuppressMessage("Usage", "IDISP011", Justification = "Wrapper callbacks are consumed before the awaited upload completes and before test cleanup.")]
    public async Task MultipartUploadAsyncPassesCancellationTokenToChunkReads()
    {
        FakeMultipartApi multipartApi = new FakeMultipartApi();
        await using BlockingReadStream data = new BlockingReadStream();
        await using TrackingWrapperStream wrapped = new TrackingWrapperStream(data);
        MultipartTransfer transfer = new MultipartTransfer(null!, multipartApi, multipartApi, [new TestWrapper(_ => wrapped)]);
        using CancellationTokenSource cts = new CancellationTokenSource();

        Task<CompleteMultipartUploadResponse> uploadTask = transfer.MultipartUploadAsync("bucket", "object", data, 1, 1, token: cts.Token);

        try
        {
            await data.ReadStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            await cts.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => uploadTask);
        }

        Assert.True(data.CapturedToken.IsCancellationRequested);
        Assert.True(wrapped.Disposed);
    }

    private sealed class TestWrapper(Func<Stream, Stream> wrap) : IRequestWrapper
    {
        public bool IsSupported(IRequest request) => true;
        public Stream Wrap(Stream input, IRequest request) => wrap(input);
    }

    // Leave-open layers exercise cleanup of every wrapper rather than just the outermost one.
    private sealed class TrackingWrapperStream(Stream inner) : Stream
    {
        public bool Disposed { get; private set; }
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => inner.Flush();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Disposed = true;
            base.Dispose(disposing);
        }
    }

    private static void SetMax(ref int target, int value)
    {
        while (true)
        {
            int current = Volatile.Read(ref target);

            if (current >= value)
                return;

            if (Interlocked.CompareExchange(ref target, value, current) == current)
                return;
        }
    }

    private sealed class FailingObjectClient : IObjectClient
    {
        private int _getPartRequests;

        public int GetPartRequests => Volatile.Read(ref _getPartRequests);
        public Task<UpdateObjectEncryptionResponse> UpdateObjectEncryptionAsync(string bucketName, string objectKey, string kmsKeyArn, Action<UpdateObjectEncryptionRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();

        public Task<HeadObjectResponse> HeadObjectAsync(string bucketName, string objectKey, Action<HeadObjectRequest>? config = null, CancellationToken token = default)
        {
            HeadObjectRequest request = new HeadObjectRequest(bucketName, objectKey);
            config?.Invoke(request);

            return Task.FromResult(new HeadObjectResponse
            {
                ContentLength = 1,
                IsSuccess = true,
                NumberOfParts = request.PartNumber == 1 ? 10 : null
            });
        }

        public async Task<GetObjectResponse> GetObjectAsync(string bucketName, string objectKey, Action<GetObjectRequest>? config = null, CancellationToken token = default)
        {
            GetObjectRequest request = new GetObjectRequest(bucketName, objectKey);
            config?.Invoke(request);
            Interlocked.Increment(ref _getPartRequests);

            if (request.PartNumber == 1)
                throw new InvalidOperationException();

            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new GetObjectResponse();
        }

        public Task<DeleteObjectResponse> DeleteObjectAsync(string bucketName, string objectKey, Action<DeleteObjectRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<DeleteObjectsResponse> DeleteObjectsAsync(string bucketName, IEnumerable<S3DeleteInfo> objectKeys, Action<DeleteObjectsRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<PutObjectResponse> PutObjectAsync(string bucketName, string objectKey, Stream? data, Action<PutObjectRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<ListObjectsResponse> ListObjectsAsync(string bucketName, Action<ListObjectsRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<RestoreObjectResponse> RestoreObjectAsync(string bucketName, string objectKey, Action<RestoreObjectRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<CopyObjectResponse> CopyObjectAsync(string sourceBucketName, string sourceObjectKey, string destinationBucket, string destinationObjectKey, Action<CopyObjectRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<PutObjectAclResponse> PutObjectAclAsync(string bucketName, string objectKey, Action<PutObjectAclRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GetObjectAclResponse> GetObjectAclAsync(string bucketName, string objectKey, Action<GetObjectAclRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GetObjectAttributesResponse> GetObjectAttributesAsync(string bucketName, string objectKey, IEnumerable<ObjectAttribute> objectAttributes, Action<GetObjectAttributesRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GetObjectAnnotationResponse> GetObjectAnnotationAsync(string bucketName, string objectKey, string annotationName, Action<GetObjectAnnotationRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<PutObjectAnnotationResponse> PutObjectAnnotationAsync(string bucketName, string objectKey, string annotationName, Stream content, Action<PutObjectAnnotationRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<DeleteObjectAnnotationResponse> DeleteObjectAnnotationAsync(string bucketName, string objectKey, string annotationName, Action<DeleteObjectAnnotationRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<ListObjectAnnotationsResponse> ListObjectAnnotationsAsync(string bucketName, string objectKey, Action<ListObjectAnnotationsRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GetObjectLegalHoldResponse> GetObjectLegalHoldAsync(string bucketName, string objectKey, Action<GetObjectLegalHoldRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<PutObjectLegalHoldResponse> PutObjectLegalHoldAsync(string bucketName, string objectKey, bool lockStatus, Action<PutObjectLegalHoldRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GetObjectTaggingResponse> GetObjectTaggingAsync(string bucketName, string objectKey, Action<GetObjectTaggingRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<PutObjectTaggingResponse> PutObjectTaggingAsync(string bucketName, string objectKey, IDictionary<string, string> tags, Action<PutObjectTaggingRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<DeleteObjectTaggingResponse> DeleteObjectTaggingAsync(string bucketName, string objectKey, Action<DeleteObjectTaggingRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GetObjectRetentionResponse> GetObjectRetentionAsync(string bucketName, string objectKey, Action<GetObjectRetentionRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<PutObjectRetentionResponse> PutObjectRetentionAsync(string bucketName, string objectKey, LockMode lockMode, DateTimeOffset retainUntil, Action<PutObjectRetentionRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<ListObjectVersionsResponse> ListObjectVersionsAsync(string bucketName, Action<ListObjectVersionsRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
    }

    private sealed class FakeMultipartApi : IMultipartClient, IMultipartOperations
    {
        public ConcurrentDictionary<int, byte[]> Parts { get; } = new ConcurrentDictionary<int, byte[]>();
        public CreateMultipartUploadRequest? CreateRequest { get; private set; }
        public IList<IRequestWrapper> RequestWrappers { get; } = Array.Empty<IRequestWrapper>();
        public IList<IResponseWrapper> ResponseWrappers { get; } = Array.Empty<IResponseWrapper>();
        public Task<CreateMultipartUploadResponse> CreateMultipartUploadAsync(string bucketName, string objectKey, Action<CreateMultipartUploadRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();

        public async Task<UploadPartResponse> UploadPartAsync(string bucketName, string objectKey, int partNumber, string uploadId, Stream content, Action<UploadPartRequest>? config = null, CancellationToken token = default)
        {
            await using MemoryStream copy = new MemoryStream();
            await content.CopyToAsync(copy, token);
            Parts[partNumber] = copy.ToArray();
            await Task.Delay(10, token);

            return new UploadPartResponse
            {
                ETag = "etag-" + partNumber.ToString(NumberFormatInfo.InvariantInfo),
                IsSuccess = true,
                PartNumber = partNumber
            };
        }

        public Task<CompleteMultipartUploadResponse> CompleteMultipartUploadAsync(string bucketName, string objectKey, string uploadId, IEnumerable<S3PartInfo> parts, Action<CompleteMultipartUploadRequest>? config = null, CancellationToken token = default) => Task.FromResult(new CompleteMultipartUploadResponse
        {
            IsSuccess = true
        });

        public Task<UploadPartCopyResponse> UploadPartCopyAsync(string sourceBucketName, string sourceObjectKey, string destinationBucketName, string destinationObjectKey, int partNumber, string uploadId, Action<UploadPartCopyRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();
        public Task<ListPartsResponse> ListPartsAsync(string bucketName, string objectKey, string uploadId, Action<ListPartsRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();

        public Task<AbortMultipartUploadResponse> AbortMultipartUploadAsync(string bucketName, string objectKey, string uploadId, Action<AbortMultipartUploadRequest>? config = null, CancellationToken token = default) => Task.FromResult(new AbortMultipartUploadResponse
        {
            IsSuccess = true
        });

        public Task<ListMultipartUploadsResponse> ListMultipartUploadsAsync(string bucketName, Action<ListMultipartUploadsRequest>? config = null, CancellationToken token = default) => throw new NotSupportedException();

        public Task<CreateMultipartUploadResponse> CreateMultipartUploadAsync(CreateMultipartUploadRequest request, CancellationToken token = default)
        {
            CreateRequest = request;
            return Task.FromResult(new CreateMultipartUploadResponse
            {
                IsSuccess = true,
                UploadId = "upload-id"
            });
        }

        public Task<UploadPartResponse> UploadPartAsync(UploadPartRequest request, CancellationToken token = default) => throw new NotSupportedException();
        public Task<UploadPartCopyResponse> UploadPartCopyAsync(UploadPartCopyRequest request, CancellationToken token = default) => throw new NotSupportedException();
        public Task<ListPartsResponse> ListPartsAsync(ListPartsRequest request, CancellationToken token = default) => throw new NotSupportedException();
        public Task<CompleteMultipartUploadResponse> CompleteMultipartUploadAsync(CompleteMultipartUploadRequest request, CancellationToken token = default) => throw new NotSupportedException();
        public Task<AbortMultipartUploadResponse> AbortMultipartUploadAsync(AbortMultipartUploadRequest request, CancellationToken token = default) => throw new NotSupportedException();
        public Task<ListMultipartUploadsResponse> ListMultipartUploadsAsync(ListMultipartUploadsRequest request, CancellationToken token = default) => throw new NotSupportedException();
    }

    private sealed class NonSeekableDataStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new MemoryStream(data);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() {}
    }

    private sealed class BlockingReadStream : Stream
    {
        public TaskCompletionSource ReadStarted { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken CapturedToken { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            CapturedToken = cancellationToken;
            ReadStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            CapturedToken = cancellationToken;
            ReadStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() {}
    }
}