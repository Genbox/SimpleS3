using System.Text;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.Network.Responses.S3Types;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class DeleteObjectsErrorCodeTests
{
    [Theory]
    [InlineData("AccessDenied", ErrorCode.AccessDenied)]
    [InlineData("FutureProviderError", ErrorCode.Unknown)]
    public void UnrecognizedErrorCodeKeepsTheResult(string code, ErrorCode expected)
    {
        byte[] xml = Encoding.UTF8.GetBytes($"<DeleteResult><Deleted><Key>a</Key></Deleted><Error><Key>b</Key><Code>{code}</Code><Message>details</Message></Error></DeleteResult>");
        using MemoryStream body = new MemoryStream(xml);
        using ContentStream content = new ContentStream(body, body.Length);
        DeleteObjectsResponse response = new DeleteObjectsResponse();

        new DeleteObjectsResponseMarshal().MarshalResponse(new SimpleS3Config(), response, new Dictionary<string, string>(StringComparer.Ordinal), content);

        Assert.Equal("a", Assert.Single(response.Deleted).ObjectKey);
        S3DeleteError error = Assert.Single(response.Errors);
        Assert.Equal("b", error.ObjectKey);
        Assert.Equal(expected, error.Code);
        Assert.Equal("details", error.Message);
    }
}
