using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Extensions.HttpClientFactory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetHttpClient = System.Net.Http.HttpClient;

namespace Genbox.SimpleS3.Extensions.HttpClient.Tests;

public class ResponseHeaderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("Usage", "IDISP004", Justification = "The direct driver owns its supplied HttpClient and handler.")]
    [SuppressMessage("Usage", "IDISP001", Justification = "Driver lifetime is disposed through the IDisposable cast; response content owns the transport response.")]
    public async Task PreservesAllResponseHeaderValuesInOrder(bool useFactory)
    {
        ServiceCollection services = new ServiceCollection();
        services.AddOptions<HttpClientConfig>();
        services.AddOptions<HttpClientFactoryConfig>();
        services.AddHttpClient("probe").ConfigurePrimaryHttpMessageHandler(() => new MultiHeaderHandler());
        await using ServiceProvider provider = services.BuildServiceProvider();
        INetworkDriver driver = useFactory
            ? new HttpClientFactoryNetworkDriver(provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryConfig>>(), NullLogger<HttpClientFactoryNetworkDriver>.Instance, provider.GetRequiredService<IHttpClientFactory>(), "probe")
            : new HttpClientNetworkDriver(provider.GetRequiredService<IOptionsMonitor<HttpClientConfig>>(), NullLogger<HttpClientNetworkDriver>.Instance, new NetHttpClient(new MultiHeaderHandler()), "probe");
        using IDisposable? driverLifetime = driver as IDisposable;

        HttpResponse response = await driver.SendRequestAsync<GetObjectResponse>(new GetObjectRequest("bucket", "key"), "https://objects.example.test/key", null, TestContext.Current.CancellationToken);
        Assert.NotNull(response.Content);
        await using (response.Content)
        {
            Assert.Equal("gzip, br", response.Headers["Content-Encoding"]);
            Assert.Equal("en, da", response.Headers["Content-Language"]);
            Assert.Equal("first, second", response.Headers["x-amz-meta-note"]);
            Assert.Equal("one,two", response.Headers["x-amz-meta-comma"]);
            Assert.Equal("application/octet-stream", response.Headers["Content-Type"]);
            Assert.Equal("\"tag\"", response.Headers["ETag"]);
            Assert.Equal("3", response.Headers["Content-Length"]);
            await using MemoryStream body = new MemoryStream();
            await response.Content.CopyToAsync(body, TestContext.Current.CancellationToken);
            Assert.Equal(new byte[] { 1, 2, 3 }, body.ToArray());
        }
    }

    private sealed class MultiHeaderHandler : HttpMessageHandler
    {
        [SuppressMessage("Usage", "IDISP001", Justification = "The network driver takes ownership of the returned HTTP response.")]
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            response.Content.Headers.ContentEncoding.Add("gzip");
            response.Content.Headers.ContentEncoding.Add("br");
            response.Content.Headers.ContentLanguage.Add("en");
            response.Content.Headers.ContentLanguage.Add("da");
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            response.Content.Headers.ContentLength = 3;
            response.Headers.ETag = new EntityTagHeaderValue("\"tag\"");
            response.Headers.TryAddWithoutValidation("x-amz-meta-note", ["first", "second"]);
            response.Headers.TryAddWithoutValidation("x-amz-meta-comma", "one,two");
            return Task.FromResult(response);
        }
    }
}