using System.Xml;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;

namespace Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Buckets;

internal sealed class GetBucketAccelerateConfigurationResponseMarshal : IResponseMarshal<GetBucketAccelerateConfigurationResponse>
{
    public void MarshalResponse(SimpleS3Config config, GetBucketAccelerateConfigurationResponse response, IDictionary<string, string> headers, ContentStream responseStream)
    {
        using XmlReader xmlReader = XmlHelper.CreateReader(responseStream);

        // The status is absent when acceleration has never been configured on the bucket.
        if (XmlHelper.ReadToDescendant(xmlReader, "AccelerateConfiguration"))
        {
            foreach (string name in XmlHelper.ReadChildren(xmlReader))
            {
                if (name == "Status")
                    response.AccelerateEnabled = xmlReader.ReadString() == "Enabled";
            }
        }

        response.RequestCharged = headers.ContainsKey(AmzHeaders.XAmzRequestCharged);
    }
}