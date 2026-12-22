using System.Globalization;
using System.Net;
using System.Xml;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Misc;
using Genbox.SimpleS3.Core.Network.Responses.S3Types;

namespace Genbox.SimpleS3.Core.Internals.Helpers;

internal static class ParserHelper
{
    // S3-compatible servers such as MinIO send these values empty when they have no value for them.
    // Services add values over time. One unrecognized value must not make the rest of the response unreadable.
    public static StorageClass ParseStorageClass(string value) => Core.Enums.Enums.StorageClass.TryParse(value, out StorageClass result, StorageClassFormat.DisplayName) ? result : StorageClass.Unknown;

    // Configurations are read, edited and written back, so an unrecognized value must fail instead of being dropped.
    public static StorageClass ParseConfiguredStorageClass(string value) => string.IsNullOrWhiteSpace(value) ? StorageClass.Unknown : Core.Enums.Enums.StorageClass.Parse(value, StorageClassFormat.DisplayName);

    public static SseAlgorithm ParseSseAlgorithm(string value) => Core.Enums.Enums.SseAlgorithm.TryParse(value, out SseAlgorithm result, SseAlgorithmFormat.DisplayName) ? result : SseAlgorithm.Unknown;

    public static LockMode ParseLockMode(string value) => Core.Enums.Enums.LockMode.TryParse(value, out LockMode result, LockModeFormat.DisplayName) ? result : LockMode.Unknown;

    public static ReplicationStatus ParseReplicationStatus(string value) => Core.Enums.Enums.ReplicationStatus.TryParse(value, out ReplicationStatus result, ReplicationStatusFormat.DisplayName) ? result : ReplicationStatus.Unknown;

    public static ArchiveStatus ParseArchiveStatus(string value) => Core.Enums.Enums.ArchiveStatus.TryParse(value, out ArchiveStatus result, ArchiveStatusFormat.DisplayName) ? result : ArchiveStatus.Unknown;

    public static ChecksumAlgorithm ParseChecksumAlgorithm(string value) => Core.Enums.Enums.ChecksumAlgorithm.TryParse(value, out ChecksumAlgorithm result, ChecksumAlgorithmFormat.DisplayName, StringComparison.OrdinalIgnoreCase) ? result : ChecksumAlgorithm.Unknown;

    public static void AddChecksumAlgorithm(ICollection<ChecksumAlgorithm> algorithms, string value)
    {
        ChecksumAlgorithm algorithm = ParseChecksumAlgorithm(value);

        if (algorithm != ChecksumAlgorithm.Unknown)
            algorithms.Add(algorithm);
    }

    public static ChecksumType ParseChecksumType(string value) => Core.Enums.Enums.ChecksumType.TryParse(value, out ChecksumType result, ChecksumTypeFormat.DisplayName) ? result : ChecksumType.Unknown;

    public static (bool inProgress, DateTimeOffset? expiresOn) ParseRestoreHeader(string? header)
    {
        if (header == null || !TryParseQuotedParameters(header, out Dictionary<string, string> values))
            return default;

        bool inProgress = false;
        DateTimeOffset? expiresOn = null;
        if (values.TryGetValue("ongoing-request", out string? ongoing) && !bool.TryParse(ongoing, out inProgress))
            return default;

        if (values.TryGetValue("expiry-date", out string? date))
        {
            if (!DateTimeOffset.TryParseExact(date, DateTimeFormats.Rfc1123, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.None, out DateTimeOffset parsed))
                return default;
            expiresOn = parsed;
        }

        return (inProgress, expiresOn);
    }

    private static bool TryParseQuotedParameters(string header, out Dictionary<string, string> values)
    {
        values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int offset = 0;

        while (offset < header.Length)
        {
            int separator = header.IndexOf('=', offset);
            if (separator < 0)
                return false;
            string name = header.Substring(offset, separator - offset).Trim();
            if (name.Length == 0 || name.IndexOfAny([',', '"']) >= 0 || values.ContainsKey(name))
                return false;
            offset = separator + 1;
            while (offset < header.Length && char.IsWhiteSpace(header[offset]))
                offset++;
            if (offset >= header.Length || header[offset] != '"')
                return false;
            int endQuote = header.IndexOf('"', ++offset);
            if (endQuote < 0)
                return false;
            values.Add(name, header.Substring(offset, endQuote - offset));
            offset = endQuote + 1;
            while (offset < header.Length && char.IsWhiteSpace(header[offset]))
                offset++;
            if (offset == header.Length)
                return true;
            if (header[offset++] != ',' || offset == header.Length)
                return false;
        }

        return false;
    }

    public static IDictionary<string, string> ParseMetadata(IDictionary<string, string> headers)
    {
        Dictionary<string, string> metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, string> item in headers)
        {
            if (item.Key.StartsWith(Constants.AmzMetadata, StringComparison.OrdinalIgnoreCase))
                metadata[item.Key.Substring(Constants.AmzMetadata.Length)] = item.Value;
        }

