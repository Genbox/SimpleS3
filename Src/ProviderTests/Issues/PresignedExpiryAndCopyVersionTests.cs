using Genbox.ProviderTests.Code;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Utility.Shared;

namespace Genbox.ProviderTests.Issues;

public class PresignedExpiryAndCopyVersionTests : TestBase
{
    [Theory(SkipTestWithoutData = true)]
    [SingleProvider(S3Provider.AmazonS3)]
    public async Task NewVersionIdReadsCopiedDestination(S3Provider provider, string _, ISimpleClient client) => await CreateTempBucketAsync(provider, client, async bucket =>
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        PutBucketVersioningResponse versioning = await client.PutBucketVersioningAsync(bucket, true, token: token);
        Assert.True(versioning.IsSuccess, versioning.Error?.Message);
        PutObjectResponse put = await client.PutObjectStringAsync(bucket, "source", "payload", token: token);
        Assert.True(put.IsSuccess, put.Error?.Message);
        Assert.NotNull(put.VersionId);

        CopyObjectResponse copy = await client.CopyObjectAsync(bucket, "source", bucket, "destination", token: token);
        Assert.True(copy.IsSuccess, copy.Error?.Message);
        HeadObjectResponse head = await client.HeadObjectAsync(bucket, "destination", token: token);
        Assert.True(head.IsSuccess, head.Error?.Message);
        Assert.NotNull(head.VersionId);
        Assert.Equal(put.VersionId, copy.CopySourceVersionId);
        Assert.Equal(head.VersionId, copy.VersionId);
        Assert.Equal(head.VersionId, copy.NewVersionId);
        Assert.NotEqual(copy.CopySourceVersionId, copy.NewVersionId);

        using GetObjectResponse byNewVersion = await client.GetObjectAsync(bucket, "destination", req => req.VersionId = copy.NewVersionId, token);
        Assert.Equal(200, byNewVersion.StatusCode);
        Assert.Equal("payload", await byNewVersion.Content.AsStringAsync(token: token));
    });
}