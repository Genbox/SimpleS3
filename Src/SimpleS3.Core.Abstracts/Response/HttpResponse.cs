using System.Diagnostics.CodeAnalysis;

namespace Genbox.SimpleS3.Core.Abstracts.Response;

/// <summary>Provides the <c>HttpResponse</c> API.</summary>
[SuppressMessage("Performance", "CA1815", Justification = "A transport result handed from the network driver to the client. It is never compared, and equality members would be shipped API without a meaning.")]
public readonly struct HttpResponse(ContentStream? content, IDictionary<string, string> headers, int statusCode)
{
    /// <summary>Provides the <c>Content</c> API.</summary>
    public ContentStream? Content { get; } = content;

    /// <summary>Provides the <c>Headers</c> API.</summary>
    public IDictionary<string, string> Headers { get; } = headers;

    /// <summary>Provides the <c>StatusCode</c> API.</summary>
    public int StatusCode { get; } = statusCode;
}