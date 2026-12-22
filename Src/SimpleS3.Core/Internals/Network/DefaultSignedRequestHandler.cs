using System.Globalization;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Authentication;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Factories;
using Genbox.SimpleS3.Core.Abstracts.Features;
using Genbox.SimpleS3.Core.Abstracts.Provider;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Authentication;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Internals.Authentication;
using Genbox.SimpleS3.Core.Internals.Builders;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Internals.Misc;
using Genbox.SimpleS3.Core.Network.Requests;
using Genbox.SimpleS3.Core.Network.Requests.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Core.Internals.Network;

internal sealed partial class DefaultSignedRequestHandler : ISignedRequestHandler
{
    private readonly QueryParameterAuthorizationBuilder _authBuilder;
    private readonly SimpleS3Config _config;
    private readonly IEndpointBuilder _endpointBuilder;
    private readonly IMarshalFactory _marshaller;
    private readonly IResponseHandler _responseHandler;
    private readonly IScopeBuilder _scopeBuilder;

    public DefaultSignedRequestHandler(IOptions<SimpleS3Config> options, IMarshalFactory marshaller, IScopeBuilder scopeBuilder, QueryParameterAuthorizationBuilder authBuilder, IEndpointBuilder endpointBuilder, IResponseHandler responseHandler, ILogger<DefaultSignedRequestHandler> logger)
    {
        Validator.RequireNotNull(options);
        Validator.RequireNotNull(authBuilder);
        Validator.RequireNotNull(logger);

        _config = options.Value;
        _marshaller = marshaller;
        _authBuilder = authBuilder;
        _endpointBuilder = endpointBuilder;
        _responseHandler = responseHandler;
        _logger = logger;
        _scopeBuilder = scopeBuilder;
    }

    public string SignRequest<TReq>(TReq request, TimeSpan expiresIn) where TReq : IRequest
    {
        if (_config.Credentials == null)
            throw new InvalidOperationException("You cannot pre-sign requests without first providing credentials");

        try
        {
            if (expiresIn < TimeSpan.FromSeconds(1) || expiresIn > TimeSpan.FromDays(7))
                throw new ArgumentOutOfRangeException(nameof(expiresIn), expiresIn, "Presigned expiry must be between one second and seven days.");

            // SigV4 requires integer seconds. Use ticks to avoid floating-point rounding at the boundaries.
            long expirySeconds = expiresIn.Ticks / TimeSpan.TicksPerSecond;
            request.Timestamp = DateTimeOffset.UtcNow;
            request.RequestId = Guid.NewGuid();

            if (request is BaseRequest reusableRequest)
                reusableRequest.ClearTransportState();

            using var streams = new RequestStreams((request as IHasContent)?.Content);
            streams.Track(_marshaller.MarshalRequest(_config, request));

            HandlingRequest(typeof(TReq).Name, request.RequestId);

            (string host, string url, string canonicalPath) = RequestHelper.ResolveTarget(_endpointBuilder, _config, request);
            request.SetHeader(HttpHeaders.Host, host);

            string scope = _scopeBuilder.CreateScope(SigningConstants.S3Service, request.Timestamp);
            request.SetQueryParameter(AmzParameters.XAmzAlgorithm, SigningConstants.AlgorithmTag);
            request.SetQueryParameter(AmzParameters.XAmzCredential, _config.Credentials.KeyId + '/' + scope);
            request.SetQueryParameter(AmzParameters.XAmzDate, request.Timestamp.ToString(DateTimeFormats.Iso8601DateTime, DateTimeFormatInfo.InvariantInfo));
            request.SetQueryParameter(AmzParameters.XAmzExpires, expirySeconds.ToString(NumberFormatInfo.InvariantInfo));

            if (request is BaseRequest baseRequest)
            {
                baseRequest.CanonicalPath = canonicalPath;
                baseRequest.RemoveQueryParameter(AmzParameters.XAmzSecurityToken);
                baseRequest.RemoveQueryParameter(AmzParameters.XAmzSignature);
            }

            if (_config.Credentials is ISessionAccessKey sessionCredentials)
                request.SetQueryParameter(AmzParameters.XAmzSecurityToken, sessionCredentials.SessionToken);
            request.SetQueryParameter(AmzParameters.XAmzSignedHeaders, string.Join(";", HeaderWhitelist.FilterHeaders(request.Headers, true).Select(x => x.Key)));

            //Copy all headers to query parameters
            foreach (KeyValuePair<string, string> header in request.Headers)
            {
                if (header.Key == HttpHeaders.Host)
                    continue;

                request.SetQueryParameter(header.Key.ToLowerInvariant(), header.Value);
            }

            _authBuilder.BuildAuthorization(request, SigningConstants.S3Service);

            return RequestHelper.AppendQueryParameters(url, request);
        }
        finally
        {
            if (request is IContainSensitiveMaterial sensitive)
                sensitive.ClearSensitiveMaterial();
        }
    }

    public Task<TResp> SendRequestAsync<TResp>(string url, HttpMethodType httpMethod, Stream? content = null, IDictionary<string, string>? headers = null, CancellationToken token = default) where TResp : IResponse, new()
    {
        SignedRequest req = new SignedRequest(httpMethod);
        RestoreSignedHeaders(req, url);

        if (headers != null)
        {
            foreach (KeyValuePair<string, string> header in headers)
                req.SetHeader(header.Key.ToLowerInvariant(), header.Value);
        }

        return _responseHandler.HandleResponseAsync<SignedRequest, TResp>(req, url, content, token);
    }

    private static void RestoreSignedHeaders(SignedRequest request, string url)
    {
        Dictionary<string, string> parameters = UrlHelper.ReadQueryParameters(url);
        if (!parameters.TryGetValue(AmzParameters.XAmzSignedHeaders, out string? signedHeaders))
            return;

        // SignRequest carries header values in the query. Restore only those required by the signature;
        // arbitrary S3 query parameters must not become HTTP headers. HttpClient supplies Host from the URL.
        foreach (string header in signedHeaders.Split(';'))
        {
            string name = header.ToLowerInvariant();
            if (name != HttpHeaders.Host && HeaderWhitelist.ShouldSignPresignedHeader(name) && parameters.TryGetValue(name, out string? value))
                request.SetHeader(name, value);
        }
    }
}