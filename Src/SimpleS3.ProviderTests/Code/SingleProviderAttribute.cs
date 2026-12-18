using System.Reflection;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Extensions.ProfileManager.Abstracts;
using Genbox.SimpleS3.Utility.Shared;
using Xunit.Sdk;
using Xunit.v3;

namespace Genbox.SimpleS3.ProviderTests.Code;

/// <summary>
/// Used to perform an action against just one provider
/// </summary>
internal sealed class SingleProviderAttribute(S3Provider provider) : DataAttribute
{
    public S3Provider Provider { get; } = provider;

    public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
    {
        TheoryData<S3Provider, string, ISimpleClient> data = new TheoryData<S3Provider, string, ISimpleClient>();

        foreach ((S3Provider s3Provider, IProfile profile, ISimpleClient client) in ProviderSetup.Instance.Clients)
        {
            if (Provider != s3Provider)
                continue;

            string bucket = UtilityHelper.GetTestBucket(profile);
            data.Add(Provider, bucket, client);
        }

        // xUnit fails a theory without rows, so a provider without a profile gets a skipped row.
        if (ProviderSetup.Instance.MissingProviders.Contains(Provider))
            data.Add(new TheoryDataRow<S3Provider, string, ISimpleClient>(Provider, string.Empty, null!) { Skip = ProviderSetup.GetMissingProfileReason(Provider) });

        return ValueTask.FromResult<IReadOnlyCollection<ITheoryDataRow>>(data);
    }

    public override bool SupportsDiscoveryEnumeration() => true;
}