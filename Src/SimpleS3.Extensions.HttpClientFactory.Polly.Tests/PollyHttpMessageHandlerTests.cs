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
        using BadRequestHandler handler = new BadRequestHandler(xml);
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

    private sealed class BadRequestHandler(string xml) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") });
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