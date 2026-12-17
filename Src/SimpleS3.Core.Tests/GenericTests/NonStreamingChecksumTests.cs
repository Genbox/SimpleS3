using System.Security.Cryptography;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class NonStreamingChecksumTests
{
    [Theory]
    [InlineData(SignatureMode.Unsigned, false)]
    [InlineData(SignatureMode.FullSignature, false)]
    [InlineData(SignatureMode.Unsigned, true)]
    [InlineData(SignatureMode.FullSignature, true)]
    public async Task ObjectAndPartUploadsHashRemainingContentBeforeSigning(SignatureMode mode, bool part)
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(mode, driver);
        await using MemoryStream content = new MemoryStream([0, 1, 2, 3]);
        content.Position = 2;

        if (part)
            await client.UploadPartAsync("bucket", "key", 1, "upload-id", content, req => req.ChecksumAlgorithm = ChecksumAlgorithm.Sha256, TestContext.Current.CancellationToken);
        else
            await client.PutObjectAsync("bucket", "key", content, req => req.ChecksumAlgorithm = ChecksumAlgorithm.Sha256, TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 2, 3 }, driver.Body);
        Assert.Equal(Convert.ToBase64String(SHA256.HashData([2, 3])), driver.Headers!["x-amz-checksum-sha256"]);
        Assert.Equal("SHA256", driver.Headers["x-amz-sdk-checksum-algorithm"]);
        Assert.Contains("x-amz-checksum-sha256", driver.Headers["authorization"], StringComparison.Ordinal);
        Assert.False(driver.Headers.ContainsKey("x-amz-trailer"));
    }

    [Fact]
    public async Task ExplicitChecksumSupportsUnsignedForwardOnlyContent()
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(SignatureMode.Unsigned, driver);
        byte[] bytes = [1, 2, 3];
        byte[] checksum = SHA256.HashData(bytes);
        await using NonSeekableMemoryStream content = new NonSeekableMemoryStream(bytes);

        await client.PutObjectAsync("bucket", "key", content, req =>
        {
            req.ChecksumAlgorithm = ChecksumAlgorithm.Sha256;
            req.Checksum = checksum;
        }, TestContext.Current.CancellationToken);

        Assert.Equal(Convert.ToBase64String(checksum), driver.Headers!["x-amz-checksum-sha256"]);
        Assert.Equal(bytes, driver.Body);
    }

    [Theory]
    [InlineData(SignatureMode.Unsigned)]
    [InlineData(SignatureMode.FullSignature)]
    public async Task AutomaticChecksumRejectsForwardOnlyContentBeforeReading(SignatureMode mode)
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(mode, driver);
        await using NonSeekableMemoryStream content = new NonSeekableMemoryStream([1, 2, 3]);

        NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => client.PutObjectAsync("bucket", "key", content, req => req.ChecksumAlgorithm = ChecksumAlgorithm.Sha256, TestContext.Current.CancellationToken));

        Assert.Contains("precalculated Checksum", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, content.Position);
        Assert.True(content.CanRead);
        Assert.Null(driver.Headers);
    }

    [Theory]
    [InlineData(SignatureMode.Unsigned)]
    [InlineData(SignatureMode.FullSignature)]
    public async Task NullContentGetsEmptyObjectChecksum(SignatureMode mode)
    {
        RecordingDriver driver = new RecordingDriver();
        using GenericS3Client client = CreateClient(mode, driver);

        await client.PutObjectAsync("bucket", "key", null, req => req.ChecksumAlgorithm = ChecksumAlgorithm.Sha256, TestContext.Current.CancellationToken);

        Assert.Equal(Convert.ToBase64String(SHA256.HashData([])), driver.Headers!["x-amz-checksum-sha256"]);
        Assert.Empty(driver.Body!);
    }

    private static GenericS3Client CreateClient(SignatureMode mode, INetworkDriver driver) => new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region") { PayloadSignatureMode = mode }, driver);

    private sealed class NonSeekableMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class RecordingDriver : INetworkDriver
    {
        public IReadOnlyDictionary<string, string>? Headers { get; private set; }
        public byte[]? Body { get; private set; }

        public async Task<HttpResponse> SendRequestAsync<T>(IRequest request, string url, Stream? requestStream, CancellationToken token = default) where T : IResponse
        {
            Headers = new Dictionary<string, string>(request.Headers, StringComparer.OrdinalIgnoreCase);
            await using MemoryStream body = new MemoryStream();
            if (requestStream != null)
                await requestStream.CopyToAsync(body, token);
            Body = body.ToArray();
            return new HttpResponse(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["etag"] = "\"etag\"" }, 200);
        }
    }
}