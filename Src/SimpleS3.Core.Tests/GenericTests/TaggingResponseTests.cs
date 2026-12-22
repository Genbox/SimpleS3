using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class TaggingResponseTests
{
    [Theory]
    [InlineData("<Tagging><TagSet><Tag><Key>a</Key><Value>1</Value></Tag><Tag><Key>b</Key><Value /></Tag></TagSet></Tagging>")]
    [InlineData("<Tagging><TagSet><Tag><Value>1</Value><Key>a</Key></Tag><Tag><Value></Value><Key>b</Key></Tag></TagSet></Tagging>")]
    [InlineData("<Tagging xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\">\n  <TagSet>\n    <Tag>\n      <Key>a</Key>\n      <Value>1</Value>\n    </Tag>\n    <Tag>\n      <Key>b</Key>\n      <Value></Value>\n    </Tag>\n  </TagSet>\n</Tagging>")]
    public async Task TagsAreReadByName(string xml)
    {
        using GenericS3Client client = new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), new NullNetworkDriver { ResponseContent = xml });
        Dictionary<string, string> expected = new Dictionary<string, string>(StringComparer.Ordinal) { ["a"] = "1", ["b"] = string.Empty };

        GetObjectTaggingResponse objectResponse = await client.GetObjectTaggingAsync("bucket", "key", token: TestContext.Current.CancellationToken);
        GetBucketTaggingResponse bucketResponse = await client.GetBucketTaggingAsync("bucket", token: TestContext.Current.CancellationToken);

        Assert.Equal(expected, objectResponse.Tags);
        Assert.Equal(expected, bucketResponse.Tags);
    }

    [Fact]
    public async Task EmptyTagSetHasNoTags()
    {
        using GenericS3Client client = new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), new NullNetworkDriver { ResponseContent = "<Tagging><TagSet /></Tagging>" });

        GetObjectTaggingResponse response = await client.GetObjectTaggingAsync("bucket", "key", token: TestContext.Current.CancellationToken);

        Assert.Empty(response.Tags);
    }
}
