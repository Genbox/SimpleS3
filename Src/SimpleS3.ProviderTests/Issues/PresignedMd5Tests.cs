using Genbox.SimpleS3.ProviderTests.Code;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Extensions.ProfileManager.Abstracts;
using Genbox.SimpleS3.Utility.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.ProviderTests.Issues;

public class PresignedMd5Tests : TestBase
{
    [Fact]
    public async Task ExplicitMd5PresignedUploadWorksWithAutomaticMd5Enabled()
    {
        const S3Provider provider = S3Provider.AmazonS3;
        string profile = UtilityHelper.GetProfileName(provider);
        await using ServiceProvider services = UtilityHelper.CreateSimpleS3(provider, profile, false, config => config.AlwaysCalculateContentMd5 = true);
        if (services.GetRequiredService<IProfileManager>().GetProfile(profile) == null)
            Assert.Skip($"Live AWS MD5 test requires {profile}.");
        ISimpleClient client = services.GetRequiredService<ISimpleClient>();

        await CreateTempBucketAsync(provider, client, async bucket =>
        {
            CancellationToken token = TestContext.Current.CancellationToken;
            byte[] payload = "payload"u8.ToArray();
            byte[] md5 = CryptoHelper.Md5Hash(payload);
            PutObjectResponse control = await client.PutObjectDataAsync(bucket, "control", payload, req => req.ContentMd5 = md5, token);
            Assert.Equal(200, control.StatusCode);

            PutObjectRequest request = new PutObjectRequest(bucket, "signed", null) { ContentMd5 = md5 };
            string url = client.SignRequest(request, TimeSpan.FromMinutes(1));
            Assert.Equal(Convert.ToBase64String(md5), request.Headers["content-md5"]);
            await using MemoryStream content = new MemoryStream(payload);
            PutObjectResponse uploaded = await client.SendSignedRequestAsync<PutObjectResponse>(url, HttpMethodType.PUT, content, token: token);
            Assert.Equal(200, uploaded.StatusCode);
            await AssertObjectContentAsync(client, bucket, "signed", payload);
        });
    }
}