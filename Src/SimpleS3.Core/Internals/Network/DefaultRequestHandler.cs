using System.Diagnostics.CodeAnalysis;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Authentication;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Factories;
using Genbox.SimpleS3.Core.Abstracts.Features;
using Genbox.SimpleS3.Core.Abstracts.Provider;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Internals.Authentication;
using Genbox.SimpleS3.Core.Internals.Builders;
using Genbox.SimpleS3.Core.Internals.Enums;
using Genbox.SimpleS3.Core.Internals.Extensions;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Requests;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Core.Internals.Network;

/// <summary>Handles common request and response logic before sending to transport drivers.</summary>
internal sealed partial class DefaultRequestHandler : IRequestHandler
{
    private readonly HeaderAuthorizationBuilder _authBuilder;
    private readonly SimpleS3Config _config;
    private readonly IEndpointBuilder _endpointBuilder;
    private readonly IMarshalFactory _marshaller;
    private readonly IRequestStreamWrapper[] _requestStreamWrappers;
    private readonly IRequestWrapper[] _requestWrappers;
    private readonly IRequestValidatorFactory _requestValidator;
    private readonly IResponseHandler _responseHandler;

    public DefaultRequestHandler(IOptions<SimpleS3Config> options, IRequestValidatorFactory validator, IMarshalFactory marshaller, IResponseHandler responseHandler, HeaderAuthorizationBuilder authBuilder, IEndpointBuilder endpointBuilder, ILogger<DefaultRequestHandler> logger, IEnumerable<IRequestStreamWrapper> requestStreamWrappers, IEnumerable<IRequestWrapper> requestWrappers)
    {
        Validator.RequireNotNull(options);
        Validator.RequireNotNull(validator);
        Validator.RequireNotNull(marshaller);
        Validator.RequireNotNull(responseHandler);
        Validator.RequireNotNull(authBuilder);
        Validator.RequireNotNull(logger);

        _requestValidator = validator;
        _config = options.Value;
        _responseHandler = responseHandler;
        _authBuilder = authBuilder;
        _endpointBuilder = endpointBuilder;
        _marshaller = marshaller;
        _logger = logger;

        _requestStreamWrappers = requestStreamWrappers.ToArray();
        _requestWrappers = requestWrappers.ToArray();
    }

    [SuppressMessage("Usage", "CA2025", Justification = "The streams are disposed here only when preparation throws, before the send has started.")]
    [SuppressMessage("Usage", "IDISP001", Justification = "SendPreparedAsync owns the streams after synchronous preparation.")]
    public Task<TResp> SendRequestAsync<TReq, TResp>(TReq request, CancellationToken token = default) where TReq : IRequest where TResp : IResponse, new()
    {
        var streams = new RequestStreams((request as IHasContent)?.Content);
        string url;
        try
        {
            token.ThrowIfCancellationRequested();
            request.Timestamp = DateTimeOffset.UtcNow;
            request.RequestId = Guid.NewGuid();

            if (request is BaseRequest baseRequest)
                baseRequest.ClearTransportState();

            HandlingRequest(typeof(TReq).Name, request.RequestId);
            streams.WrapUpload(request, _requestWrappers);
            streams.Track(_marshaller.MarshalRequest(_config, request));
            _requestValidator.ValidateAndThrow(request);

            (string host, string baseUrl, string canonicalPath) = RequestHelper.ResolveTarget(_endpointBuilder, _config, request);
            request.SetHeader(HttpHeaders.Host, host);
            if (request is BaseRequest preparedRequest)
                preparedRequest.CanonicalPath = canonicalPath;

            request.SetHeader(AmzHeaders.XAmzDate, request.Timestamp, DateTimeFormat.Iso8601DateTime);

            if (_config.Credentials is ISessionAccessKey sessionCredentials)
                request.SetHeader(AmzHeaders.XAmzSecurityToken, sessionCredentials.SessionToken);

            streams.WrapTransport(request, _requestStreamWrappers);
            ChecksumHelper.ApplyContentChecksum(request, streams.Current);

            if (!request.Headers.TryGetValue(AmzHeaders.XAmzContentSha256, out string? contentHash))
            {
                if (_config.PayloadSignatureMode == SignatureMode.Unsigned)
                    contentHash = "UNSIGNED-PAYLOAD";
                else
                    contentHash = streams.Current == null ? Constants.EmptySha256 : CryptoHelper.Sha256Hash(streams.Current, true).HexEncode();

                request.SetHeader(AmzHeaders.XAmzContentSha256, contentHash);
            }

            ContentSha256(contentHash);

            //We add the authorization header here because we need ALL other headers to be present when we do
            if (_config.Credentials != null)
                _authBuilder.BuildAuthorization(request, SigningConstants.S3Service);

            url = RequestHelper.AppendQueryParameters(baseUrl, request);
        }
        catch
        {
            streams.Dispose();
            if (request is IContainSensitiveMaterial sensitive)
                sensitive.ClearSensitiveMaterial();
            throw;
        }

        return SendPreparedAsync<TReq, TResp>(request, url, streams, token);
    }

    [SuppressMessage("Usage", "IDISP007", Justification = "Ownership of the prepared streams moves here once preparation succeeds.")]
    private async Task<TResp> SendPreparedAsync<TReq, TResp>(TReq request, string url, RequestStreams streams, CancellationToken token) where TReq : IRequest where TResp : IResponse, new()
    {
        try
        {
            return await _responseHandler.HandleResponseAsync<TReq, TResp>(request, url, streams.Current, token);
        }
        finally
        {
            streams.Dispose();
        }
    }
}