using Genbox.SimpleS3.Core.Authentication;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class HeaderOrderTests
{
    [Fact]
    public void SignedHeadersAreSortedByLowercaseCharacterCode()
    {
        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["x-amz-meta-aab"] = "1",
            ["x-amz-meta-A_b"] = "2",
            ["x-amz-meta-a^b"] = "3",
            ["host"] = "example.test"
        };

        Assert.Equal(["host", "x-amz-meta-a^b", "x-amz-meta-a_b", "x-amz-meta-aab"], HeaderWhitelist.FilterHeaders(headers).Select(x => x.Key));
    }
}
