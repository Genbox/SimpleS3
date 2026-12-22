using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Abstracts.Provider;
using Genbox.SimpleS3.Core.Abstracts.Request;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Common.Misc;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Internals.Authentication;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Internals.Network;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class EndpointPathSigningTests
{
    [Theory]
    [InlineData(NamingMode.PathStyle, true)]
    [InlineData(NamingMode.VirtualHost, true)]
    [InlineData(NamingMode.PathStyle, false)]
    [InlineData(NamingMode.VirtualHost, false)]
    public void PathTemplatesSignTheResolvedEndpoint(NamingMode namingMode, bool payloadSignature)
    {
        GenericS3Config template = CreateConfig("https://objects.example.test/{Region}/gateway%20path/", namingMode);
        GenericS3Config expanded = CreateConfig("https://objects.example.test/region/gateway%20path/", namingMode);
        GetObjectRequest request = new GetObjectRequest("bucket", "folder/../key")
        {
            Timestamp = new DateTimeOffset(2026, 9, 29, 0, 0, 0, TimeSpan.Zero)
        };
        request.SetHeader("host", "objects.example.test");
        request.SetHeader("x-amz-content-sha256", Constants.EmptySha256);
        EndpointBuilder templateEndpoint = new EndpointBuilder(Options.Create<SimpleS3Config>(template));
        EndpointBuilder expandedEndpoint = new EndpointBuilder(Options.Create<SimpleS3Config>(expanded));

        Assert.Equal(expandedEndpoint.GetEndpoint(request).Endpoint, templateEndpoint.GetEndpoint(request).Endpoint);
        Assert.Equal(Sign(expanded, request, payloadSignature), Sign(template, request, payloadSignature));
    }

    [Theory]
    [InlineData(NamingMode.PathStyle, "/bucket/a/.././b")]
    [InlineData(NamingMode.VirtualHost, "/a/.././b")]
    public void DotSegmentsAreSentAndSignedUnencoded(NamingMode namingMode, string expected)
    {
        GenericS3Config config = CreateConfig("https://objects.example.test", namingMode);
        EndpointBuilder builder = new EndpointBuilder(Options.Create<SimpleS3Config>(config));

        (_, string url, string canonicalPath) = RequestHelper.ResolveTarget(builder, config, new GetObjectRequest("bucket", "a/.././b"));

        Assert.Equal(expected, canonicalPath);
        Assert.Equal("https://objects.example.test" + expected, url);
    }

    [Fact]
    public async Task EachSendResolvesOnceIncludingStreamingAndPresigning()
    {
        var endpoints = new ChangingEndpoints();
        var driver = new NullNetworkDriver();
        var services = new ServiceCollection();
        SimpleS3CoreServices.AddSimpleS3Core(services, config =>
        {
            config.Credentials = new StringAccessKey("key", "secret");
            config.Endpoint = "https://objects.example.test";
            config.RegionCode = "region";
            config.NamingMode = NamingMode.PathStyle;
            config.PayloadSignatureMode = SignatureMode.StreamingSignature;
        });
        services.AddSingleton<IEndpointBuilder>(endpoints);
        services.AddSingleton<INetworkDriver>(driver);
        await using ServiceProvider provider = services.BuildServiceProvider();
        ISimpleClient client = provider.GetRequiredService<ISimpleClient>();

        await client.PutObjectAsync("bucket", "key", Stream.Null, token: TestContext.Current.CancellationToken);

        Assert.Equal(1, endpoints.Calls);
        Assert.Equal("https://objects.example.test/path1/bucket/key", driver.LastUrl);
        Assert.Contains("x-amz-decoded-content-length", driver.LastHeaders!.Keys);

        var request = new GetObjectRequest("bucket", "key");
        for (int i = 2; i <= 3; i++)
        {
            string url = client.SignRequest(request, TimeSpan.FromMinutes(1));
            Assert.Equal(i, endpoints.Calls);
            Assert.StartsWith($"https://objects.example.test/path{i}/bucket/key?", url, StringComparison.Ordinal);
        }
    }

    private sealed class ChangingEndpoints : IEndpointBuilder
    {
        public int Calls { get; private set; }

        public IEndpointData GetEndpoint(IRequest request) =>
            new EndpointData("objects.example.test", "bucket", "region", $"https://objects.example.test/path{++Calls}");
    }

    private static GenericS3Config CreateConfig(string endpoint, NamingMode namingMode) => new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), endpoint, "region") { NamingMode = namingMode };

    private static byte[] Sign(SimpleS3Config config, GetObjectRequest request, bool payloadSignature)
    {
        IOptions<SimpleS3Config> options = Options.Create(config);
        SigningKeyBuilder keys = new SigningKeyBuilder(options, NullLogger<SigningKeyBuilder>.Instance);
        SignatureBuilder builder = new SignatureBuilder(keys, new ScopeBuilder(options), options, NullLogger<SignatureBuilder>.Instance, new EndpointBuilder(options));
        return builder.CreateSignature(request, "s3", payloadSignature);
    }
}