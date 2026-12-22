using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Provider;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Marshal;
using Genbox.SimpleS3.Core.Internals.Network;

namespace Genbox.SimpleS3.Core.Internals.Helpers;

internal static class RequestHelper
{
    /// <summary>Resolves where a request goes. The endpoint must be resolved only once per send, so that the signed path matches the sent URL.</summary>
    internal static (string Host, string Url, string CanonicalPath) ResolveTarget(IEndpointBuilder builder, SimpleS3Config config, IRequest request)
    {
        IEndpointData endpoint = builder.GetEndpoint(request);
        string path = GetPath(config, request);
        return (endpoint.Host, endpoint.Endpoint.TrimEnd('/') + path, new Uri(endpoint.Endpoint).AbsolutePath.TrimEnd('/') + path);
    }

    private static string GetPath(SimpleS3Config config, IRequest request)
    {
        string prefix = request is IHasBucketName bucket && EndpointBuilder.GetNamingMode(config, bucket.BucketName) == NamingMode.PathStyle ? "/" + bucket.BucketName + "/" : "/";
        return request is IHasObjectKey { ObjectKey: { } key } ? prefix + UrlHelper.UrlPathEncode(key) : prefix;
    }

    internal static string AppendQueryParameters(string url, IRequest request) => request.QueryParameters.Count == 0 ? url : url + "?" + UrlHelper.CreateQueryString(request.QueryParameters);
}