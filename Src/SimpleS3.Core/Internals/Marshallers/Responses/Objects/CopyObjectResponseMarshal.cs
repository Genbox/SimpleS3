using System.Xml;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Enums;
using Genbox.SimpleS3.Core.Internals.Errors;
using Genbox.SimpleS3.Core.Internals.Extensions;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Objects;

internal sealed class CopyObjectResponseMarshal : IResponseMarshal<CopyObjectResponse>
{
    public void MarshalResponse(SimpleS3Config config, CopyObjectResponse response, IDictionary<string, string> headers, ContentStream responseStream)
    {
        response.CopySourceVersionId = headers.GetOptionalValue(AmzHeaders.XAmzCopySourceVersionId);

        if (ParserHelper.TryParseExpiration(headers, out (DateTimeOffset expiresOn, string ruleId) data))
        {
            response.LifeCycleExpiresOn = data.expiresOn;
            response.LifeCycleRuleId = data.ruleId;
        }

        response.RequestCharged = headers.ContainsKey(AmzHeaders.XAmzRequestCharged);

        if (headers.TryGetHeader(AmzHeaders.XAmzSse, out string? sseHeader))
            response.SseAlgorithm = Core.Enums.Enums.SseAlgorithm.Parse(sseHeader, SseAlgorithmFormat.DisplayName);

        response.SseKmsKeyId = headers.GetOptionalValue(AmzHeaders.XAmzSseAwsKmsKeyId);
        response.BucketKeyEnabled = headers.GetHeaderNullableBool(AmzHeaders.XAmzSseBucketKeyEnabled);
        response.SseContext = headers.GetOptionalValue(AmzHeaders.XAmzSseContext);

        if (headers.TryGetHeader(AmzHeaders.XAmzSseCustomerAlgorithm, out string? sseAlgorithm))
            response.SseCustomerAlgorithm = Core.Enums.Enums.SseCustomerAlgorithm.Parse(sseAlgorithm, SseCustomerAlgorithmFormat.DisplayName);

        response.SseCustomerKeyMd5 = headers.GetHeaderByteArray(AmzHeaders.XAmzSseCustomerKeyMd5, BinaryEncoding.Base64);

        response.VersionId = headers.GetOptionalValue(AmzHeaders.XAmzVersionId);
        using XmlReader xmlReader = XmlHelper.CreateReader(responseStream);

        // S3-002: CopyObject can report an Error document with HTTP 200.
        if (xmlReader.MoveToContent() == XmlNodeType.Element && xmlReader.LocalName == "Error")
        {
            response.IsSuccess = false;
            response.Error = ErrorHandler.Create(xmlReader);
            return;
        }

        if (xmlReader.LocalName != "CopyObjectResult")
            XmlHelper.ReadToDescendant(xmlReader, "CopyObjectResult");

        foreach (string name in XmlHelper.ReadElements(xmlReader))
        {
            ChecksumAlgorithm algorithm = ChecksumHelper.GetXmlAlgorithm(name);

            if (algorithm != ChecksumAlgorithm.Unknown)
            {
                response.ChecksumAlgorithm = algorithm;
                response.Checksum = ChecksumHelper.ParseHash(xmlReader.ReadString());
                continue;
            }

            switch (name)
            {
                case "ETag":
                    response.ETag = xmlReader.ReadString();
                    break;
                case "LastModified":
                    response.LastModified = ValueHelper.ParseDate(xmlReader.ReadString(), DateTimeFormat.Iso8601DateTimeExt);
                    break;
                case "ChecksumType":
                    response.ChecksumType = Core.Enums.Enums.ChecksumType.Parse(xmlReader.ReadString(), ChecksumTypeFormat.DisplayName);
                    break;
            }
        }
    }
}