using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Internals.Marshallers.Requests.Multipart;
using Genbox.SimpleS3.Core.Network.Requests.Multipart;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class UploadPartCopyVersionTests
{
    [Theory]
    [InlineData(null, "/source/folder/key")]
    [InlineData("a+b/c", "/source/folder/key?versionId=a%2Bb%2Fc")]
    public void SourceVersionIsPartOfTheCopySource(string? versionId, string expected)
    {
        UploadPartCopyRequest request = new UploadPartCopyRequest("source", "folder/key", "destination", "key", "upload", 1) { SourceVersionId = versionId };

        using Stream? body = new UploadPartCopyRequestMarshal().MarshalRequest(request, new SimpleS3Config());

        Assert.Null(body);
        Assert.Equal(expected, request.Headers["x-amz-copy-source"]);
        Assert.DoesNotContain("versionId", request.QueryParameters.Keys);
        request.Reset();
        Assert.Null(request.SourceVersionId);
    }
}
