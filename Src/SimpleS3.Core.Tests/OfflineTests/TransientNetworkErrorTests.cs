using System.Text;
using System.Text.RegularExpressions;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase;
using Genbox.SimpleS3.Core.Tests.Code.Handlers;
using Genbox.SimpleS3.Core.Tests.Code.Streams;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Extensions;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.Core.Tests.OfflineTests;

public class TransientNetworkErrorTests(ITestOutputHelper helper) : OfflineTestBase(helper)
{
    private readonly BaseFailingHttpHandler _handler = new TransientFailingHttpHandler();

    protected override void ConfigureCoreBuilder(ICoreBuilder coreBuilder, IConfigurationRoot configuration)
    {
        coreBuilder.UseHttpClientFactory()
                   .ConfigurePrimaryHttpMessageHandler(() => _handler)
                   .UseRetryAndTimeout(x =>
                   {
                       x.Retries = 3;
                       x.RetryMode = RetryMode.NoDelay;
                   });

        base.ConfigureCoreBuilder(coreBuilder, configuration);
    }

    [Fact]
    public async Task TestTransientNetworkError()
    {
        await using MemoryStream ms = new MemoryStream(new byte[4096]);

        PutObjectResponse response = await ObjectClient.PutObjectAsync(BucketName, nameof(TestTransientNetworkError), ms, token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        Assert.True(_handler.RequestCounter >= 2);
    }

    [Fact]
    public async Task TestTransientNetworkError_NonSeekable()
    {
        await using NonSeekableStream ms = new NonSeekableStream(new byte[4096]);

        PutObjectResponse response = await ObjectClient.PutObjectAsync(BucketName, nameof(TestTransientNetworkError_NonSeekable), ms, token: TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccess);
        Assert.True(_handler.RequestCounter >= 2);
        Assert.All(_handler.ContentLengths, length => Assert.True(length > 0));

        // Each attempt is signed again, so only the signatures may differ.
        Assert.All(_handler.RequestBodies, body => Assert.Equal(WithoutSignatures(_handler.RequestBodies[0]), WithoutSignatures(body)));
    }

    private static string WithoutSignatures(byte[] body) => Regex.Replace(Encoding.Latin1.GetString(body), "chunk-signature=[0-9a-f]{64}", string.Empty, RegexOptions.None, TimeSpan.FromSeconds(5));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _handler.Dispose();

        base.Dispose(disposing);
    }
}