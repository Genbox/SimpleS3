using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Authentication;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Factories;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Internals.Authentication;
using Genbox.SimpleS3.Core.Internals.Builders;
using Genbox.SimpleS3.Core.Internals.Network;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class RequestPreparationCleanupTests
{
    [Fact]
    public void SigningFailureReleasesAllPreparedLayersAndPreservesOriginalError()
    {
        using MemoryStream original = new MemoryStream([1]);
        using TrackingStream inner = new TrackingStream();
        using TrackingStream outer = new TrackingStream { ThrowOnFirstDispose = true };
        DefaultRequestHandler handler = CreateHandler(new MarshalFactory([], []), new TestValidator(), [new ReplacementWrapper(inner), new ReplacementWrapper(outer)]);
        PutObjectRequest request = new PutObjectRequest("bucket", "key", original) { SseCustomerKey = new byte[32] };

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => { _ = handler.SendRequestAsync<PutObjectRequest, PutObjectResponse>(request, TestContext.Current.CancellationToken); });

        Assert.Equal("Signing failed", error.Message);
        Assert.True(inner.Disposed);
        Assert.True(outer.Disposed);
        Assert.True(original.CanRead);
        Assert.Null(request.SseCustomerKey);
    }

    [Fact]
    public void SigningFailureLeavesUnwrappedCallerContentOpen()
    {
        using MemoryStream original = new MemoryStream([1]);
        DefaultRequestHandler handler = CreateHandler(new MarshalFactory([], []), new TestValidator(), []);

        Assert.Throws<InvalidOperationException>(() => { _ = handler.SendRequestAsync<PutObjectRequest, PutObjectResponse>(new PutObjectRequest("bucket", "key", original), TestContext.Current.CancellationToken); });

        Assert.True(original.CanRead);
    }

    [Fact]
    public void ValidationFailureDisposesGeneratedBody()
    {
        using MemoryStream original = new MemoryStream([1]);
        using TrackingStream generated = new TrackingStream();
        DefaultRequestHandler handler = CreateHandler(new MarshalFactory([new GeneratedBodyMarshal(generated)], []), new TestValidator(true), []);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => { _ = handler.SendRequestAsync<PutObjectRequest, PutObjectResponse>(new PutObjectRequest("bucket", "key", original), TestContext.Current.CancellationToken); });

        Assert.Equal("Validation failed", error.Message);
        Assert.True(generated.Disposed);
        Assert.True(original.CanRead);
    }

    [Fact]
    public void MarshallingFailureDisposesGeneratedBodyBeforeItCanBeReturned()
    {
        using MemoryStream original = new MemoryStream([1]);
        using TrackingStream generated = new TrackingStream { Seekable = false };
        MarshalFactory factory = new MarshalFactory([new GeneratedBodyMarshal(generated)], []);
        SimpleS3Config config = new SimpleS3Config { AlwaysCalculateContentMd5 = true };

        Assert.Throws<NotSupportedException>(() => { using Stream? unexpected = factory.MarshalRequest(config, new PutObjectRequest("bucket", "key", original)); });

        Assert.True(generated.Disposed);
        Assert.True(original.CanRead);
    }

    [Fact]
    public void PreparationFailureReleasesWholeUploadWrapperAndRestoresCallerContent()
    {
        using var original = new MemoryStream([1]);
        using var transformed = new TrackingStream();
        using var outer = new TrackingStream();
        var request = new PutObjectRequest("bucket", "key", original);
        DefaultRequestHandler handler = CreateHandler(new MarshalFactory([], []), new TestValidator(), [new ReplacementWrapper(outer)], new ReplacementWrapper(transformed));

        Assert.Throws<InvalidOperationException>(() => { _ = handler.SendRequestAsync<PutObjectRequest, PutObjectResponse>(request, TestContext.Current.CancellationToken); });

        Assert.True(transformed.Disposed);
        Assert.True(outer.Disposed);
        Assert.Same(original, request.Content);
        Assert.True(original.CanRead);
    }

    [Fact]
    public async Task CompletedSendReleasesOuterLayerWhenTransportDoesNot()
    {
        await using MemoryStream original = new MemoryStream([1]);
        await using TrackingStream outer = new TrackingStream();
        ServiceCollection services = new ServiceCollection();
        SimpleS3CoreServices.AddSimpleS3Core(services, config =>
        {
            config.Credentials = new StringAccessKey("synthetic-key", "synthetic-secret");
            config.Endpoint = "https://objects.example.test";
            config.RegionCode = "region";
            config.PayloadSignatureMode = SignatureMode.Unsigned;
        });
        services.AddSingleton<IRequestStreamWrapper>(new ReplacementWrapper(outer));
        services.AddSingleton<INetworkDriver, NullNetworkDriver>();
        await using ServiceProvider provider = services.BuildServiceProvider();

        await provider.GetRequiredService<ISimpleClient>().PutObjectAsync("bucket", "key", original, token: TestContext.Current.CancellationToken);

        Assert.True(outer.Disposed);
        Assert.True(original.CanRead);
    }

    private static DefaultRequestHandler CreateHandler(IMarshalFactory marshaller, IRequestValidatorFactory validator, IEnumerable<IRequestStreamWrapper> wrappers, params IRequestWrapper[] transforms)
    {
        IOptions<SimpleS3Config> options = Options.Create(new SimpleS3Config
        {
            Credentials = new StringAccessKey("synthetic-key", "synthetic-secret"),
            Endpoint = "https://objects.example.test",
            RegionCode = "region",
            PayloadSignatureMode = SignatureMode.Unsigned
        });
        HeaderAuthorizationBuilder auth = new HeaderAuthorizationBuilder(options, new ScopeBuilder(options), new FailingSigner(), NullLogger<HeaderAuthorizationBuilder>.Instance);
        return new DefaultRequestHandler(options, validator, marshaller, new UnusedResponseHandler(), auth, new EndpointBuilder(options), NullLogger<DefaultRequestHandler>.Instance, wrappers, transforms, new FailingSigner());
    }

    private sealed class TrackingStream : MemoryStream
    {
        public bool Disposed { get; private set; }
        public bool ThrowOnFirstDispose { get; init; }
        public bool Seekable { get; init; } = true;
        public override bool CanSeek => Seekable && base.CanSeek;

        protected override void Dispose(bool disposing)
        {
            bool first = !Disposed;
            Disposed = true;
            base.Dispose(disposing);
            if (first && ThrowOnFirstDispose)
                throw new IOException("Cleanup failed");
        }
    }

    private sealed class GeneratedBodyMarshal(Stream stream) : IRequestMarshal<PutObjectRequest>
    {
        public Stream MarshalRequest(PutObjectRequest request, SimpleS3Config config) => stream;
    }

    private sealed class ReplacementWrapper(Stream stream) : IRequestStreamWrapper, IRequestWrapper
    {
        public bool IsSupported(IRequest request) => true;
        public Stream Wrap(Stream input, IRequest request) => stream;
    }

    private sealed class FailingSigner : ISignatureBuilder
    {
        public byte[] CreateSignature(IRequest request, string service, bool enablePayloadSignature = true) => throw new InvalidOperationException("Signing failed");
    }

    private sealed class TestValidator(bool fail = false) : IRequestValidatorFactory
    {
        public void ValidateAndThrow<T>(T obj) where T : IRequest
        {
            if (fail)
                throw new InvalidOperationException("Validation failed");
        }
    }

    private sealed class UnusedResponseHandler : IResponseHandler
    {
        public Task<TResp> HandleResponseAsync<TReq, TResp>(TReq request, string url, Stream? requestStream, CancellationToken token) where TReq : IRequest where TResp : IResponse, new() => throw new NotSupportedException();
    }
}