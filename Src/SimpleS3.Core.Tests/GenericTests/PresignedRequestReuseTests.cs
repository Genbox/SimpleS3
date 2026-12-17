using Genbox.SimpleS3.Core.Common.Authentication;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Network.Requests.Objects;
using Genbox.SimpleS3.Core.TestBase.Code;
using Genbox.SimpleS3.Extensions.GenericS3;
using Genbox.SimpleS3.GenericS3;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class PresignedRequestReuseTests
{
    [Fact]
    public void ResigningRemovesClearedVersionAndPayer()
    {
        GenericS3Config config = new GenericS3Config(new StringAccessKey("synthetic-key", "synthetic-secret"), "https://objects.example.test", "region");
        using GenericS3Client client = new GenericS3Client(config, new NullNetworkDriver());
        GetObjectRequest request = new GetObjectRequest("bucket", "key") { VersionId = "old-version", RequestPayer = Payer.Requester };

        string first = client.SignRequest(request, TimeSpan.FromMinutes(1));
        Assert.Contains("versionId=old-version", first, StringComparison.Ordinal);
        Assert.Contains("x-amz-request-payer=requester", first, StringComparison.Ordinal);

        request.VersionId = null;
        request.RequestPayer = Payer.Unknown;
        string second = client.SignRequest(request, TimeSpan.FromMinutes(1));

        Assert.DoesNotContain("versionId", second, StringComparison.Ordinal);
        Assert.DoesNotContain("x-amz-request-payer", second, StringComparison.Ordinal);
        Assert.Contains("X-Amz-Signature=", second, StringComparison.Ordinal);
        Assert.Contains("X-Amz-SignedHeaders=host", second, StringComparison.Ordinal);
    }
}