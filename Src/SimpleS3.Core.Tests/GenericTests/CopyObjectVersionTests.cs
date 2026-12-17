using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class CopyObjectVersionTests
{
    [Theory]
    [InlineData("source-version", "destination-version")]
    [InlineData("source-version", null)]
    [InlineData(null, "destination-version")]
    [InlineData(null, null)]
    public void SeparatesSourceAndDestinationVersions(string? sourceVersion, string? destinationVersion)
    {
        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (sourceVersion != null)
            headers["x-amz-copy-source-version-id"] = sourceVersion;
        if (destinationVersion != null)
            headers["x-amz-version-id"] = destinationVersion;
        using MemoryStream body = new MemoryStream("<CopyObjectResult><ETag>etag</ETag></CopyObjectResult>"u8.ToArray());
        using ContentStream content = new ContentStream(body, body.Length);
        CopyObjectResponse response = new CopyObjectResponse();

        new CopyObjectResponseMarshal().MarshalResponse(new SimpleS3Config(), response, headers, content);

        Assert.Equal(sourceVersion, response.CopySourceVersionId);
        Assert.Equal(destinationVersion, response.VersionId);
        Assert.Equal(destinationVersion, response.NewVersionId);
    }
}