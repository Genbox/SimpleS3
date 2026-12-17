using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Internals;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Extensions.HttpClientFactory;

/// <summary>Provides the <c>HttpClientFactoryNetworkDriver</c> API.</summary>
public partial class HttpClientFactoryNetworkDriver(IOptionsMonitor<HttpClientFactoryConfig> options, ILogger<HttpClientFactoryNetworkDriver> logger, IHttpClientFactory clientFactory, string optionsName) : INetworkDriver
{
    private readonly HttpClientFactoryConfig _config = options.Get(optionsName);

    /// <summary>Provides the <c>SendRequestAsync&lt;T&gt;</c> API.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "Transport response ownership is transferred to the returned response content.")]
    [SuppressMessage("Design", "CA1062", Justification = "The request method is read before creating a message or sending data, preserving immediate failure for a null request.")]
    public async Task<HttpResponse> SendRequestAsync<T>(IRequest request, string url, Stream? requestStream, CancellationToken token = default) where T : IResponse
    {
        HttpResponseMessage httpResponse;

        using (HttpRequestMessage httpRequest = HttpMessageMapper.CreateRequest(request, url, requestStream, _config.HttpVersion))
        {
            SendingRequest();

            using HttpClient client = clientFactory.CreateClient(optionsName);

            httpResponse = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, token);
        }

        ReceivedResponse(httpResponse.IsSuccessStatusCode ? "successful" : "unsuccessful", httpResponse.StatusCode);
        return await HttpMessageMapper.CreateResponseAsync(httpResponse);
    }
}