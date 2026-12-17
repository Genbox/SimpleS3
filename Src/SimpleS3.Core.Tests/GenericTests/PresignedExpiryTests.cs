using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class PresignedExpiryTests
{
    [Theory]
    [InlineData(10_000_000L, "1")]
    [InlineData(605_000_000L, "60")]
    [InlineData(6_047_999_999_999L, "604799")]
    [InlineData(6_048_000_000_000L, "604800")]
    public void ExpiryUsesWholeSecondsWithoutRoundingUp(long ticks, string expected)
    {
        using GenericS3Client client = CreateClient();
        GetObjectRequest request = new GetObjectRequest("bucket", "key");

        string url = client.SignRequest(request, TimeSpan.FromTicks(ticks));

        Assert.Equal(expected, request.QueryParameters["X-Amz-Expires"]);
        Assert.Contains("X-Amz-Expires=" + expected + "&", url, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(0L)]
    [InlineData(9_999_999L)]
    [InlineData(6_048_000_000_001L)]
    public void ExpiryOutsideS3RangeIsRejected(long ticks)
    {
        using GenericS3Client client = CreateClient();
        GetObjectRequest request = new GetObjectRequest("bucket", "key");

        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => client.SignRequest(request, TimeSpan.FromTicks(ticks)));

        Assert.Equal("expiresIn", error.ParamName);
        Assert.Empty(request.QueryParameters);
    }

    private static GenericS3Client CreateClient() => new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), new NullNetworkDriver());
}