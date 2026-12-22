using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Network.Responses.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class UnrecognizedValueTests
{
    [Theory]
    [InlineData("GLACIER_IR", StorageClass.GlacierInstantRetrieval)]
    [InlineData("EXPRESS_ONEZONE", StorageClass.ExpressOneZone)]
    [InlineData("OUTPOSTS", StorageClass.Outposts)]
    [InlineData("SNOW", StorageClass.Snow)]
    [InlineData("FSX_ONTAP", StorageClass.FsxOntap)]
    [InlineData("FSX_OPENZFS", StorageClass.FsxOpenZfs)]
    [InlineData("AWS_BACKUP_WARM", StorageClass.AwsBackupWarm)]
    [InlineData("AWS_BACKUP_LOW_COST_WARM", StorageClass.AwsBackupLowCostWarm)]
    [InlineData("FUTURE_CLASS", StorageClass.Unknown)]
    public async Task ListingKeepsObjectsOfEveryStorageClass(string value, StorageClass expected)
    {
        using GenericS3Client client = CreateClient($"<ListBucketResult><Contents><Key>a</Key><StorageClass>{value}</StorageClass></Contents><Contents><Key>b</Key><StorageClass>STANDARD</StorageClass></Contents></ListBucketResult>");

        ListObjectsResponse response = await client.ListObjectsAsync("bucket", token: TestContext.Current.CancellationToken);

        Assert.Equal(["a", "b"], response.Objects.Select(x => x.ObjectKey));
        Assert.Equal([expected, StorageClass.Standard], response.Objects.Select(x => x.StorageClass));
    }

    [Fact]
    public void ObjectValuesFallBackToUnknown()
    {
        Assert.Equal(SseAlgorithm.AwsFsx, ParserHelper.ParseSseAlgorithm("aws:fsx"));
        Assert.Equal(SseAlgorithm.Unknown, ParserHelper.ParseSseAlgorithm("aws:future"));
        Assert.Equal(LockMode.Unknown, ParserHelper.ParseLockMode("FUTURE"));
        Assert.Equal(ReplicationStatus.Unknown, ParserHelper.ParseReplicationStatus("FUTURE"));
        Assert.Equal(ArchiveStatus.Unknown, ParserHelper.ParseArchiveStatus("FUTURE"));
        Assert.Equal(ChecksumAlgorithm.Unknown, ParserHelper.ParseChecksumAlgorithm("FUTURE"));
        Assert.Equal(ChecksumType.Unknown, ParserHelper.ParseChecksumType("FUTURE"));
    }

    [Fact]
    public void ConfigurationsRejectUnrecognizedStorageClasses() => Assert.ThrowsAny<ArgumentException>(() => ParserHelper.ParseConfiguredStorageClass("FUTURE_CLASS"));

    private static GenericS3Client CreateClient(string response) => new GenericS3Client(new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region"), new NullNetworkDriver { ResponseContent = response });
}
