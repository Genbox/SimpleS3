using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;

namespace Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Buckets;

internal sealed class PutObjectLockConfigurationResponseMarshal : IHeaderResponseMarshal<PutObjectLockConfigurationResponse>
{
    public void MarshalResponse(SimpleS3Config config, PutObjectLockConfigurationResponse response, IDictionary<string, string> headers) => response.RequestCharged = headers.ContainsKey(AmzHeaders.XAmzRequestCharged);
}
