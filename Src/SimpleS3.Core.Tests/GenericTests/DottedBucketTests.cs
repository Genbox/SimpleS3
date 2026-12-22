using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class DottedBucketTests
{
    [Theory]
    [InlineData("{Scheme}://{Bucket:.}s3.example.test", true, "my.bucket", "https://s3.example.test/my.bucket/key")]
    [InlineData("https://{Bucket:.}s3.example.test", false, "my.bucket", "https://s3.example.test/my.bucket/key")]
    [InlineData("{Scheme}://{Bucket:.}s3.example.test", false, "my.bucket", "http://my.bucket.s3.example.test/key")]
    [InlineData("http://{Bucket:.}s3.example.test", true, "my.bucket", "http://my.bucket.s3.example.test/key")]
    [InlineData("{Scheme}://{Bucket:.}s3.example.test", true, "bucket", "https://bucket.s3.example.test/key")]
    [InlineData("https://my.bucket.example.test", true, "my.bucket", "https://my.bucket.example.test/key")]
    public async Task DottedBucketUsesPathStyleOverTls(string endpoint, bool useTls, string bucket, string expected)
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        GenericS3Config config = new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), endpoint, "region") { NamingMode = NamingMode.VirtualHost, UseTls = useTls };
        using GenericS3Client client = new GenericS3Client(config, driver);

        await client.DeleteObjectAsync(bucket, "key", token: TestContext.Current.CancellationToken);

        Assert.Equal(expected, driver.LastUrl);
        Assert.Equal(new Uri(expected).Host, driver.LastHeaders!["host"]);
    }
}
