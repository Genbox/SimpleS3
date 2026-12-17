using System.Diagnostics.CodeAnalysis;
using System.Net;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.Extensions.HttpClientFactory;
using Genbox.SimpleS3.GenericS3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class ResponseCancellationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("Usage", "CA2025", Justification = "The finally block releases and observes the request before disposing its client and stream.")]
    [SuppressMessage("Usage", "VSTHRD003", Justification = "The test coordinates an in-flight request through explicit body-read signals.")]
    public async Task CancellationAfterHeadersInterruptsXmlBodyRead(bool completeMultipart)
    {
        byte[] xml = completeMultipart
            ? "<CompleteMultipartUploadResult><ETag>etag</ETag></CompleteMultipartUploadResult>"u8.ToArray()
            : "<ListBucketResult><Name>bucket</Name><IsTruncated>false</IsTruncated></ListBucketResult>"u8.ToArray();
        await using GatedBody body = new GatedBody(xml);
        await using ServiceProvider services = CreateServices(body);
        using GenericS3Client client = CreateClient(services);
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        // Run independently so a regression to synchronous reads cannot block the test's cancellation.
        Task pending = Task.Run(async () =>
        {
            if (completeMultipart)
                await client.CompleteMultipartUploadAsync("bucket", "key", "upload", [new S3PartInfo("etag", 1)], token: cancellation.Token);
            else
                await client.ListObjectsAsync("bucket", token: cancellation.Token);
        }, TestContext.Current.CancellationToken);

        try
        {
            await body.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            await cancellation.CancelAsync();
            OperationCanceledException error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.True(body.IsDisposed);
            Assert.Equal(0, body.SynchronousReads);
        }
        finally
        {
            body.Release.TrySetResult(true);
            try { await pending; }
            catch { /* Preserve the assertion failure, if any, after observing the request. */ }
        }
    }

    [Fact]
    public async Task SuccessfulXmlResponseStillParses()
    {
        await using GatedBody body = new GatedBody("<ListBucketResult><Name>bucket</Name><KeyCount>0</KeyCount><IsTruncated>false</IsTruncated></ListBucketResult>"u8.ToArray());
        body.Release.SetResult(true);
        await using ServiceProvider services = CreateServices(body);
        using GenericS3Client client = CreateClient(services);

        ListObjectsResponse response = await client.ListObjectsAsync("bucket", token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        Assert.Equal("bucket", response.BucketName);
        Assert.True(body.IsDisposed);
        Assert.Equal(0, body.SynchronousReads);
    }

    [Fact]
    public async Task ObjectDownloadRemainsUnbufferedAndCallerOwned()
    {
        byte[] payload = "payload"u8.ToArray();
        await using GatedBody body = new GatedBody(payload);
        await using ServiceProvider services = CreateServices(body);
        using GenericS3Client client = CreateClient(services);
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using GetObjectResponse response = await client.GetObjectAsync("bucket", "key", token: cancellation.Token);

        Assert.False(body.Started.Task.IsCompleted);
        Assert.False(body.IsDisposed);
        await cancellation.CancelAsync();
        Assert.False(body.IsDisposed);
        body.Release.SetResult(true);
        await using MemoryStream downloaded = new MemoryStream();
        await response.Content.CopyToAsync(downloaded, TestContext.Current.CancellationToken);
        Assert.Equal(payload, downloaded.ToArray());
    }

    private static ServiceProvider CreateServices(Stream body)
    {
        ServiceCollection services = new ServiceCollection();
        services.AddOptions<HttpClientFactoryConfig>();
        services.AddHttpClient("probe").ConfigurePrimaryHttpMessageHandler(() => new ResponseHandler(body));
        return services.BuildServiceProvider();
    }

    private static GenericS3Client CreateClient(IServiceProvider services)
    {
        HttpClientFactoryNetworkDriver driver = new HttpClientFactoryNetworkDriver(services.GetRequiredService<IOptionsMonitor<HttpClientFactoryConfig>>(), NullLogger<HttpClientFactoryNetworkDriver>.Instance, services.GetRequiredService<IHttpClientFactory>(), "probe");
        return new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), driver);
    }

    private sealed class ResponseHandler(Stream body) : HttpMessageHandler
    {
        [SuppressMessage("Usage", "IDISP001", Justification = "The transport owns the returned response and its body.")]
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
    }

    private sealed class GatedBody(byte[] bytes) : Stream
    {
        private readonly MemoryStream _body = new MemoryStream(bytes);
        public TaskCompletionSource<bool> Started { get; } = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsDisposed { get; private set; }
        public int SynchronousReads { get; private set; }
        public override bool CanRead => !IsDisposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        [SuppressMessage("Usage", "VSTHRD002", Justification = "This intentionally stalls synchronous reads to reproduce the old XML parser's cancellation bug.")]
        public override int Read(byte[] buffer, int offset, int count)
        {
            SynchronousReads++;
            Started.TrySetResult(true);
            Release.Task.GetAwaiter().GetResult();
            return _body.Read(buffer, offset, count);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult(true);
            await Release.Task.WaitAsync(cancellationToken);
            return await _body.ReadAsync(buffer, cancellationToken);
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                IsDisposed = true;
                Release.TrySetResult(true);
                _body.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}