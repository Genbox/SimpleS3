using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Common.Exceptions;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Multipart;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class MultipartUploadWireTests
{
    private const int PartSize = 5 * 1024 * 1024;

    [Theory]
    [InlineData(false, false, ChecksumType.Composite)]
    [InlineData(true, false, ChecksumType.FullObject)]
    [InlineData(false, true, ChecksumType.FullObject)]
    public async Task EmptyInputUploadsOneEmptyFinalPart(bool nonSeekable, bool atEnd, ChecksumType type)
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(driver);
        byte[] bytes = atEnd ? [1] : [];
        await using MemoryStream data = nonSeekable ? new NonSeekableMemoryStream(bytes) : new MemoryStream(bytes);
        if (atEnd)
            data.Position = data.Length;
        ChecksumAlgorithm algorithm = type == ChecksumType.Composite ? ChecksumAlgorithm.Sha256 : ChecksumAlgorithm.Crc32;
        string checksumHeader = type == ChecksumType.Composite ? "x-amz-checksum-sha256" : "x-amz-checksum-crc32";

        CompleteMultipartUploadResponse response = await client.MultipartUploadAsync("bucket", "key", data, config: req =>
        {
            req.ChecksumAlgorithm = algorithm;
            req.ChecksumType = type;
        }, token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        RecordedRequest part = Assert.Single(driver.Requests, x => x.Type == typeof(UploadPartRequest));
        Assert.Equal(1, part.PartNumber);
        Assert.Equal("0", part.Headers["x-amz-decoded-content-length"]);
        Assert.Equal(Convert.ToBase64String(Hash(algorithm, [])), part.Headers[checksumHeader]);
        RecordedRequest completion = Assert.Single(driver.Requests, x => x.Type == typeof(CompleteMultipartUploadRequest));
        XElement completedPart = Assert.Single(XElement.Parse(completion.Body!).Elements("Part"));
        Assert.Equal("1", completedPart.Element("PartNumber")!.Value);
        if (type == ChecksumType.FullObject)
            Assert.Equal(part.Headers[checksumHeader], completion.Headers[checksumHeader]);
        Assert.DoesNotContain(driver.Requests, x => x.Type == typeof(AbortMultipartUploadRequest));
    }

    [Theory]
    [InlineData(ChecksumAlgorithm.Sha256, ChecksumType.Composite, "sha256", "SHA256", "COMPOSITE")]
    [InlineData(ChecksumAlgorithm.Crc32, ChecksumType.FullObject, "crc32", "CRC32", "FULL_OBJECT")]
    public async Task UploadCarriesChecksumsAndPayerThroughAllRequests(ChecksumAlgorithm algorithm, ChecksumType type, string headerSuffix, string xmlSuffix, string wireType)
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(driver);
        byte[] bytes = new byte[PartSize + 3];
        bytes[0] = 1;
        bytes[PartSize] = 2;
        bytes[^1] = 3;
        await using NonSeekableMemoryStream data = new NonSeekableMemoryStream(bytes);

        await client.MultipartUploadAsync("bucket", "key", data, PartSize, 2, req =>
        {
            req.ChecksumAlgorithm = algorithm;
            req.ChecksumType = type;
            req.RequestPayer = Payer.Requester;
            req.ExpectedBucketOwner = "owner";
        }, token: TestContext.Current.CancellationToken);

        string checksumHeader = "x-amz-checksum-" + headerSuffix;
        Assert.All(driver.Requests, request =>
        {
            Assert.Equal("requester", request.Headers["x-amz-request-payer"]);
            Assert.Equal("owner", request.Headers["x-amz-expected-bucket-owner"]);
        });
        RecordedRequest[] parts = driver.Requests.Where(x => x.Type == typeof(UploadPartRequest)).OrderBy(x => x.PartNumber).ToArray();
        Assert.Equal(2, parts.Length);
        Assert.Equal(Convert.ToBase64String(Hash(algorithm, bytes.AsSpan(0, PartSize))), parts[0].Headers[checksumHeader]);
        Assert.Equal(Convert.ToBase64String(Hash(algorithm, bytes.AsSpan(PartSize))), parts[1].Headers[checksumHeader]);

        RecordedRequest completion = Assert.Single(driver.Requests, x => x.Type == typeof(CompleteMultipartUploadRequest));
        Assert.Equal(wireType, completion.Headers["x-amz-checksum-type"]);
        XElement[] completedParts = XElement.Parse(completion.Body!).Elements("Part").ToArray();
        Assert.Equal(2, completedParts.Length);
        for (int i = 0; i < parts.Length; i++)
            Assert.Equal(parts[i].Headers[checksumHeader], completedParts[i].Element("Checksum" + xmlSuffix)!.Value);

        if (type == ChecksumType.FullObject)
            Assert.Equal(Convert.ToBase64String(Hash(algorithm, bytes)), completion.Headers[checksumHeader]);
        else
            Assert.False(completion.Headers.ContainsKey(checksumHeader));
    }

    [Fact]
    public async Task FailedUploadForwardsPayerToAbort()
    {
        RecordingDriver driver = new RecordingDriver { FailPart = true };
        using GenericS3Client client = CreateClient(driver);
        await using MemoryStream data = new MemoryStream([1]);

        await Assert.ThrowsAsync<S3RequestException>(() => client.MultipartUploadAsync("bucket", "key", data, config: req =>
        {
            req.RequestPayer = Payer.Requester;
            req.ExpectedBucketOwner = "owner";
        }, token: TestContext.Current.CancellationToken));

        RecordedRequest abort = Assert.Single(driver.Requests, x => x.Type == typeof(AbortMultipartUploadRequest));
        Assert.Equal("requester", abort.Headers["x-amz-request-payer"]);
        Assert.Equal("owner", abort.Headers["x-amz-expected-bucket-owner"]);
    }

    [Fact]
    public async Task CancellationAfterInitiationBodyAbortsCreatedUpload()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var driver = new RecordingDriver { CancelAfterInitiation = cancellation };
        using GenericS3Client client = CreateClient(driver);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.MultipartUploadAsync("bucket", "key", Stream.Null, token: cancellation.Token));

        Assert.Collection(driver.Requests,
            request => Assert.Equal(typeof(CreateMultipartUploadRequest), request.Type),
            request => Assert.Equal(typeof(AbortMultipartUploadRequest), request.Type));
    }

    private sealed class CancelAfterCopyStream(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            await base.CopyToAsync(destination, bufferSize, cancellationToken);
            await cancellation.CancelAsync();
        }
    }

    private static byte[] Hash(ChecksumAlgorithm algorithm, ReadOnlySpan<byte> bytes)
    {
        if (algorithm == ChecksumAlgorithm.Sha256)
            return SHA256.HashData(bytes);

        byte[] checksum = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(checksum, Crc32.HashToUInt32(bytes));
        return checksum;
    }

    [Theory]
    [InlineData(LockMode.Governance, null)]
    [InlineData(LockMode.Unknown, true)]
    [InlineData(LockMode.Unknown, false)]
    public async Task PartsOfLockedUploadsCarryContentMd5(LockMode mode, bool? legalHold)
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(driver);
        byte[] bytes = [1, 2, 3];
        await using MemoryStream data = new MemoryStream(bytes);

        await client.MultipartUploadAsync("bucket", "key", data, config: req =>
        {
            req.LockMode = mode;
            req.LockRetainUntil = mode == LockMode.Unknown ? null : DateTimeOffset.UtcNow.AddDays(1);
            req.LockLegalHold = legalHold;
        }, token: TestContext.Current.CancellationToken);

        RecordedRequest part = Assert.Single(driver.Requests, x => x.Type == typeof(UploadPartRequest));
        Assert.Equal(Convert.ToBase64String(CryptoHelper.Md5Hash(bytes)), part.Headers["content-md5"]);
    }

    private static GenericS3Client CreateClient(INetworkDriver driver)
    {
        GenericS3Config config = new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region");
        return new GenericS3Client(config, driver);
    }

    private sealed class NonSeekableMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed record RecordedRequest(Type Type, IReadOnlyDictionary<string, string> Headers, int? PartNumber, string? Body);

    private sealed class RecordingDriver : INetworkDriver
    {
        public ConcurrentQueue<RecordedRequest> Requests { get; } = new ConcurrentQueue<RecordedRequest>();
        public bool FailPart { get; init; }
        public CancellationTokenSource? CancelAfterInitiation { get; init; }

        [SuppressMessage("Usage", "IDISP001", Justification = "The response owns the stream through ContentStream.")]
        [SuppressMessage("Usage", "IDISP004", Justification = "The returned ContentStream owns the response body.")]
        [SuppressMessage("Usage", "IDISP007", Justification = "Like the HTTP driver, the test transport owns the prepared request stream.")]
        public async Task<HttpResponse> SendRequestAsync<T>(IRequest request, string url, Stream? requestStream, CancellationToken token = default) where T : IResponse
        {
            string body = string.Empty;
            string? completionBody = null;
            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int status = 200;
            if (request is CreateMultipartUploadRequest)
                body = "<InitiateMultipartUploadResult><Bucket>bucket</Bucket><Key>key</Key><UploadId>upload</UploadId></InitiateMultipartUploadResult>";
            else if (request is UploadPartRequest)
            {
                headers["ETag"] = "\"etag\"";
                foreach (KeyValuePair<string, string> header in request.Headers.Where(x => x.Key.StartsWith("x-amz-checksum-", StringComparison.Ordinal)))
                    headers[header.Key] = header.Value;
                if (FailPart)
                {
                    status = 403;
                    body = "<Error><Code>AccessDenied</Code><Message>Denied</Message></Error>";
                }
            }
            else if (request is CompleteMultipartUploadRequest)
            {
                using StreamReader reader = new StreamReader(requestStream!, leaveOpen: true);
                completionBody = await reader.ReadToEndAsync(token);
                body = "<CompleteMultipartUploadResult><ETag>etag</ETag></CompleteMultipartUploadResult>";
            }

            Requests.Enqueue(new RecordedRequest(request.GetType(), new Dictionary<string, string>(request.Headers, StringComparer.OrdinalIgnoreCase), (request as UploadPartRequest)?.PartNumber, completionBody));
            if (requestStream != null)
                await requestStream.DisposeAsync();
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            MemoryStream stream = request is CreateMultipartUploadRequest && CancelAfterInitiation != null
                ? new CancelAfterCopyStream(bytes, CancelAfterInitiation)
                : new MemoryStream(bytes);
            return new HttpResponse(new ContentStream(stream, bytes.Length), headers, status);
        }
    }
}