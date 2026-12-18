using Genbox.SimpleS3.ProviderTests.Code;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Extensions.AmazonS3.Extensions;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Extensions;
using Genbox.SimpleS3.Extensions.ProfileManager.Extensions;
using Genbox.SimpleS3.Utility.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.ProviderTests.Buckets;

public class AnonymousAccessTests : TestBase
{
    [Theory]
    [MultipleProviders(S3Provider.AmazonS3)]
    public async Task PutObjectRoundTrip(S3Provider provider, string _, ISimpleClient authedClient)
    {
        //This tests if we can access a public bucket without credentials
        //We don't use the client provided. Instead, we build a new one.

        ServiceCollection collection = new ServiceCollection();
        collection.PostConfigure<SimpleS3Config>(config => config.Credentials = null);

        ICoreBuilder builder = SimpleS3CoreServices.AddSimpleS3Core(collection);
        builder.UseProfileManager()
               .BindConfigToProfile("TestSetup-" + provider);

        builder.UseHttpClientFactory();

        builder.UseAmazonS3();

        await using ServiceProvider services = collection.BuildServiceProvider();
        ISimpleClient client = services.GetRequiredService<ISimpleClient>();

        //Use the authenticated client to create the bucket, but use the non-authenticated client to put/get object
        await CreateTempBucketAsync(provider, authedClient, async tempBucket =>
        {
            string policy = $$"""
                              {
                              	"Version": "2012-10-17",
                              	"Id": "Policy1740044169364",
                              	"Statement": [
                              		{
                              			"Sid": "Stmt1740044164489",
                              			"Effect": "Allow",
                              			"Principal": "*",
                              			"Action": "s3:*",
                              			"Resource": "arn:aws:s3:::{{tempBucket}}/*"
                              		}
                              	]
                              }
                              """;

            PutPublicAccessBlockResponse resp1 = await authedClient.PutPublicAccessBlockAsync(tempBucket, request =>
            {
                request.BlockPublicAcls = false;
                request.BlockPublicPolicy = false;
                request.IgnorePublicAcls = false;
                request.RestrictPublicBuckets = false;
            }, TestContext.Current.CancellationToken);
            Assert.True(resp1.IsSuccess);

            PutBucketPolicyResponse resp2 = await authedClient.PutBucketPolicyAsync(tempBucket, policy, token: TestContext.Current.CancellationToken);
            Assert.True(resp2.IsSuccess);

            PutObjectResponse resp3 = await client.PutObjectStringAsync(tempBucket, "test", "test", token: TestContext.Current.CancellationToken);
            Assert.True(resp3.IsSuccess);

            using GetObjectResponse resp4 = await client.GetObjectAsync(tempBucket, "test", token: TestContext.Current.CancellationToken);
            Assert.True(resp4.IsSuccess);
            Assert.Equal("test", await resp4.Content.AsStringAsync(token: TestContext.Current.CancellationToken));
        });
    }
}