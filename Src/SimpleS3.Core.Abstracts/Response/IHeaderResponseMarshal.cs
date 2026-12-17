namespace Genbox.SimpleS3.Core.Abstracts.Response;

/// <summary>Maps a response whose data is found only in its headers. The response body is never read.</summary>
public interface IHeaderResponseMarshal<in TResponse> : IResponseMarshal where TResponse : IResponse
{
    /// <summary>Provides the <c>MarshalResponse</c> API.</summary>
    void MarshalResponse(SimpleS3Config config, TResponse response, IDictionary<string, string> headers);
}