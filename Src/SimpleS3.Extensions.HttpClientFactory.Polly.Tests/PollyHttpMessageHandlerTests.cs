using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Reflection;
using System.Text;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Extensions;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Internal;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Retry;
using Microsoft.Extensions.DependencyInjection;
using Polly;

namespace Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Tests;

[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP011:Do not return disposed instance", Justification = "Retry tests hand locally scoped handlers to HttpClientFactory and complete all requests before disposing them.")]
public class PollyHttpMessageHandlerTests
{
    [Fact]
    public void HandlerDoesNotStoreSharedPollyContext()
    {
        FieldInfo[] fields = typeof(PollyHttpMessageHandler).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.DoesNotContain(fields, field => field.FieldType == typeof(Context));
    }

    [Fact]
    public void UseRetryAndTimeoutAppliesNamedConfigToRetryableBufferingStreamWrapper()
    {
        ServiceCollection services = new ServiceCollection();
        TestHttpClientBuilder builder = new TestHttpClientBuilder(services, "custom");

        builder.UseRetryAndTimeout(config => config.MaxMemoryBufferSize = 123);

        using ServiceProvider provider = services.BuildServiceProvider();
        RetryableBufferingStreamWrapper wrapper = Assert.IsType<RetryableBufferingStreamWrapper>(provider.GetRequiredService<IRequestStreamWrapper>());
        FieldInfo configField = typeof(RetryableBufferingStreamWrapper).GetField("_config", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!;
        PollyConfig config = Assert.IsType<PollyConfig>(configField.GetValue(wrapper));

        Assert.Equal(123, config.MaxMemoryBufferSize);
    }

    [Fact]
    public async Task UseRetryAndTimeoutHonorsNoDelayRetryMode()
    {
        ServiceCollection services = new ServiceCollection();
        using CountingHandler handler = new CountingHandler();

        services.AddHttpClient("custom")
                .ConfigurePrimaryHttpMessageHandler(() => handler)
                .UseRetryAndTimeout(config =>
                {
                    config.Retries = 1;
                    config.RetryMode = RetryMode.NoDelay;
                    config.Timeout = TimeSpan.FromSeconds(30);
                });

        await using ServiceProvider provider = services.BuildServiceProvider();
        using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("custom");

        Stopwatch stopwatch = Stopwatch.StartNew();
        using HttpResponseMessage response = await client.GetAsync(new Uri("https://example.com"), TestContext.Current.CancellationToken);
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(2, handler.Calls);
        Assert.True(handler.ResponseContents[0].IsDisposed);
        Assert.False(handler.ResponseContents[1].IsDisposed);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"Retry delay took {stopwatch.Elapsed}.");
    }

    [Theory]
    [InlineData("RequestTimeout", 2)]
    [InlineData("InvalidArgument", 1)]
    public async Task BadRequestIsRetriedOnlyForRequestTimeout(string code, int expectedCalls)
    {
        string xml = $"<Error><Code>{code}</Code><Message>details</Message></Error>";
        ServiceCollection services = new ServiceCollection();
        using XmlHandler handler = new XmlHandler(HttpStatusCode.BadRequest, xml);
        services.AddHttpClient("custom")
                .ConfigurePrimaryHttpMessageHandler(() => handler)
                .UseRetryAndTimeout(config =>
                {
                    config.Retries = 1;
                    config.RetryMode = RetryMode.NoDelay;
                });
        await using ServiceProvider provider = services.BuildServiceProvider();
        using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("custom");

        using HttpResponseMessage response = await client.GetAsync(new Uri("https://example.com"), TestContext.Current.CancellationToken);

        Assert.Equal(expectedCalls, handler.Calls);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(xml, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("PUT", "key", true, "<Error><Code>InternalError</Code></Error>", 2)]
    [InlineData("PUT", "key", true, "<?xml version=\"1.0\"?>\n  <Error><Code>SlowDown</Code></Error>", 2)]
    [InlineData("PUT", "key", true, "<CopyObjectResult />", 1)]
    [InlineData("PUT", "key", true, "not xml", 1)]
    [InlineData("POST", "key?uploadId=id", false, "<Error><Code>InternalError</Code></Error>", 2)]
    [InlineData("POST", "key?uploadId=id", false, "<CompleteMultipartUploadResult />", 1)]
    [InlineData("GET", "key", false, "<Error><Code>InternalError</Code></Error>", 1)]
    public async Task ErrorInSuccessfulResponseIsRetriedOnlyForCopyAndCompletion(string method, string path, bool copy, string xml, int expectedCalls)
    {
        ServiceCollection services = new ServiceCollection();
        using XmlHandler handler = new XmlHandler(HttpStatusCode.OK, xml);
        services.AddHttpClient("custom")
                .ConfigurePrimaryHttpMessageHandler(() => handler)
                .UseRetryAndTimeout(config =>
                {
                    config.Retries = 1;
                    config.RetryMode = RetryMode.NoDelay;
                });
        await using ServiceProvider provider = services.BuildServiceProvider();
        using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("custom");
        using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), "https://example.com/" + path);
        if (copy)
            request.Headers.Add("x-amz-copy-source", "/source/key");

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);

        Assert.Equal(expectedCalls, handler.Calls);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(xml, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CompletionBodyIsNotLimitedByAttemptTimeout()
    {
        ServiceCollection services = new ServiceCollection();
        using XmlHandler handler = new XmlHandler(HttpStatusCode.OK, "<CompleteMultipartUploadResult />", TimeSpan.FromSeconds(1));
        services.AddHttpClient("custom")
                .ConfigurePrimaryHttpMessageHandler(() => handler)
                .UseRetryAndTimeout(config =>
                {
                    config.Retries = 1;
                    config.RetryMode = RetryMode.NoDelay;
                    config.Timeout = TimeSpan.FromMilliseconds(200);
                });
        await using ServiceProvider provider = services.BuildServiceProvider();
        using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("custom");
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "https://example.com/key?uploadId=id");

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.Calls);
        Assert.Equal("<CompleteMultipartUploadResult />", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The returned response owns the content and its stream.")]
    private sealed class XmlHandler(HttpStatusCode status, string xml, TimeSpan bodyDelay = default) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = bodyDelay == TimeSpan.Zero ? new StringContent(xml, Encoding.UTF8, "application/xml") : new StreamContent(new DelayedStream(Encoding.UTF8.GetBytes(xml), bodyDelay)) });
        }
    }

    private sealed class DelayedStream(byte[] data, TimeSpan delay) : MemoryStream(data)
    {
        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            await base.CopyToAsync(destination, bufferSize, cancellationToken);
        }
    }

    private sealed class TestHttpClientBuilder(IServiceCollection services, string name) : IHttpClientBuilder
    {
        public IServiceCollection Services { get; } = services;
        public string Name { get; } = name;
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<TrackingContent> ResponseContents { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            TrackingContent content = new TrackingContent();
            ResponseContents.Add(content);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = content });
        }
    }

    private sealed class TrackingContent : ByteArrayContent
    {
        public TrackingContent() : base([]) {}
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}