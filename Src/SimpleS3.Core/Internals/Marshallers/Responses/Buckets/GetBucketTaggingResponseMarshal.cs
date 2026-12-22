using System.Xml;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;

namespace Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Buckets;

internal sealed class GetBucketTaggingResponseMarshal : IResponseMarshal<GetBucketTaggingResponse>
{
    public void MarshalResponse(SimpleS3Config config, GetBucketTaggingResponse response, IDictionary<string, string> headers, ContentStream responseStream)
    {
        using XmlReader xmlReader = XmlHelper.CreateReader(responseStream);

        if (XmlHelper.ReadToDescendant(xmlReader, "TagSet"))
            ParserHelper.ParseTagSet(xmlReader, response.Tags);
    }
}
