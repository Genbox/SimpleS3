using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Xml.Linq;
using Genbox.SimpleS3.ProviderTests.Code;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Network.Requests.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Extensions.HttpClientFactory;
using Genbox.SimpleS3.Extensions.ProfileManager.Abstracts;
using Genbox.SimpleS3.Utility.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.ProviderTests.Multipart;

public class UploadPartCopyEmbeddedErrorLiveTests : TestBase
{
    [Fact]
    public async Task ProbeAwsEmbeddedCopyError()
    {
        const S3Provider provider = S3Provider.AmazonS3;
        string profileName = UtilityHelper.GetProfileName(provider);
        string auditDirectory = Path.Combine(AppContext.BaseDirectory, "NetworkAudit", $"copy-error-probe-{Guid.NewGuid():N}", "AmazonS3");
        await using ServiceProvider services = UtilityHelper.CreateSimpleS3(provider, profileName, false, config => config.ThrowExceptionOnError = false, collection =>
        {
            ServiceDescriptor transport = collection.Last(x => x.ServiceType == typeof(INetworkDriver));
            collection.Remove(transport);
            collection.AddSingleton(sp => (HttpClientFactoryNetworkDriver)transport.ImplementationFactory!(sp));
            collection.AddSingleton(sp => new CapturingCopyDriver(new AuditingNetworkDriver(sp.GetRequiredService<HttpClientFactoryNetworkDriver>(), auditDirectory)));
            collection.AddSingleton<INetworkDriver>(sp => sp.GetRequiredService<CapturingCopyDriver>());
        });

        if (services.GetRequiredService<IProfileManager>().GetProfile(profileName) == null)
            Assert.Skip($"Live AWS probe requires the {profileName} profile. No AWS request was made.");

        ISimpleClient client = services.GetRequiredService<ISimpleClient>();
        CapturingCopyDriver capture = services.GetRequiredService<CapturingCopyDriver>();
        TestContext.Current.TestOutputHelper?.WriteLine($"Raw AWS exchanges: {auditDirectory}");
        List<string> observations = [];
        bool observedEmbeddedError = false;

        await CreateTempBucketAsync(provider, client, async bucket =>
        {
            CancellationToken token = TestContext.Current.CancellationToken;
            const int sourceLength = 6 * 1024 * 1024;
            await using MemoryStream source = new MemoryStream(new byte[sourceLength]);
            PutObjectResponse put = await client.PutObjectAsync(bucket, "source", source, token: token);
            Assert.True(put.IsSuccess, put.Error?.Message);
            CreateMultipartUploadResponse init = await client.CreateMultipartUploadAsync(bucket, "destination", token: token);
            Assert.True(init.IsSuccess, init.Error?.Message);
            string uploadId = Assert.IsType<string>(init.UploadId);
            bool aborted = false;

            try
            {
                await ProbeAsync("valid-copy-control", "source", null, true);
                await ProbeAsync("missing-source", "missing-source", null, false);
                await ProbeAsync("failed-etag-condition", "source", req => req.CopySourceIfETagMatch.Set("does-not-match"), false);
                await ProbeAsync("range-past-end", "source", req => req.CopySourceRange = $"bytes={sourceLength}-{sourceLength + 1}", false);
                AbortMultipartUploadResponse abort = await client.AbortMultipartUploadAsync(bucket, "destination", uploadId, token: token);
                Assert.True(abort.IsSuccess, abort.Error?.Message);
                aborted = true;
                await ProbeAsync("aborted-upload", "source", null, false);
            }
            finally
            {
                if (!aborted)
                {
                    using CancellationTokenSource cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    await client.AbortMultipartUploadAsync(bucket, "destination", uploadId, token: cleanup.Token);
                }
            }

            async Task ProbeAsync(string scenario, string sourceKey, Action<UploadPartCopyRequest>? configure, bool expectSuccess)
            {
                capture.LastCopy = null;
                UploadPartCopyResponse parsed = await client.UploadPartCopyAsync(bucket, sourceKey, bucket, "destination", 1, uploadId, configure, token);
                CopyExchange raw = Assert.IsType<CopyExchange>(capture.LastCopy);
                XElement root = XElement.Parse(raw.Body);
                string? code = root.Elements().FirstOrDefault(x => x.Name.LocalName == "Code")?.Value;
                string observation = $"{scenario}: HTTP {raw.StatusCode}, root={root.Name.LocalName}, code={code ?? "none"}, request-id={raw.RequestId}";
                observations.Add(observation);
                TestContext.Current.TestOutputHelper?.WriteLine(observation);
                Assert.Equal(raw.StatusCode, parsed.StatusCode);

                if (raw.StatusCode == 200 && root.Name.LocalName == "Error")
                {
                    observedEmbeddedError = true;
                    TestContext.Current.TestOutputHelper?.WriteLine(raw.Body);
                    Assert.False(parsed.IsSuccess, $"Reproduced: AWS returned HTTP 200 with an Error body, but the library reported success. {observation}");
                    Assert.NotNull(parsed.Error);
                }
                else if (expectSuccess)
                {
                    Assert.Equal(200, raw.StatusCode);
                    Assert.Equal("CopyPartResult", root.Name.LocalName);
                    Assert.True(parsed.IsSuccess, parsed.Error?.Message);
                    Assert.False(string.IsNullOrEmpty(parsed.ETag));
                }
                else
                {
                    Assert.InRange(raw.StatusCode, 400, 599);
                    Assert.Equal("Error", root.Name.LocalName);
                    Assert.False(parsed.IsSuccess);
                }
            }
        });

        // An ordinary 4xx response does not reproduce an embedded-200 error. No synthetic error is injected.
        if (!observedEmbeddedError)
            Assert.Skip("Not reproduced against live AWS; no HTTP 200 Error body observed. " + string.Join("; ", observations));
    }

    private sealed record CopyExchange(int StatusCode, string Body, string? RequestId);

    private sealed class CapturingCopyDriver(INetworkDriver inner) : INetworkDriver
    {
        public CopyExchange? LastCopy { get; set; }

        [SuppressMessage("Usage", "IDISP001", Justification = "The returned response transfers ownership of the replay stream to the response handler.")]
        [SuppressMessage("Usage", "IDISP004", Justification = "The returned ContentStream owns the replay buffer.")]
        public async Task<HttpResponse> SendRequestAsync<T>(IRequest request, string url, Stream? requestStream, CancellationToken token = default) where T : IResponse
        {
            HttpResponse response = await inner.SendRequestAsync<T>(request, url, requestStream, token);
            if (request is not UploadPartCopyRequest || response.Content == null)
                return response;

            byte[] bytes;
            await using (response.Content)
            {
                await using MemoryStream buffer = new MemoryStream();
                await response.Content.CopyToAsync(buffer, token);
                bytes = buffer.ToArray();
            }

            response.Headers.TryGetValue("x-amz-request-id", out string? requestId);
            LastCopy = new CopyExchange(response.StatusCode, Encoding.UTF8.GetString(bytes), requestId);
            // Replay the exact bytes and original status/headers so observation cannot manufacture the bug.
            return new HttpResponse(new ContentStream(new MemoryStream(bytes, false), bytes.Length), response.Headers, response.StatusCode);
        }
    }
}