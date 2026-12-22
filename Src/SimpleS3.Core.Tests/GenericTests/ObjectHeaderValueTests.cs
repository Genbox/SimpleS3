using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class ObjectHeaderValueTests
{
    [Theory]
    [InlineData(null, StorageClass.Standard)]
    [InlineData("", StorageClass.Standard)]
    [InlineData("GLACIER", StorageClass.Glacier)]
    [InlineData("FUTURE_CLASS", StorageClass.Unknown)]
    public void OnlyMissingStorageClassIsStandard(string? value, StorageClass expected)
    {
        Dictionary<string, string> headers = CreateHeaders("x-amz-storage-class", value);
        PutObjectResponse putResponse = new PutObjectResponse();
        new PutObjectResponseMarshal().MarshalResponse(new SimpleS3Config(), putResponse, headers);

        Assert.Equal(expected, MapHead(headers).StorageClass);
        Assert.Equal(expected, putResponse.StorageClass);
    }

    private static HeadObjectResponse MapHead(Dictionary<string, string> headers)
    {
        HeadObjectResponse response = new HeadObjectResponse();
        HeadObjectResponseMarshal.MapHeaders(response, headers);
        return response;
    }

    private static Dictionary<string, string> CreateHeaders(string name, string? value)
    {
        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (value != null)
            headers.Add(name, value);

        return headers;
    }
}
