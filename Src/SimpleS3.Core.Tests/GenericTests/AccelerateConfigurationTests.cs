using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class AccelerateConfigurationTests
{
    [Theory]
    [InlineData("<AccelerateConfiguration></AccelerateConfiguration>", false)]
    [InlineData("<AccelerateConfiguration />", false)]
    [InlineData("<AccelerateConfiguration><Status>Suspended</Status></AccelerateConfiguration>", false)]
    [InlineData("<AccelerateConfiguration>\n  <Status>Enabled</Status>\n</AccelerateConfiguration>", true)]
    public async Task ReadsStatusWhenPresent(string xml, bool expected)
    {
        using GenericS3Client client = new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), new NullNetworkDriver { ResponseContent = xml });

        GetBucketAccelerateConfigurationResponse response = await client.GetBucketAccelerateConfigurationAsync("bucket", token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        Assert.Equal(expected, response.AccelerateEnabled);
    }
}
