using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Internals.Fluent;
using Genbox.SimpleS3.Core.Internals.Network;
using Genbox.SimpleS3.Core.Internals.Operations;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class FluentUploadTests
{
    [Fact]
    public async Task RepeatedCustomerEncryptedUploadsPreserveFluentSettings()
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        GenericS3Config config = new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region");
        using GenericS3Client client = new GenericS3Client(config, driver);
        byte[] key = Enumerable.Range(0, 32).Select(x => (byte)x).ToArray();
        IUpload upload = client.CreateUpload("bucket", "key")
                               .WithEncryptionCustomerKey(key)
                               .WithContentType("text/plain")
                               .WithMetadata("note", "retained")
                               .WithTag("tag", "value")
                               .WithWebsiteRedirectLocation("/target")
                               .CalculateContentMd5();

        for (int i = 0; i < 2; i++)
        {
            await upload.UploadDataAsync([(byte)i], TestContext.Current.CancellationToken);

            Assert.Equal(Convert.ToBase64String(key), driver.LastHeaders!["x-amz-server-side-encryption-customer-key"]);
            Assert.Equal("text/plain", driver.LastHeaders["content-type"]);
            Assert.Equal("retained", driver.LastHeaders["x-amz-meta-note"]);
            Assert.Equal("tag=value", driver.LastHeaders["x-amz-tagging"]);
            Assert.Equal("/target", driver.LastHeaders["x-amz-website-redirect-location"]);
            Assert.Equal(Convert.ToBase64String(CryptoHelper.Md5Hash([(byte)i])), driver.LastHeaders["content-md5"]);
        }

        Assert.Equal(Enumerable.Range(0, 32).Select(x => (byte)x), key);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LegalHoldUploadCarriesContentMd5(bool legalHold)
    {
        byte[] data = [1, 2, 3, 4];
        NullNetworkDriver driver = new NullNetworkDriver();
        using GenericS3Client client = new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), driver);
        IUpload upload = client.CreateUpload("bucket", "object");
        upload = legalHold ? upload.WithLegalHold() : upload.RemoveLegalHold();

        await upload.UploadDataAsync(data, TestContext.Current.CancellationToken);

        Assert.Equal(legalHold ? "ON" : "OFF", driver.LastHeaders!["x-amz-object-lock-legal-hold"]);
        Assert.Equal(Convert.ToBase64String(CryptoHelper.Md5Hash(data)), driver.LastHeaders["content-md5"]);
    }

    [Fact]
    [SuppressMessage("Usage", "SS059", Justification = "MemoryStream has no asynchronous cleanup.")]
    public async Task CalculateContentMd5HashesRemainingStreamAndRestoresPosition()
    {
        byte[] data = [1, 2, 3, 4];
        using MemoryStream content = new MemoryStream(data);
        content.Position = 2;
        RecordingRequestHandler handler = new RecordingRequestHandler();
        ObjectOperations operations = new ObjectOperations(handler, []);
        Upload upload = new Upload(operations, null!, "bucket", "object");

        upload.CalculateContentMd5();
        Assert.Null(handler.Request);

        await upload.UploadAsync(content, TestContext.Current.CancellationToken);

        PutObjectRequest request = Assert.IsType<PutObjectRequest>(handler.Request);
        Assert.Equal(Convert.ToBase64String(CryptoHelper.Md5Hash(data[2..])), request.Headers["content-md5"]);
        Assert.Equal(2, content.Position);
    }

    [Fact]
    public async Task CalculateContentMd5HashesTransformedContent()
    {
        await using MemoryStream input = new MemoryStream([1, 2]);
        await using MemoryStream transformed = new MemoryStream([3, 4, 5]);
        transformed.Position = 1;
        var driver = new NullNetworkDriver();
        var services = new ServiceCollection();
        SimpleS3CoreServices.AddSimpleS3Core(services, config =>
        {
            config.Credentials = new StringAccessKey("key", "secret");
            config.Endpoint = "https://objects.example.test";
            config.RegionCode = "region";
            config.PayloadSignatureMode = SignatureMode.StreamingSignature;
        });
        services.AddSingleton<IRequestWrapper>(new ReplacementWrapper(transformed));
        services.AddSingleton<INetworkDriver>(driver);
        await using ServiceProvider provider = services.BuildServiceProvider();
        ISimpleClient client = provider.GetRequiredService<ISimpleClient>();

        await client.CreateUpload("bucket", "object").CalculateContentMd5().UploadAsync(input, TestContext.Current.CancellationToken);

        Assert.Equal(Convert.ToBase64String(CryptoHelper.Md5Hash([4, 5])), driver.LastHeaders!["content-md5"]);
        Assert.False(transformed.CanRead);
        Assert.True(input.CanRead);
        Assert.Equal(0, input.Position);
    }

    private sealed class ReplacementWrapper(Stream transformed) : IRequestWrapper
    {
        public bool IsSupported(IRequest request) => request is PutObjectRequest;
        public Stream Wrap(Stream input, IRequest request) => transformed;
    }

    [Fact]
    public async Task KmsBucketKeySelectionIsPassedToPutRequest()
    {
        RecordingRequestHandler handler = new RecordingRequestHandler();
        ObjectOperations operations = new ObjectOperations(handler, []);
        Upload upload = new Upload(operations, null!, "bucket", "object");

        upload.WithEncryptionKms("kms-key", null, true);
        await upload.UploadAsync(Stream.Null, TestContext.Current.CancellationToken);

        PutObjectRequest request = Assert.IsType<PutObjectRequest>(handler.Request);
        Assert.Equal(SseAlgorithm.AwsKms, request.SseAlgorithm);
        Assert.Equal("kms-key", request.SseKmsKeyId);
        Assert.True(request.BucketKeyEnabled);
    }

    private sealed class RecordingRequestHandler : IRequestHandler
    {
        public IRequest? Request { get; private set; }

        [SuppressMessage("Usage", "IDISP004", Justification = "The test marshaller returns caller-owned content, disposed by the test.")]
        public Task<TResp> SendRequestAsync<TReq, TResp>(TReq request, CancellationToken token = default) where TReq : IRequest where TResp : IResponse, new()
        {
            Request = request;
            _ = new MarshalFactory([], []).MarshalRequest(new SimpleS3Config(), request);
            return Task.FromResult(new TResp());
        }
    }
}