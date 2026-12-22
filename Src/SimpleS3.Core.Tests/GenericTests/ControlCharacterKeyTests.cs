using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class ControlCharacterKeyTests
{
    [Fact]
    public async Task ListingReturnsKeysWithControlCharacters()
    {
        using GenericS3Client client = CreateClient("<ListBucketResult><Contents><Key>a&#x1;b</Key></Contents><Contents><Key>c</Key></Contents></ListBucketResult>");

        ListObjectsResponse response = await client.ListObjectsAsync("bucket", token: TestContext.Current.CancellationToken);

        Assert.Equal(["a\u0001b", "c"], response.Objects.Select(x => x.ObjectKey));
    }

    [Fact]
    public async Task BulkDeleteReturnsKeysWithControlCharacters()
    {
        using GenericS3Client client = CreateClient("<DeleteResult><Deleted><Key>a&#x1;b</Key></Deleted></DeleteResult>");

        DeleteObjectsResponse response = await client.DeleteObjectsAsync("bucket", [new S3DeleteInfo("key")], token: TestContext.Current.CancellationToken);

        Assert.Equal("a\u0001b", Assert.Single(response.Deleted).ObjectKey);
    }

    private static GenericS3Client CreateClient(string response) => new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), new NullNetworkDriver { ResponseContent = response });
}
