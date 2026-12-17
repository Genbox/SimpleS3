using System.Xml;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Factories;
using Genbox.SimpleS3.Core.Abstracts.Features;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Common.Exceptions;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Core.Internals.Enums;
using Genbox.SimpleS3.Core.Internals.Errors;
using Genbox.SimpleS3.Core.Internals.Extensions;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Buckets;
using Genbox.SimpleS3.Core.Network.Responses.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Core.Internals.Network;

/// <summary>Provides the <c>DefaultResponseHandler</c> API.</summary>
public partial class DefaultResponseHandler : IResponseHandler
{
    private readonly SimpleS3Config _config;
    private readonly IMarshalFactory _marshaller;
    private readonly INetworkDriver _networkDriver;
    private readonly IPostMapperFactory _postMapper;

    /// <summary>Provides the <c>DefaultResponseHandler</c> API.</summary>
    public DefaultResponseHandler(IOptions<SimpleS3Config> options, IRequestValidatorFactory validator, IMarshalFactory marshaller, IPostMapperFactory postMapper, INetworkDriver networkDriver, ILogger<DefaultResponseHandler> logger)
    {
        Validator.RequireNotNull(options);
        Validator.RequireNotNull(validator);
        Validator.RequireNotNull(marshaller);
        Validator.RequireNotNull(networkDriver);
        Validator.RequireNotNull(logger);

        _networkDriver = networkDriver;
        _postMapper = postMapper;
        _logger = logger;
        _marshaller = marshaller;
        _config = options.Value;
    }

    /// <summary>Provides the <c>HandleResponseAsync&lt;TReq,TResp&gt;</c> API.</summary>
    public async Task<TResp> HandleResponseAsync<TReq, TResp>(TReq request, string url, Stream? requestStream, CancellationToken token) where TReq : IRequest where TResp : IResponse, new()
    {
        SendingRequest(url);

        HttpResponse httpResp;

        try
        {
            httpResp = await _networkDriver.SendRequestAsync<TResp>(request, url, requestStream, token);
        }
        finally
        {
            //Clear sensitive material from the request
            if (request is IContainSensitiveMaterial sensitive)
                sensitive.ClearSensitiveMaterial();
        }

        IDictionary<string, string> headers = httpResp.Headers;
        int statusCode = httpResp.StatusCode;

        ContentStream? responseStream = httpResp.Content;

        try
        {
            TResp response = new TResp();
            response.StatusCode = statusCode;
            response.ContentLength = headers.GetHeaderLong(HttpHeaders.ContentLength);
            response.ConnectionClosed = headers.GetOptionalValue(HttpHeaders.Connection)?.Split(',').Any(value => value.Trim().Equals("close", StringComparison.OrdinalIgnoreCase)) == true;
            response.Date = headers.GetHeaderDate(HttpHeaders.Date, DateTimeFormat.Rfc1123);
            response.Server = headers.GetOptionalValue(HttpHeaders.Server);
            response.ResponseId = headers.GetOptionalValue(AmzHeaders.XAmzId2);
            response.RequestId = headers.GetOptionalValue(AmzHeaders.XAmzRequestId);

            // S3-001: HTTP success is strictly the inclusive 200-299 range.
            response.IsSuccess = statusCode >= 200 && statusCode < 300;

            bool transfersContentOwnership = response.IsSuccess && response is IHasContent;

            if (!response.IsSuccess)
            {
                if (response is HeadBucketResponse)
                    _marshaller.MarshalResponse(_config, response, headers, ContentStream.Null);

                if (responseStream != null)
                    await ReadErrorAsync(response, responseStream, token);
            }
            else if (transfersContentOwnership || responseStream == null || !_marshaller.ReadsBody<TResp>())
                _marshaller.MarshalResponse(_config, response, headers, responseStream ?? ContentStream.Null);
            else
            {
                // Once the body arrives, finish mapping so callers can clean up completed operations.
                using MemoryStream body = new MemoryStream();
                await responseStream.CopyToAsync(body, 81920, token);
                body.Position = 0;
                using ContentStream buffered = new ContentStream(body, body.Length);
                _marshaller.MarshalResponse(_config, response, headers, buffered);
            }

            _postMapper.PostMap(_config, request, response);

            if (_config.ThrowExceptionOnError && !response.IsSuccess)
                throw new S3RequestException(response, $"Received error: '{response.Error?.Message}'. Details: '{response.Error?.GetErrorDetails()}'");

            if (!transfersContentOwnership)
                responseStream?.Dispose();

            return response;
        }
        catch
        {
            try
            {
                responseStream?.Dispose();
            }
            catch
            {
                // Cleanup must not replace the exception that prevented delivery of the response.
            }

            throw;
        }
    }

    private async Task ReadErrorAsync(IResponse response, ContentStream stream, CancellationToken token)
    {
        try
        {
            using MemoryStream body = new MemoryStream();
            await stream.CopyToAsync(body, 81920, token);
            if (body.Length == 0)
                return;

            body.Position = 0;
            using XmlReader reader = XmlHelper.CreateReader(body);
            response.Error = ErrorHandler.Create(reader);
            ReceivedError(response.Error.Message, response.Error.GetErrorDetails());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            FailedToMapError(ex);
        }
    }
}