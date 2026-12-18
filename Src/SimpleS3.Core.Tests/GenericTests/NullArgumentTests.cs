using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Extensions;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class NullArgumentTests
{
    [Fact]
    public async Task DeleteObjectAsyncRejectsNullClientLikeOtherArguments()
    {
        RequireException e = await Assert.ThrowsAsync<RequireException>(() => ObjectClientExtensions.DeleteObjectAsync(null!, "bucket", "key", token: TestContext.Current.CancellationToken));
        Assert.Equal("client", e.CallerArgument);
    }

    [Fact]
    public void DeleteObjectsAsyncRejectsNullClientLikeOtherArguments()
    {
        // DeleteObjectsAsync is not async, so the check throws before a task is returned.
        RequireException e = Assert.Throws<RequireException>(void () => _ = ObjectClientExtensions.DeleteObjectsAsync(null!, "bucket", ["key"], token: TestContext.Current.CancellationToken));
        Assert.Equal("client", e.CallerArgument);
    }
}