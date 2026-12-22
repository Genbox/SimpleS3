using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;

namespace Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Internal;

/// <summary>A body that has been read to find out if the request can be retried, and can still be read by the caller.</summary>
internal sealed class BufferedErrorContent : ByteArrayContent
{
    private static readonly XmlReaderSettings _settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    private BufferedErrorContent(byte[] body, bool isTransient, HttpContentHeaders headers) : base(body)
    {
        IsTransient = isTransient;

        foreach (KeyValuePair<string, IEnumerable<string>> header in headers)
            Headers.TryAddWithoutValidation(header.Key, header.Value);
    }

    public bool IsTransient { get; }

    // attemptToken is canceled when the attempt times out, token only by the caller.
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The original content is replaced here, so the response no longer disposes it.")]
    public static async Task BufferAsync(HttpRequestMessage request, HttpResponseMessage response, CancellationToken attemptToken, CancellationToken token)
    {
        bool badRequest = response.StatusCode == HttpStatusCode.BadRequest;

        if (response.Content == null || (!badRequest && !(response.StatusCode == HttpStatusCode.OK && CanFailAfterSuccess(request))))
            return;

        // The attempt timeout ends when the headers arrive. S3 can keep a successful copy or completion open for minutes while it works.
        CancellationToken readToken = badRequest ? attemptToken : token;

        using HttpContent original = response.Content;
        using Stream source = await original.ReadAsStreamAsync();
        using MemoryStream buffer = new MemoryStream();
        await source.CopyToAsync(buffer, 81920, readToken);
        byte[] body = buffer.ToArray();

        // S3 reports a stalled upload as HTTP 400 with this code instead of using HTTP 408.
        bool isTransient = badRequest ? Encoding.UTF8.GetString(body).Contains("<Code>RequestTimeout</Code>") : HasErrorRoot(body);
        response.Content = new BufferedErrorContent(body, isTransient, original.Headers);
    }

    // CopyObject, UploadPartCopy and CompleteMultipartUpload send HTTP 200 before the work is done, and report a later failure in the body.
    private static bool CanFailAfterSuccess(HttpRequestMessage request) =>
        (request.Method == HttpMethod.Put && request.Headers.Contains("x-amz-copy-source")) ||
        (request.Method == HttpMethod.Post && request.RequestUri?.Query.Contains("uploadId=") == true);

    private static bool HasErrorRoot(byte[] body)
    {
        try
        {
            using MemoryStream stream = new MemoryStream(body);
            using XmlReader reader = XmlReader.Create(stream, _settings);
            return reader.MoveToContent() == XmlNodeType.Element && reader.LocalName == "Error";
        }
        catch (XmlException)
        {
            // The response parser reports malformed bodies.
            return false;
        }
    }
}
