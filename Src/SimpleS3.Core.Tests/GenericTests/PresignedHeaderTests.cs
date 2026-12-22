using Genbox.HttpBuilders.Enums;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class PresignedHeaderTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task BodylessSigningPreservesExplicitMd5WhenAutomaticHashingIsRequired(bool alwaysCalculate, bool legalHold)
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        GenericS3Config config = new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region") { AlwaysCalculateContentMd5 = alwaysCalculate };
        using GenericS3Client client = new GenericS3Client(config, driver);
        byte[] payload = "payload"u8.ToArray();
        byte[] md5 = CryptoHelper.Md5Hash(payload);
        PutObjectRequest request = new PutObjectRequest("bucket", "key", null) { ContentMd5 = md5, LockLegalHold = legalHold };

        string url = client.SignRequest(request, TimeSpan.FromMinutes(1));
        await using MemoryStream content = new MemoryStream(payload);
        await client.SendSignedRequestAsync<PutObjectResponse>(url, HttpMethodType.PUT, content, token: TestContext.Current.CancellationToken);

        Assert.Equal(Convert.ToBase64String(md5), request.Headers["content-md5"]);
        Assert.Equal(Convert.ToBase64String(md5), driver.LastHeaders!["content-md5"]);
        Assert.Equal(md5, request.ContentMd5);
    }

    [Fact]
    public async Task SignedPutRestoresRequiredHeadersWithoutChangingUrl()
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        using GenericS3Client client = CreateClient(driver);
        PutObjectRequest request = new PutObjectRequest("bucket", "folder/../key", null)
        {
            ContentMd5 = Enumerable.Repeat((byte)251, 16).ToArray()
        };
        request.ContentType.Set("text/plain");
        request.Metadata.Add("note", "a+b / &=");
        request.Metadata.Add("empty", string.Empty);
        string url = client.SignRequest(request, TimeSpan.FromMinutes(1));

        await client.SendSignedRequestAsync<PutObjectResponse>(url, HttpMethodType.PUT, Stream.Null, token: TestContext.Current.CancellationToken);

        Assert.Equal(url, driver.LastUrl);
        Assert.Equal("text/plain", driver.LastHeaders!["content-type"]);
        Assert.Equal(Convert.ToBase64String(request.ContentMd5), driver.LastHeaders["content-md5"]);
        Assert.Equal(request.Headers["x-amz-meta-note"], driver.LastHeaders["x-amz-meta-note"]);
        Assert.Equal(string.Empty, driver.LastHeaders["x-amz-meta-empty"]);
        Assert.False(driver.LastHeaders.ContainsKey("host"));
        Assert.False(driver.LastHeaders.ContainsKey("X-Amz-Signature"));
    }

    [Fact]
    public async Task ConditionalAndContentHeadersAreSignedAndRestored()
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        using GenericS3Client client = CreateClient(driver);
        PutObjectRequest request = new PutObjectRequest("bucket", "key", null);
        request.IfNoneMatch = "*";
        request.ContentDisposition.Set(ContentDispositionType.Attachment, "file.txt");
        string url = client.SignRequest(request, TimeSpan.FromMinutes(1));

        await client.SendSignedRequestAsync<PutObjectResponse>(url, HttpMethodType.PUT, Stream.Null, token: TestContext.Current.CancellationToken);

        Assert.Contains("X-Amz-SignedHeaders=content-disposition%3Bhost%3Bif-none-match", url, StringComparison.Ordinal);
        Assert.Equal("*", driver.LastHeaders!["if-none-match"]);
        Assert.Equal(request.Headers["content-disposition"], driver.LastHeaders["content-disposition"]);
    }

    [Fact]
    public async Task ExplicitHeadersOverrideRestoredHeadersCaseInsensitively()
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        using GenericS3Client client = CreateClient(driver);
        PutObjectRequest request = new PutObjectRequest("bucket", "key", null);
        request.ContentType.Set("text/plain");
        string url = client.SignRequest(request, TimeSpan.FromMinutes(1));
        Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Content-Type"] = "application/json",
            ["Range"] = "bytes=0-9"
        };

        await client.SendSignedRequestAsync<PutObjectResponse>(url, HttpMethodType.PUT, Stream.Null, headers, TestContext.Current.CancellationToken);

        Assert.Equal("application/json", driver.LastHeaders!["content-type"]);
        Assert.Equal("bytes=0-9", driver.LastHeaders["range"]);
    }

    [Fact]
    public async Task QueryCannotRestoreUnsupportedOrUnsignedHeaders()
    {
        var driver = new NullNetworkDriver();
        using GenericS3Client client = CreateClient(driver);
        const string url = "https://objects.example.test/key?X-Amz-SignedHeaders=host%3Bconnection%3Bcontent-type&connection=close&content-type=text%2Fplain&x-amz-meta-other=unused#fragment";

        await client.SendSignedRequestAsync<PutObjectResponse>(url, HttpMethodType.PUT, Stream.Null, token: TestContext.Current.CancellationToken);

        Assert.Single(driver.LastHeaders!);
        Assert.Equal("text/plain", driver.LastHeaders!["content-type"]);
    }

    private static GenericS3Client CreateClient(NullNetworkDriver driver) => new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), driver);
}