        return metadata;
    }

    public static bool TryParseExpiration(IDictionary<string, string> headers, out (DateTimeOffset expiresOn, string ruleId) data)
    {
        data = default;

        if (!headers.TryGetValue(AmzHeaders.XAmzExpiration, out string? expiration) ||
            !TryParseQuotedParameters(expiration, out Dictionary<string, string> values) ||
            !values.TryGetValue("expiry-date", out string? date) ||
            !values.TryGetValue("rule-id", out string? ruleId) ||
            !DateTimeOffset.TryParseExact(date, DateTimeFormats.Rfc1123, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.None, out DateTimeOffset expiresOn))
            return false;

        data = (expiresOn, WebUtility.UrlDecode(ruleId));
        return true;
    }

    public static S3Identity ParseOwner(XmlReader xmlReader, string elementName = "Owner", bool requireId = true)
    {
        string? id = null;
        string? displayName = null;

        foreach (string name in XmlHelper.ReadChildren(xmlReader))
        {
            switch (name)
            {
                case "ID":
                    id = xmlReader.ReadString();
                    break;
                case "DisplayName":
                    displayName = xmlReader.ReadString();
                    break;
            }
        }

        if (requireId && id == null)
            throw new InvalidOperationException($"Missing required values in {elementName} section");

        return new S3Identity(id ?? string.Empty, string.IsNullOrEmpty(displayName) ? null : displayName);
    }

    public static void ParseTagSet(XmlReader reader, IDictionary<string, string> tags)
    {
        foreach (string name in XmlHelper.ReadChildren(reader))
        {
            if (name != "Tag")
                continue;

            string? key = null;
            string? value = null;

            foreach (string field in XmlHelper.ReadChildren(reader))
            {
                switch (field)
                {
                    case "Key":
                        key = reader.ReadString();
                        break;
                    case "Value":
                        value = reader.ReadString();
                        break;
                }
            }

            if (key == null)
                throw new InvalidOperationException("Missing required values");

            tags.Add(key, value ?? string.Empty);
        }
    }

    public static S3RestoreStatus ParseRestoreStatus(XmlReader reader)
    {
        S3RestoreStatus result = new S3RestoreStatus();

        foreach (string name in XmlHelper.ReadChildren(reader))
        {
            switch (name)
            {
                case "IsRestoreInProgress":
                    result.IsRestoreInProgress = XmlConvert.ToBoolean(reader.ReadString());
                    break;
                case "RestoreExpiryDate":
                    result.RestoreExpiryDate = XmlConvert.ToDateTimeOffset(reader.ReadString());
                    break;
            }
        }

        return result;
    }

    public static (S3Identity? Owner, List<S3Grant> Grants) ParseAccessControlPolicy(XmlReader xmlReader)
    {
        XmlHelper.ReadToDescendant(xmlReader, "AccessControlPolicy");

        S3Identity? owner = null;
        List<S3Grant> grants = [];

        foreach (string name in XmlHelper.ReadElements(xmlReader, "AccessControlPolicy"))
        {
            switch (name)
            {
                case "Owner":
                    owner = ParseOwner(xmlReader);
                    break;
                case "AccessControlList":
                    ParseAcl(grants, xmlReader);
                    break;
            }
        }

        return (owner, grants);
    }

    private static void ParseAcl(List<S3Grant> grants, XmlReader xmlReader)
    {
        foreach (string name in XmlHelper.ReadElements(xmlReader, "AccessControlList"))
        {
            if (name == "Grant")
                grants.Add(ParseGrant(xmlReader));
        }
    }

    public static S3Grant ParseGrant(XmlReader xmlReader)
    {
        S3Grantee? grantee = null;
        S3Permission permission = S3Permission.Unknown;

        foreach (string name in XmlHelper.ReadElements(xmlReader, "Grant"))
        {
            switch (name)
            {
                case "Grantee":
                    grantee = ParseGrantee(xmlReader);
                    break;
                case "Permission":
                    permission = Core.Enums.Enums.S3Permission.Parse(xmlReader.ReadString(), S3PermissionFormat.DisplayName);
                    break;
            }
        }

        return new S3Grant(grantee ?? new S3Grantee(GrantType.Unknown, null, null, null), permission);
    }

    private static S3Grantee ParseGrantee(XmlReader xmlReader)
    {
        const string xsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";
        string? typeValue = xmlReader.GetAttribute("type", xsiNamespace);
        string? id = null;
        string? displayName = null;
        string? uri = null;
        string? emailAddress = null;

        foreach (string name in XmlHelper.ReadElements(xmlReader, "Grantee"))
        {
            switch (name)
            {
                case "Type" when typeValue == null: typeValue = xmlReader.ReadString(); break;
                case "ID": id = xmlReader.ReadString(); break;
                case "DisplayName": displayName = xmlReader.ReadString(); break;
                case "URI": uri = xmlReader.ReadString(); break;
                case "EmailAddress": emailAddress = xmlReader.ReadString(); break;
            }
        }

        GrantType type = string.IsNullOrWhiteSpace(typeValue) ? GrantType.Unknown : Core.Enums.Enums.GrantType.Parse(typeValue);
        return new S3Grantee(type, id, displayName, uri, emailAddress);
    }
}