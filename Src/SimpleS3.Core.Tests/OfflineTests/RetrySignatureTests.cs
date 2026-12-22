using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Clients;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.Tests.Code.Streams;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Extensions;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.Core.Tests.OfflineTests;

public class RetrySignatureTests
{
    private const string Secret = "synthetic-secret";
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    [Theory]
    [InlineData(SignatureMode.StreamingSignature, true)]
    [InlineData(SignatureMode.StreamingSignature, false)]
    [InlineData(SignatureMode.FullSignature, true)]
    [InlineData(SignatureMode.FullSignature, false)]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP011:Don't return disposed instance", Justification = "All requests complete before the handler is disposed.")]
    public async Task RetrySendsFreshValidSignature(SignatureMode mode, bool seekable)
    {
        byte[] data = Encoding.ASCII.GetBytes(new string('a', 100));
        using RecordingHandler handler = new RecordingHandler();
        ServiceCollection services = new ServiceCollection();
        ICoreBuilder builder = SimpleS3CoreServices.AddSimpleS3Core(services, config =>
        {
            config.Credentials = new StringAccessKey("synthetic-key", Secret);
            config.Endpoint = "https://objects.example.test";
            config.RegionCode = "region";
            config.PayloadSignatureMode = mode;
        });
        builder.UseHttpClientFactory().ConfigurePrimaryHttpMessageHandler(() => handler).UseRetryAndTimeout(x =>
        {
            x.Retries = 1;
            x.RetryMode = RetryMode.NoDelay;
        });
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using Stream content = seekable ? new MemoryStream(data) : new NonSeekableStream(data);

        PutObjectResponse response = await provider.GetRequiredService<IObjectClient>().PutObjectAsync("bucket", "key", content, token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        Assert.Equal(2, handler.Attempts.Count);
        Assert.NotEqual(handler.Attempts[0].Headers["x-amz-date"], handler.Attempts[1].Headers["x-amz-date"]);

        foreach (Attempt attempt in handler.Attempts)
        {
            string date = attempt.Headers["x-amz-date"];
            string scope = date[..8] + "/region/s3/aws4_request";
            string authorization = attempt.Headers["authorization"];
            string signedHeaders = authorization.Split("SignedHeaders=")[1].Split(',')[0];
            string signature = authorization.Split("Signature=")[1];

            StringBuilder canonical = new StringBuilder("PUT\n" + attempt.Path + "\n\n");
            foreach (string name in signedHeaders.Split(';'))
                canonical.Append(CultureInfo.InvariantCulture, $"{name}:{attempt.Headers[name]}\n");
            canonical.Append(CultureInfo.InvariantCulture, $"\n{signedHeaders}\n{attempt.Headers["x-amz-content-sha256"]}");

            Assert.Contains($"Credential=synthetic-key/{scope},", authorization, StringComparison.Ordinal);
            Assert.Equal(Sign(date, $"AWS4-HMAC-SHA256\n{date}\n{scope}\n{Sha256(Encoding.UTF8.GetBytes(canonical.ToString()))}"), signature);

            if (mode == SignatureMode.StreamingSignature)
            {
                string chunkSignature = Sign(date, $"AWS4-HMAC-SHA256-PAYLOAD\n{date}\n{scope}\n{signature}\n{EmptySha256}\n{Sha256(data)}");
                Assert.StartsWith($"64;chunk-signature={chunkSignature}\r\n", Encoding.ASCII.GetString(attempt.Body), StringComparison.Ordinal);
            }
            else
                Assert.Equal(data, attempt.Body);
        }
    }

    private static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static string Sign(string date, string stringToSign)
    {
        byte[] key = Encoding.UTF8.GetBytes("AWS4" + Secret);

        foreach (string part in new[] { date[..8], "region", "s3", "aws4_request", stringToSign })
            key = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(part));

        return Convert.ToHexStringLower(key);
    }

    private sealed record Attempt(string Path, Dictionary<string, string> Headers, byte[] Body);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<Attempt> Attempts { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Dictionary<string, string> headers = request.Headers.Concat(request.Content!.Headers).ToDictionary(x => x.Key, x => string.Join(',', x.Value), StringComparer.OrdinalIgnoreCase);

            // Reading the content as an array would cache it, and the retry would then not read the stream again.
            await using MemoryStream body = new MemoryStream();
            await request.Content.CopyToAsync(body, cancellationToken);
            Attempts.Add(new Attempt(request.RequestUri!.AbsolutePath, headers, body.ToArray()));

            if (Attempts.Count > 1)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };

            // Signing dates have a resolution of one second.
            await Task.Delay(1100, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new ByteArrayContent([]) };
        }
    }
}
