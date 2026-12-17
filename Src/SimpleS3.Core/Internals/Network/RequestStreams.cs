using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Network.Requests.Objects;

namespace Genbox.SimpleS3.Core.Internals.Network;

internal sealed class RequestStreams(Stream? original) : IDisposable
{
    private List<Stream>? _owned;
    private PutObjectRequest? _upload;

    [SuppressMessage("Usage", "IDISP008", Justification = "Current identifies the payload. Only entries in the ownership list are disposed.")]
    public Stream? Current { get; private set; }

    public void WrapUpload(IRequest request, IRequestWrapper[] wrappers)
    {
        if (request is not PutObjectRequest put || original == null || wrappers.Length == 0)
            return;

        _upload = put;
        put.Content = Wrap(original, put, wrappers);
    }

    [SuppressMessage("Usage", "IDISP003", Justification = "Each wrapper stays alive until the request finishes.")]
    public Stream Wrap(Stream input, IRequest request, IEnumerable<IRequestWrapper> wrappers)
    {
        foreach (IRequestWrapper wrapper in wrappers)
        {
            if (wrapper.IsSupported(request))
            {
                input = wrapper.Wrap(input, request);
                Track(input);
            }
        }

        return input;
    }

    public void WrapTransport(IRequest request, IRequestStreamWrapper[] wrappers)
    {
        foreach (IRequestStreamWrapper wrapper in wrappers)
        {
            if (Current != null && wrapper.IsSupported(request))
                Track(wrapper.Wrap(Current, request));
        }
    }

    public void Track(Stream? stream)
    {
        Current = stream;
        if (stream == null || ReferenceEquals(stream, original))
            return;

        _owned ??= [];
        foreach (Stream existing in _owned)
        {
            if (ReferenceEquals(existing, stream))
                return;
        }

        _owned.Add(stream);
    }

    public void Dispose()
    {
        if (_upload != null)
            _upload.Content = original;

        if (_owned == null)
            return;

        // The transport may already have disposed the outer layer. Disposing a stream again does nothing.
        for (int i = _owned.Count - 1; i >= 0; i--)
            Release(_owned[i]);

        _owned.Clear();
    }

    [SuppressMessage("Usage", "IDISP007", Justification = "Only streams owned by request preparation are released here.")]
    internal static void Release(Stream stream)
    {
        try
        {
            stream.Dispose();
        }
        catch
        {
            // A cleanup failure must not mask the request failure or strand other layers.
        }
    }
}