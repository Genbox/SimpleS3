namespace Genbox.SimpleS3.Core.Common.Internals;

/// <summary>A request whose signature can be renewed before it is sent again.</summary>
internal interface IResignableRequest
{
    /// <summary>Renews the timestamp and signature. It is null when the request cannot be signed again.</summary>
    Action? Resign { get; }
}
