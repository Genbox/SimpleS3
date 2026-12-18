using System.Reflection;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Extensions.ProfileManager.Abstracts;
using Genbox.SimpleS3.Utility.Shared;
using Xunit.Sdk;
using Xunit.v3;

namespace Genbox.SimpleS3.ProviderTests.Code;

/// <summary>
/// Selects providers for a scenario. Excluded providers are skipped without making an API-support claim.
/// </summary>
internal sealed class MultipleProvidersAttribute(S3Provider providers) : DataAttribute
{
    public S3Provider Providers { get; } = providers;

    public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
    {
        TheoryData<S3Provider, string, ISimpleClient> data = new TheoryData<S3Provider, string, ISimpleClient>();

        foreach ((S3Provider provider, IProfile profile, ISimpleClient client) in ProviderSetup.Instance.Clients)
        {
            string bucket = UtilityHelper.GetTestBucket(profile);
            TheoryDataRow<S3Provider, string, ISimpleClient> row = new TheoryDataRow<S3Provider, string, ISimpleClient>(provider, bucket, client);

            if (!Providers.HasFlag(provider))
                row.Skip = "Not selected for this scenario";

            data.Add(row);
        }

        // xUnit fails a theory without rows, so a provider without a profile gets a skipped row.
        foreach (S3Provider provider in ProviderSetup.Instance.MissingProviders)
        {
            string reason = Providers.HasFlag(provider) ? ProviderSetup.GetMissingProfileReason(provider) : "Not selected for this scenario";
            data.Add(new TheoryDataRow<S3Provider, string, ISimpleClient>(provider, string.Empty, null!) { Skip = reason });
        }

        return ValueTask.FromResult<IReadOnlyCollection<ITheoryDataRow>>(data);
    }

    public override bool SupportsDiscoveryEnumeration() => true;
}