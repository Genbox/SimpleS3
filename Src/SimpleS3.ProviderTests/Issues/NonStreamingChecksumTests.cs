using System.Security.Cryptography;
using Genbox.SimpleS3.ProviderTests.Code;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Enums;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Extensions;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Extensions.ProfileManager.Abstracts;
using Genbox.SimpleS3.Utility.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.ProviderTests.Issues;

public class NonStreamingChecksumTests : TestBase
{
    [Theory]
    [InlineData(SignatureMode.Unsigned)]
    [InlineData(SignatureMode.FullSignature)]
    [InlineData(SignatureMode.StreamingSignature)]
    public async Task RequestedSha256IsStoredByAws(SignatureMode mode)
    {
        const S3Provider provider = S3Provider.AmazonS3;
        string profile = UtilityHelper.GetProfileName(provider);
        await using ServiceProvider services = UtilityHelper.CreateSimpleS3(provider, profile, false, config => config.PayloadSignatureMode = mode);
        if (services.GetRequiredService<IProfileManager>().GetProfile(profile) == null)
            Assert.Skip($"Live AWS checksum test requires {profile}.");
        ISimpleClient client = services.GetRequiredService<ISimpleClient>();

        await CreateTempBucketAsync(provider, client, async bucket =>
        {
            CancellationToken token = TestContext.Current.CancellationToken;
            byte[] payload = "payload"u8.ToArray();
            PutObjectResponse put = await client.PutObjectDataAsync(bucket, "key", payload, req => req.ChecksumAlgorithm = ChecksumAlgorithm.Sha256, token);
            Assert.True(put.IsSuccess, put.Error?.Message);
            HeadObjectResponse head = await client.HeadObjectAsync(bucket, "key", req => req.EnableChecksum = true, token);
            Assert.True(head.IsSuccess, head.Error?.Message);
            Assert.Equal(ChecksumAlgorithm.Sha256, head.ChecksumAlgorithm);
            Assert.Equal(SHA256.HashData(payload), head.Checksum);
            TestContext.Current.TestOutputHelper?.WriteLine($"{mode}: PUT {put.StatusCode}, HEAD {head.StatusCode}, checksum={head.ChecksumAlgorithm}, request-id={head.RequestId}");
        });
    }
}