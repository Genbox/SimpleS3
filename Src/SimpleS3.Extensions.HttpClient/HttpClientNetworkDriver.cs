using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Internals;
using Genbox.SimpleS3.Core.Common.Validation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Extensions.HttpClient;

/// <summary>Provides the <c>HttpClientNetworkDriver</c> API.</summary>
/// <remarks>The supplied HTTP client is owned by this driver and is disposed with it.</remarks>
public sealed partial class HttpClientNetworkDriver(IOptionsMonitor<HttpClientConfig> options, ILogger<HttpClientNetworkDriver> logger, System.Net.Http.HttpClient client, string optionsName) : INetworkDriver, IDisposable
{
    private readonly HttpClientConfig _config = options.Get(optionsName);

    /// <summary>Disposes the owned HTTP client and its handler.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The constructor transfers HTTP client ownership to the driver.")]
    public void Dispose() => client.Dispose();

    /// <summary>Provides the <c>SendRequestAsync&lt;T&gt;</c> API.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "Transport response ownership is transferred to the returned response content.")]
    public async Task<HttpResponse> SendRequestAsync<T>(IRequest request, string url, Stream? requestStream, CancellationToken token = default) where T : IResponse
    {
        Validator.RequireNotNull(request);

        HttpResponseMessage httpResponse;

        using (HttpRequestMessage httpRequest = HttpMessageMapper.CreateRequest(request, url, requestStream, _config.HttpVersion))
        {
            SendingRequest();

            httpResponse = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, token);
        }

        ReceivedResponse(httpResponse.IsSuccessStatusCode ? "successful" : "unsuccessful", httpResponse.StatusCode);
        return await HttpMessageMapper.CreateResponseAsync(httpResponse);
    }
}