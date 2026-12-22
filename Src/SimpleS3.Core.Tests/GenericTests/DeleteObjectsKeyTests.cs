using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Internals.Marshallers.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class DeleteObjectsKeyTests
{
    [Fact]
    [SuppressMessage("Usage", "SS059", Justification = "MemoryStream has no asynchronous cleanup.")]
    public void KeyWithDiscouragedCharactersIsPreserved()
    {
        const string key = "a\u007Fb\u0085c\u009Fd";
        DeleteObjectsRequest request = new DeleteObjectsRequest("bucket", [new S3DeleteInfo(key)]);

        using Stream body = new DeleteObjectsRequestMarshal().MarshalRequest(request, new SimpleS3Config());

        Assert.Equal(key, XDocument.Load(body).Descendants("Key").Single().Value);
    }
}
