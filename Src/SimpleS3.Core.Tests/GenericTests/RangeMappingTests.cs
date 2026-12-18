using Genbox.SimpleS3.Core.Internals.Marshallers.Requests;
using Genbox.SimpleS3.Core.Network.Requests.Objects;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class RangeMappingTests
{
    [Fact]
    public void UnusableRangeNamesTheRequest()
    {
        GetObjectRequest request = new GetObjectRequest("bucket", "key");
        request.Range.Add(-1, 5);
        Assert.True(request.Range.HasData());

        ArgumentException ex = Assert.Throws<ArgumentException>(() => GenericRequestMapper.Map(request));
        Assert.Equal("req", ex.ParamName);
    }
}
