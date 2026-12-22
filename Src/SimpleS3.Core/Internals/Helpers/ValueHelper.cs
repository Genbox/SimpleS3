using System.Globalization;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Internals.Enums;
using Genbox.SimpleS3.Core.Internals.Extensions;
using Genbox.SimpleS3.Core.Internals.Misc;

namespace Genbox.SimpleS3.Core.Internals.Helpers;

internal static class ValueHelper
{
    public static int ParseInt(string? value) => int.TryParse(value, NumberStyles.None, NumberFormatInfo.InvariantInfo, out int result) ? result : 0;

    public static long ParseLong(string? value) => long.TryParse(value, NumberStyles.None, NumberFormatInfo.InvariantInfo, out long result) ? result : 0;

    public static bool ParseBool(string? value) => bool.TryParse(value, out bool result) && result;

    public static DateTimeOffset ParseDate(string? value, DateTimeFormat format)
    {
        Validator.RequireNotNullOrWhiteSpace(value);
        return TryParseDate(value, format, out DateTimeOffset result) ? result : DateTimeOffset.MinValue;
    }

    public static bool TryParseDate(string? value, DateTimeFormat format, out DateTimeOffset result)
    {
        string pattern = format switch
        {
            DateTimeFormat.Iso8601Date => DateTimeFormats.Iso8601Date,
            DateTimeFormat.Iso8601DateTime => DateTimeFormats.Iso8601DateTime,
            DateTimeFormat.Iso8601DateTimeExt => DateTimeFormats.Iso8601DateTimeExtendedWithOffset,
            DateTimeFormat.Rfc1123 => DateTimeFormats.Rfc1123,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
        };

        // S3 timestamp formats carrying Z/GMT are parsed and normalized as UTC.
        return DateTimeOffset.TryParseExact(value, pattern, DateTimeFormatInfo.InvariantInfo, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);
    }

    public static byte[]? ParseByteArray(string? value, BinaryEncoding encoding)
    {
        if (value == null)
            return null;

        return encoding switch
        {
            BinaryEncoding.Hex => value.HexDecode(),
            BinaryEncoding.Base64 => Convert.FromBase64String(value),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, null)
        };
    }

    public static string BoolToString(bool value) => value.ToString(CultureInfo.InvariantCulture).ToLowerInvariant();

    public static string IntToString(int value) => value.ToString(NumberFormatInfo.InvariantInfo);

    public static string LongToString(long value) => value.ToString(NumberFormatInfo.InvariantInfo);

    public static string DateToString(DateTime date, DateTimeFormat format) => format switch
    {
        // Formats with a literal Z/GMT must be generated from UTC values.
        DateTimeFormat.Iso8601Date => date.ToUniversalTime().ToString(DateTimeFormats.Iso8601Date, DateTimeFormatInfo.InvariantInfo),
        DateTimeFormat.Iso8601DateTime => date.ToUniversalTime().ToString(DateTimeFormats.Iso8601DateTime, DateTimeFormatInfo.InvariantInfo),
        DateTimeFormat.Iso8601DateTimeExt => date.ToUniversalTime().ToString(DateTimeFormats.Iso8601DateTimeExtended, DateTimeFormatInfo.InvariantInfo),
        DateTimeFormat.Rfc1123 => date.ToUniversalTime().ToString(DateTimeFormats.Rfc1123, DateTimeFormatInfo.InvariantInfo),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
    };

    public static string DateToString(DateTimeOffset date, DateTimeFormat format) => format switch
    {
        DateTimeFormat.Iso8601Date => date.ToUniversalTime().ToString(DateTimeFormats.Iso8601Date, DateTimeFormatInfo.InvariantInfo),
        DateTimeFormat.Iso8601DateTime => date.ToUniversalTime().ToString(DateTimeFormats.Iso8601DateTime, DateTimeFormatInfo.InvariantInfo),
        DateTimeFormat.Iso8601DateTimeExt => date.UtcDateTime.ToString(DateTimeFormats.Iso8601DateTimeExtended, DateTimeFormatInfo.InvariantInfo),
        DateTimeFormat.Rfc1123 => date.ToUniversalTime().ToString(DateTimeFormats.Rfc1123, DateTimeFormatInfo.InvariantInfo),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
    };
}