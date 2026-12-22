using System.Xml;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Internals.Errors;
using Genbox.SimpleS3.Core.Network.Responses.Errors;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class MalformedErrorTests
{
    [Theory]
    [InlineData("<Error><Code>AccessDenied</Code></Error>", ErrorCode.AccessDenied, "")]
    [InlineData("<Error><Message>details</Message></Error>", ErrorCode.Unknown, "details")]
    [InlineData("<Error />", ErrorCode.Unknown, "")]
    [InlineData("<Error><Code>AccessDenied</Code><Message>first</Message><Message>second</Message></Error>", ErrorCode.AccessDenied, "first")]
    public void MissingAndRepeatedFieldsAreAccepted(string xml, ErrorCode code, string message)
    {
        using StringReader text = new StringReader(xml);
        using XmlReader reader = XmlReader.Create(text);

        GenericError error = ErrorHandler.Create(reader);

        Assert.Equal(code, error.Code);
        Assert.Equal(message, error.Message);
    }
}
