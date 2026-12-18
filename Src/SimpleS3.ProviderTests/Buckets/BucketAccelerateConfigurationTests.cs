using Genbox.SimpleS3.ProviderTests.Code;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;
using Genbox.SimpleS3.Utility.Shared;

namespace Genbox.SimpleS3.ProviderTests.Buckets;

public class BucketAccelerateConfigurationTests : TestBase
{
    [Theory]
    [MultipleProviders(S3Provider.AmazonS3)]
    public async Task PutBucketAccelerateConfigurationRoundTrip(S3Provider provider, string _, ISimpleClient client) => await CreateTempBucketAsync(provider, client, async x =>
    {
        GetBucketAccelerateConfigurationResponse getResp = await client.GetBucketAccelerateConfigurationAsync(x, token: TestContext.Current.CancellationToken);
        Assert.True(getResp.IsSuccess);
        Assert.False(getResp.AccelerateEnabled);

        PutBucketAccelerateConfigurationResponse putResp = await client.PutBucketAccelerateConfigurationAsync(x, true, token: TestContext.Current.CancellationToken);
        Assert.True(putResp.IsSuccess);

        getResp = await client.GetBucketAccelerateConfigurationAsync(x, token: TestContext.Current.CancellationToken);
        Assert.True(getResp.IsSuccess);
        Assert.True(getResp.AccelerateEnabled);
    });
}