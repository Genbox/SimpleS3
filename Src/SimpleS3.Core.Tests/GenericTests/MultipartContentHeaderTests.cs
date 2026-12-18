using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class MultipartContentHeaderTests
{
    [Fact]
    public async Task ContentLanguageIsSent()
    {
        NullNetworkDriver driver = new NullNetworkDriver();
        using GenericS3Client client = CreateClient(driver);

        await client.CreateMultipartUploadAsync("bucket", "key", req => req.ContentLanguage.Add("da-DK"), TestContext.Current.CancellationToken);

        IReadOnlyDictionary<string, string> headers = Assert.IsType<IReadOnlyDictionary<string, string>>(driver.LastHeaders, false);
        Assert.Equal("da-DK", headers["content-language"]);
    }

    [Fact]
    public async Task CopiedContentHeadersMetadataAndTagsAreSentVerbatim()
    {
        HeadObjectResponse source = new HeadObjectResponse
        {
            CacheControl = "no-cache=\"set-cookie\", max-age=60, x-custom",
            ContentDisposition = "attachment; filename=\"a b.txt\"; filename*=UTF-8''%C3%A6.txt",
            ContentEncoding = "zstd, x-custom",
            ContentLanguage = "da-DK, en",
            ContentType = "text/plain;charset=\"utf-8\""
        };

        NullNetworkDriver driver = new NullNetworkDriver();
        using GenericS3Client client = CreateClient(driver);

        // The request handler clears raw headers before marshalling, so everything has to travel through request properties.
        await client.CreateMultipartUploadAsync("bucket", "key", req =>
        {
            req.ContentEncoding.Add(Genbox.HttpBuilders.Enums.ContentEncodingType.Gzip);
            req.CopyContentHeaders(source);
            req.Metadata.Add("owner", "value with spaces");
            req.Tags.Add("project", "simple s3");
        }, TestContext.Current.CancellationToken);

        IReadOnlyDictionary<string, string> headers = Assert.IsType<IReadOnlyDictionary<string, string>>(driver.LastHeaders, false);
        Assert.Equal(source.CacheControl, headers["cache-control"]);
        Assert.Equal(source.ContentDisposition, headers["content-disposition"]);
        Assert.Equal(source.ContentEncoding, headers["content-encoding"]);
        Assert.Equal(source.ContentLanguage, headers["content-language"]);
        Assert.Equal(source.ContentType, headers["content-type"]);
        Assert.Equal("value with spaces", headers["x-amz-meta-owner"]);
        Assert.Equal("project=simple%20s3", headers["x-amz-tagging"]);
    }

    private static GenericS3Client CreateClient(NullNetworkDriver driver)
    {
        driver.ResponseContent = "<InitiateMultipartUploadResult><Bucket>bucket</Bucket><Key>key</Key><UploadId>id</UploadId></InitiateMultipartUploadResult>";
        return new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), driver);
    }
}
