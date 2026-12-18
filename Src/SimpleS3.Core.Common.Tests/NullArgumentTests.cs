using Genbox.SimpleS3.Core.Common.Extensions;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Validation;

namespace Genbox.SimpleS3.Core.Common.Tests;

public class NullArgumentTests
{
    [Fact]
    public void TypeHelperValidatesBeforeEnumeration()
    {
        Assert.Equal("type", Assert.Throws<RequireException>(() => TypeHelper.GetTypesInheritedFrom(null!)).CallerArgument);
        Assert.Equal("type", Assert.Throws<RequireException>(() => TypeHelper.GetInstanceTypesInheritedFrom(null!)).CallerArgument);
    }

    [Fact]
    public void StringExtensionsRejectNull()
    {
        Assert.Equal("str", Assert.Throws<RequireException>(() => StringExtensions.Contains(null!, 'a')).CallerArgument);
        Assert.Equal("str", Assert.Throws<RequireException>(() => StringExtensions.EndsWith(null!, 'a')).CallerArgument);
    }
}
