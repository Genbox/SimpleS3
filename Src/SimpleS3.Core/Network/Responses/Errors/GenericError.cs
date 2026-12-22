using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Response;
using JetBrains.Annotations;

namespace Genbox.SimpleS3.Core.Network.Responses.Errors;

/// <summary>Provides the <c>GenericError</c> API.</summary>
[PublicAPI]
public class GenericError : IError
{
    /// <summary>Provides the <c>GenericError</c> API.</summary>
    [SuppressMessage("Design", "CA1062", Justification = "Reading the error fields rejects a null lookup before constructing the error data.")]
    public GenericError(IDictionary<string, string> lookup)
    {
        lookup.TryGetValue("Code", out string? rawCode);
        lookup.TryGetValue("Message", out string? message);

        ErrorCode code = ErrorCode.Unknown;
        bool knownCode = rawCode != null && Abstracts.Enums.Enums.ErrorCode.TryParse(rawCode, out code);
        Code = knownCode ? code : ErrorCode.Unknown;
        Message = message ?? string.Empty;

        Data = new Dictionary<string, string>(lookup.Count, StringComparer.OrdinalIgnoreCase);

        if (!knownCode && rawCode != null)
            Data.Add("Code", rawCode);

        foreach (KeyValuePair<string, string> pair in lookup)
        {
            if (pair.Key is "Message" or "Code")
                continue;

            Data.Add(pair);
        }
    }

    /// <summary>Provides the <c>Code</c> API.</summary>
    public ErrorCode Code { get; }

    /// <summary>Provides the <c>Message</c> API.</summary>
    public string Message { get; }

    /// <summary>Additional service error fields. For an unrecognized error code, the original string is retained under the Code key.</summary>
    public IDictionary<string, string> Data { get; }

    /// <summary>Provides the <c>GetErrorDetails</c> API.</summary>
    public virtual string GetErrorDetails() => string.Empty;
}