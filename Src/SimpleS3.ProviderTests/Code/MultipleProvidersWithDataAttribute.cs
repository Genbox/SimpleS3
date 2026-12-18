using System.Reflection;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Extensions.ProfileManager.Abstracts;
using Genbox.SimpleS3.Utility.Shared;
using Xunit.Sdk;
using Xunit.v3;

namespace Genbox.SimpleS3.ProviderTests.Code;

internal sealed class MultipleProvidersWithDataAttribute(S3Provider providers, params object[] otherData) : DataAttribute
{
    public S3Provider Providers { get; } = providers;
    public object[] OtherData { get; } = otherData;

    public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
    {
        TheoryData<S3Provider, string, ISimpleClient, object> data = new TheoryData<S3Provider, string, ISimpleClient, object>();

        foreach ((S3Provider provider, IProfile profile, ISimpleClient client) in ProviderSetup.Instance.Clients)
        {
            string bucket = UtilityHelper.GetTestBucket(profile);

            foreach (object o in OtherData)
            {
                TheoryDataRow<S3Provider, string, ISimpleClient, object> row = new TheoryDataRow<S3Provider, string, ISimpleClient, object>(provider, bucket, client, o);

                if (!Providers.HasFlag(provider))
                    row.Skip = "Not selected for this scenario";

                data.Add(row);
            }
        }

        // xUnit fails a theory without rows, so a provider without a profile gets skipped rows.
        foreach (S3Provider provider in ProviderSetup.Instance.MissingProviders)
        {
            string reason = Providers.HasFlag(provider) ? ProviderSetup.GetMissingProfileReason(provider) : "Not selected for this scenario";

            foreach (object o in OtherData)
                data.Add(new TheoryDataRow<S3Provider, string, ISimpleClient, object>(provider, string.Empty, null!, o) { Skip = reason });
        }

        return ValueTask.FromResult<IReadOnlyCollection<ITheoryDataRow>>(data);
    }

    public override bool SupportsDiscoveryEnumeration() => true;
}