using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Internal;

/// <summary>An error body that has been read to find out if the request can be retried, and can still be read by the caller.</summary>
internal sealed class BufferedErrorContent : ByteArrayContent
{
    private BufferedErrorContent(byte[] body, HttpContentHeaders headers) : base(body)
    {
        // S3 reports a stalled upload as HTTP 400 with this code instead of using HTTP 408.
        IsRequestTimeout = Encoding.UTF8.GetString(body).Contains("<Code>RequestTimeout</Code>");

        foreach (KeyValuePair<string, IEnumerable<string>> header in headers)
            Headers.TryAddWithoutValidation(header.Key, header.Value);
    }

    public bool IsRequestTimeout { get; }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The original content is replaced here, so the response no longer disposes it.")]
    public static async Task BufferAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.StatusCode != HttpStatusCode.BadRequest || response.Content == null)
            return;

        using HttpContent original = response.Content;
        using Stream source = await original.ReadAsStreamAsync();
        using MemoryStream body = new MemoryStream();
        await source.CopyToAsync(body, 81920, token);
        response.Content = new BufferedErrorContent(body.ToArray(), original.Headers);
    }
}
