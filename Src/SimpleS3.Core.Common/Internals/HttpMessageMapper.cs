using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Misc;

namespace Genbox.SimpleS3.Core.Common.Internals;

/// <summary>Maps between SimpleS3 requests and System.Net.Http messages for the network drivers.</summary>
[SuppressMessage("Design", "MA0182", Justification = "The network driver packages use this through InternalsVisibleTo.")]
internal static class HttpMessageMapper
{
    private static readonly Version _httpVersion1 = new Version("1.1");
    private static readonly Version _httpVersion2 = new Version("2.0");
    private static readonly Version _httpVersion3 = new Version("3.0");

    private const string ResignProperty = "Genbox.SimpleS3.Resign";
    private static readonly string[] _signatureHeaders = [HttpHeaders.Authorization, AmzHeaders.XAmzDate, AmzHeaders.XAmzSecurityToken];

    private static readonly HashSet<string> _contentHeaders = new HashSet<string>(StringComparer.Ordinal)
    {
        HttpHeaders.ContentDisposition,
        HttpHeaders.ContentEncoding,
        HttpHeaders.ContentLanguage,
        HttpHeaders.ContentLength,
        HttpHeaders.ContentLocation,
        HttpHeaders.ContentMd5,
        HttpHeaders.ContentRange,
        HttpHeaders.ContentType,
        HttpHeaders.Expires,
        HttpHeaders.LastModified
    };

    internal static HttpRequestMessage CreateRequest(IRequest request, string url, Stream? requestStream, HttpVersion httpVersion)
    {
        Version? version = ConvertToVersion(httpVersion);

        // Construct the transport URI without removing escaped dot-only key segments.
        HttpRequestMessage httpRequest = new HttpRequestMessage(ConvertToMethod(request.Method), UrlHelper.CreateUriWithoutPathNormalization(url));

        if (version != null)
            httpRequest.Version = version;

        if (requestStream != null)
            httpRequest.Content = new StreamContent(requestStream);

        //Map all the headers to the HTTP request headers. We have to do this after setting the content as some headers are related to content
        foreach (KeyValuePair<string, string> header in request.Headers)
            AddHeader(httpRequest, header.Key, header.Value);

        if (request is IResignableRequest { Resign: { } resign })
            httpRequest.Properties[ResignProperty] = () => ResignMessage(httpRequest, request, resign);

        return httpRequest;
    }

    /// <summary>Renews the signature of a message that is about to be sent again. Messages without a renewable signature are left alone.</summary>
    internal static void Resign(HttpRequestMessage httpRequest)
    {
        if (httpRequest.Properties.TryGetValue(ResignProperty, out object? value) && value is Action resign)
            resign();
    }

    private static void ResignMessage(HttpRequestMessage httpRequest, IRequest request, Action resign)
    {
        resign();

        foreach (string name in _signatureHeaders)
        {
            httpRequest.Headers.Remove(name);

            if (request.Headers.TryGetValue(name, out string? value))
                httpRequest.Headers.TryAddWithoutValidation(name, value);
        }
    }

    /// <summary>Takes ownership of the HTTP response. It is disposed with the returned content, or here when there is none.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "Transport response ownership is transferred to the returned response content.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The caller transfers ownership of the HTTP response.")]
    internal static async Task<HttpResponse> CreateResponseAsync(HttpResponseMessage httpResponse)
    {
        ContentStream? contentStream = null;

        try
        {
            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, IEnumerable<string>> header in httpResponse.Headers)
                headers.Add(header.Key, string.Join(", ", header.Value));

            if (httpResponse.Content != null)
            {
                foreach (KeyValuePair<string, IEnumerable<string>> header in httpResponse.Content.Headers)
                    headers.Add(header.Key, string.Join(", ", header.Value));

                Stream innerStream = await httpResponse.Content.ReadAsStreamAsync();
                contentStream = new ContentStream(innerStream, httpResponse.Content.Headers.ContentLength, httpResponse);
            }

            return new HttpResponse(contentStream, headers, (int)httpResponse.StatusCode);
        }
        finally
        {
            if (contentStream == null)
                httpResponse.Dispose();
        }
    }

    private static Version? ConvertToVersion(HttpVersion version) => version switch
    {
        HttpVersion.Http1 => _httpVersion1,
        HttpVersion.Http2 => _httpVersion2,
        HttpVersion.Http3 => _httpVersion3,
        HttpVersion.Unknown => null,
        _ => throw new ArgumentOutOfRangeException(nameof(version), version, "Unsupported HTTP version")
    };

    private static HttpMethod ConvertToMethod(HttpMethodType method) => method switch
    {
        HttpMethodType.GET => HttpMethod.Get,
        HttpMethodType.PUT => HttpMethod.Put,
        HttpMethodType.HEAD => HttpMethod.Head,
        HttpMethodType.DELETE => HttpMethod.Delete,
        HttpMethodType.POST => HttpMethod.Post,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unsupported HTTP method")
    };

    private static void AddHeader(HttpRequestMessage request, string key, string value)
    {
        string keyLowered = key.ToLowerInvariant();

        if (_contentHeaders.Contains(keyLowered))
        {
            request.Content ??= new ByteArrayContent([]);
            request.Content.Headers.TryAddWithoutValidation(keyLowered, value);
        }
        else
            request.Headers.TryAddWithoutValidation(keyLowered, value);
    }
}