using System.Xml;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.Network.Responses.S3Types;

namespace Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Objects;

internal sealed class DeleteObjectsResponseMarshal : IResponseMarshal<DeleteObjectsResponse>
{
    public void MarshalResponse(SimpleS3Config config, DeleteObjectsResponse response, IDictionary<string, string> headers, ContentStream responseStream)
    {
        response.RequestCharged = headers.ContainsKey(AmzHeaders.XAmzRequestCharged);

        using XmlReader xmlReader = XmlHelper.CreateReader(responseStream);
        XmlHelper.ReadToDescendant(xmlReader, "DeleteResult");

        foreach (string name in XmlHelper.ReadElements(xmlReader))
        {
            switch (name)
            {
                case "Deleted":
                    ParseDeleted(response, xmlReader);
                    break;
                case "Error":
                    ParseError(response, xmlReader);
                    break;
            }
        }
    }

    private static void ParseDeleted(DeleteObjectsResponse response, XmlReader xmlReader)
    {
        string? key = null;
        string? versionId = null;
        bool deleteMarker = false;
        string? deleteVersionId = null;

        foreach (string name in XmlHelper.ReadElements(xmlReader, "Deleted"))
        {
            switch (name)
            {
                case "Key":
                    key = xmlReader.ReadString();
                    break;
                case "VersionId":
                    versionId = xmlReader.ReadString();
                    break;
                case "DeleteMarker":
                    deleteMarker = ValueHelper.ParseBool(xmlReader.ReadString());
                    break;
                case "DeleteMarkerVersionId":
                    deleteVersionId = xmlReader.ReadString();
                    break;
            }
        }

        response.Deleted.Add(new S3DeletedObject(key, versionId, deleteMarker, deleteVersionId));
    }

    private static void ParseError(DeleteObjectsResponse response, XmlReader xmlReader)
    {
        string? key = null;
        string? versionId = null;
        ErrorCode code = ErrorCode.Unknown;
        string? message = null;

        foreach (string name in XmlHelper.ReadElements(xmlReader, "Error"))
        {
            switch (name)
            {
                case "Key":
                    key = xmlReader.ReadString();
                    break;
                case "VersionId":
                    versionId = xmlReader.ReadString();
                    break;
                case "Code":
                    // The deletes have already run, so an unrecognized code must not discard the result.
                    if (!Abstracts.Enums.Enums.ErrorCode.TryParse(xmlReader.ReadString(), out code))
                        code = ErrorCode.Unknown;
                    break;
                case "Message":
                    message = xmlReader.ReadString();
                    break;
            }
        }

        response.Errors.Add(new S3DeleteError(key, code, message, versionId));
    }
}