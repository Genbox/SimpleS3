using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Common.Internals;
using Polly;

namespace Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Internal;

internal sealed class PollyHttpMessageHandler(IAsyncPolicy<HttpResponseMessage> policy) : DelegatingHandler
{
    private readonly IAsyncPolicy<HttpResponseMessage> _policy = policy ?? throw new ArgumentNullException(nameof(policy));

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "The request content owns its stream.")]
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        bool sent = false;

        return await _policy.ExecuteAsync((_, ct) =>
        {
            if (sent)
                HttpMessageMapper.Resign(request);

            sent = true;
            return SendCoreAsync(request, ct, cancellationToken);
        }, new Context(), cancellationToken);
    }

    private async Task<HttpResponseMessage> SendCoreAsync(HttpRequestMessage request, CancellationToken attemptToken, CancellationToken token)
    {
        HttpResponseMessage response = await base.SendAsync(request, attemptToken);

        try
        {
            await BufferedErrorContent.BufferAsync(request, response, attemptToken, token);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }
}