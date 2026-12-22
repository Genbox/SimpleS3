using System.Xml;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Errors;

namespace Genbox.SimpleS3.Core.Internals.Errors;

internal static class ErrorHandler
{
    internal static bool TryReadEmbeddedError(XmlReader reader, IResponse response)
    {
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "Error")
            return false;

        response.IsSuccess = false;
        response.Error = Create(reader);
        return true;
    }

    internal static GenericError Create(XmlReader xmlReader)
    {
        Dictionary<string, string> lookup = new Dictionary<string, string>(StringComparer.Ordinal);

        // Embedded HTTP-200 errors may already be positioned on the Error root.
        if (xmlReader.NodeType != XmlNodeType.Element || xmlReader.LocalName != "Error")
            XmlHelper.ReadToDescendant(xmlReader, "Error");

        foreach (string name in XmlHelper.ReadChildren(xmlReader))
        {
            // Providers do not always follow the schema. A malformed error must still be reported as an error.
            if (!lookup.ContainsKey(name))
                lookup.Add(name, xmlReader.ReadString());
        }

        lookup.TryGetValue("Code", out string? code);

        return code switch
        {
            "HeadersNotSigned" => new HeadersNotSignedError(lookup),
            "MethodNotAllowed" => new MethodNotAllowedError(lookup),
            "XAmzContentSHA256Mismatch" => new XAmzContentSha256MismatchError(lookup),
            "InvalidBucketName" => new InvalidBucketNameError(lookup),
            "BucketAlreadyExists" => new BucketAlreadyExistsError(lookup),
            "InvalidArgument" => new InvalidArgumentError(lookup),
            "TooManyBuckets" => new TooManyBucketsError(lookup),
            "NoSuchBucket" => new NoSuchBucketError(lookup),
            "BucketNotEmpty" => new BucketNotEmptyError(lookup),
            "PreconditionFailed" => new PreconditionFailedError(lookup),
            _ => new GenericError(lookup)
        };
    }
}
