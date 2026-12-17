using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Internals.Operations;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class ResponseWrapperTests
{
    [Fact]
    public async Task UnsupportedWrapperIsSkippedAndContentRemainsCallerOwned()
    {
        await using MemoryStream stream = new MemoryStream([1]);
        using GetObjectResponse response = new GetObjectResponse { IsSuccess = true, Content = new ContentStream(stream, 1) };
        ObjectOperations operations = new ObjectOperations(new ResponseHandler(response), [], [new RejectingWrapper(false)]);

        using GetObjectResponse result = await operations.GetObjectAsync(new GetObjectRequest("bucket", "key"), TestContext.Current.CancellationToken);

        Assert.Same(response, result);
        Assert.True(stream.CanRead);
        Assert.Equal(1, result.Content.ReadByte());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("Usage", "IDISP005", Justification = "The asserted operation throws and disposes the response rather than returning it.")]
    public async Task WrapperFailureDisposesCurrentContentChain(bool wrapFirst)
    {
        await using MemoryStream stream = new MemoryStream([1]);
        using GetObjectResponse response = new GetObjectResponse { IsSuccess = true, Content = new ContentStream(stream, 1) };
        using OwningWrapper first = new OwningWrapper();
        IResponseWrapper[] wrappers = wrapFirst ? [first, new RejectingWrapper(true)] : [new RejectingWrapper(true)];
        ObjectOperations operations = new ObjectOperations(new ResponseHandler(response), [], wrappers);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => operations.GetObjectAsync(new GetObjectRequest("bucket", "key"), TestContext.Current.CancellationToken));

        Assert.Equal("Cannot decode this response", error.Message);
        Assert.False(stream.CanRead);
        Assert.Equal(wrapFirst, first.Disposed);
    }

    private sealed class ResponseHandler(GetObjectResponse response) : IRequestHandler
    {
        public Task<TResp> SendRequestAsync<TReq, TResp>(TReq request, CancellationToken token = default) where TReq : IRequest where TResp : IResponse, new() => Task.FromResult((TResp)(object)response);
    }

    private sealed class RejectingWrapper(bool supported) : IResponseWrapper
    {
        public bool IsSupported(IResponse response) => supported;
        public ContentStream Wrap(ContentStream input, IResponse response) => throw new InvalidOperationException("Cannot decode this response");
    }

    private sealed class OwningWrapper : IResponseWrapper, IDisposable
    {
        public bool Disposed { get; private set; }
        public bool IsSupported(IResponse response) => true;
        [SuppressMessage("Usage", "IDISP005", Justification = "ContentStream owns the input and the supplied owner.")]
        public ContentStream Wrap(ContentStream input, IResponse response) => new ContentStream(input, 1, this);
        public void Dispose() => Disposed = true;
    }
}