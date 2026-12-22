using System.Globalization;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Internals.Enums;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Internals.Xml;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;

namespace Genbox.SimpleS3.Core.Internals.Marshallers.Requests.Objects;

internal sealed class DeleteObjectsRequestMarshal : IRequestMarshal<DeleteObjectsRequest>
{
    public Stream MarshalRequest(DeleteObjectsRequest request, SimpleS3Config config)
    {
        request.SetQueryParameter(AmzParameters.Delete, string.Empty);

        // Object keys can contain characters that XML discourages. Such objects must still be possible to delete.
        FastXmlWriter xml = new FastXmlWriter(512, discouragedChars: XmlCharMode.EntityEncode);
        xml.WriteStartElement("Delete");

        if (request.Quiet)
            xml.WriteElement("Quiet", true);

        foreach (S3DeleteInfo info in request.Objects)
        {
            xml.WriteStartElement("Object");
            xml.WriteElement("Key", info.ObjectKey);

            if (info.VersionId != null)
                xml.WriteElement("VersionId", info.VersionId);

            if (info.ETag != null)
                xml.WriteElement("ETag", info.ETag);

            if (info.LastModifiedTime.HasValue)
                xml.WriteElement("LastModifiedTime", ValueHelper.DateToString(info.LastModifiedTime.Value, DateTimeFormat.Rfc1123));

            if (info.Size.HasValue)
                xml.WriteElement("Size", info.Size.Value.ToString(CultureInfo.InvariantCulture));

            xml.WriteEndElement("Object");
        }

        xml.WriteEndElement("Delete");
        return new MemoryStream(xml.GetBytes());
    }
}