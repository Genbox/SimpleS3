using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts.Operations;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Internals.Operations;

internal sealed class ObjectOperations(IRequestHandler handler, IEnumerable<IRequestWrapper> requestWrappers, IEnumerable<IResponseWrapper> responseWrappers) : IObjectOperations
{
    private readonly IRequestWrapper[] _requestWrappers = requestWrappers.ToArray();
    private readonly IResponseWrapper[] _responseWrappers = responseWrappers.ToArray();
    public Task<UpdateObjectEncryptionResponse> UpdateObjectEncryptionAsync(UpdateObjectEncryptionRequest request, CancellationToken token = default) => handler.SendRequestAsync<UpdateObjectEncryptionRequest, UpdateObjectEncryptionResponse>(request, token);

    public Task<DeleteObjectResponse> DeleteObjectAsync(DeleteObjectRequest request, CancellationToken token = default) => handler.SendRequestAsync<DeleteObjectRequest, DeleteObjectResponse>(request, token);

    public Task<HeadObjectResponse> HeadObjectAsync(HeadObjectRequest request, CancellationToken token = default) => handler.SendRequestAsync<HeadObjectRequest, HeadObjectResponse>(request, token);

    public Task<DeleteObjectsResponse> DeleteObjectsAsync(DeleteObjectsRequest request, CancellationToken token = default) => handler.SendRequestAsync<DeleteObjectsRequest, DeleteObjectsResponse>(request, token);

    public Task<PutObjectResponse> PutObjectAsync(PutObjectRequest request, CancellationToken token = default)
    {
        if (request.Content != null)
        {
            foreach (IRequestWrapper wrapper in _requestWrappers)
            {
                if (wrapper.IsSupported(request))
                    request.Content = wrapper.Wrap(request.Content, request);
            }
        }

        return handler.SendRequestAsync<PutObjectRequest, PutObjectResponse>(request, token);
    }

    [SuppressMessage("Usage", "IDISP011", Justification = "The response is disposed only on the failure path, which always rethrows; successful responses remain owned by the caller.")]
    public async Task<GetObjectResponse> GetObjectAsync(GetObjectRequest request, CancellationToken token = default)
    {
        GetObjectResponse response = await handler.SendRequestAsync<GetObjectRequest, GetObjectResponse>(request, token);

        try
        {
            foreach (IResponseWrapper wrapper in _responseWrappers)
            {
                if (wrapper.IsSupported(response))
                    response.Content = wrapper.Wrap(response.Content, response);
            }

            return response;
        }
        catch
        {
            try
            {
                response.Dispose();
            }
            catch
            {
                // Preserve the failure that prevented delivery of the response.
            }

            throw;
        }
    }

    public Task<ListObjectsResponse> ListObjectsAsync(ListObjectsRequest request, CancellationToken token = default) => handler.SendRequestAsync<ListObjectsRequest, ListObjectsResponse>(request, token);

    public Task<ListObjectVersionsResponse> ListObjectVersionsAsync(ListObjectVersionsRequest request, CancellationToken token = default) => handler.SendRequestAsync<ListObjectVersionsRequest, ListObjectVersionsResponse>(request, token);

    public Task<RestoreObjectResponse> RestoreObjectAsync(RestoreObjectRequest request, CancellationToken token = default) => handler.SendRequestAsync<RestoreObjectRequest, RestoreObjectResponse>(request, token);

    public Task<CopyObjectResponse> CopyObjectAsync(CopyObjectRequest request, CancellationToken token = default) => handler.SendRequestAsync<CopyObjectRequest, CopyObjectResponse>(request, token);

    public Task<PutObjectAclResponse> PutObjectAclAsync(PutObjectAclRequest request, CancellationToken token = default) => handler.SendRequestAsync<PutObjectAclRequest, PutObjectAclResponse>(request, token);

    public Task<GetObjectAclResponse> GetObjectAclAsync(GetObjectAclRequest request, CancellationToken token = default) => handler.SendRequestAsync<GetObjectAclRequest, GetObjectAclResponse>(request, token);

    public Task<GetObjectAttributesResponse> GetObjectAttributesAsync(GetObjectAttributesRequest request, CancellationToken token = default) => handler.SendRequestAsync<GetObjectAttributesRequest, GetObjectAttributesResponse>(request, token);

    public Task<GetObjectAnnotationResponse> GetObjectAnnotationAsync(GetObjectAnnotationRequest request, CancellationToken token = default) => handler.SendRequestAsync<GetObjectAnnotationRequest, GetObjectAnnotationResponse>(request, token);

    public Task<PutObjectAnnotationResponse> PutObjectAnnotationAsync(PutObjectAnnotationRequest request, CancellationToken token = default) => handler.SendRequestAsync<PutObjectAnnotationRequest, PutObjectAnnotationResponse>(request, token);

    public Task<DeleteObjectAnnotationResponse> DeleteObjectAnnotationAsync(DeleteObjectAnnotationRequest request, CancellationToken token = default) => handler.SendRequestAsync<DeleteObjectAnnotationRequest, DeleteObjectAnnotationResponse>(request, token);

    public Task<ListObjectAnnotationsResponse> ListObjectAnnotationsAsync(ListObjectAnnotationsRequest request, CancellationToken token = default) => handler.SendRequestAsync<ListObjectAnnotationsRequest, ListObjectAnnotationsResponse>(request, token);

    public Task<GetObjectLegalHoldResponse> GetObjectLegalHoldAsync(GetObjectLegalHoldRequest request, CancellationToken token = default) => handler.SendRequestAsync<GetObjectLegalHoldRequest, GetObjectLegalHoldResponse>(request, token);

    public Task<PutObjectLegalHoldResponse> PutObjectLegalHoldAsync(PutObjectLegalHoldRequest request, CancellationToken token = default) => handler.SendRequestAsync<PutObjectLegalHoldRequest, PutObjectLegalHoldResponse>(request, token);

    public Task<GetObjectTaggingResponse> GetObjectTaggingAsync(GetObjectTaggingRequest request, CancellationToken token = default) => handler.SendRequestAsync<GetObjectTaggingRequest, GetObjectTaggingResponse>(request, token);

    public Task<PutObjectTaggingResponse> PutObjectTaggingAsync(PutObjectTaggingRequest request, CancellationToken token = default) => handler.SendRequestAsync<PutObjectTaggingRequest, PutObjectTaggingResponse>(request, token);

    public Task<DeleteObjectTaggingResponse> DeleteObjectTaggingAsync(DeleteObjectTaggingRequest request, CancellationToken token = default) => handler.SendRequestAsync<DeleteObjectTaggingRequest, DeleteObjectTaggingResponse>(request, token);

    public Task<GetObjectRetentionResponse> GetObjectRetentionAsync(GetObjectRetentionRequest request, CancellationToken token = default) => handler.SendRequestAsync<GetObjectRetentionRequest, GetObjectRetentionResponse>(request, token);

    public Task<PutObjectRetentionResponse> PutObjectRetentionAsync(PutObjectRetentionRequest request, CancellationToken token = default) => handler.SendRequestAsync<PutObjectRetentionRequest, PutObjectRetentionResponse>(request, token);
}