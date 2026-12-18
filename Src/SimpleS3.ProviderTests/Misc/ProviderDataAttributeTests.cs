using System.Reflection;
using Genbox.SimpleS3.ProviderTests.Code;
using Genbox.SimpleS3.Utility.Shared;
using Xunit.Sdk;
using Xunit.v3;

namespace Genbox.SimpleS3.ProviderTests.Misc;

public class ProviderDataAttributeTests
{
    private static readonly MethodInfo Method = typeof(ProviderDataAttributeTests).GetMethod(nameof(EveryProviderHasARow), BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null)!;

    [Fact]
    public async Task EveryProviderHasARow()
    {
        IReadOnlyCollection<ITheoryDataRow> rows = await new MultipleProvidersAttribute(S3Provider.All).GetData(Method, new DisposalTracker());
        AssertRows(rows, 4);
    }

    [Fact]
    public async Task EveryProviderHasARowPerValue()
    {
        IReadOnlyCollection<ITheoryDataRow> rows = await new MultipleProvidersWithDataAttribute(S3Provider.All, 1, 2).GetData(Method, new DisposalTracker());
        AssertRows(rows, 8);
    }

    [Fact]
    public async Task SingleProviderHasARow()
    {
        IReadOnlyCollection<ITheoryDataRow> rows = await new SingleProviderAttribute(S3Provider.AmazonS3).GetData(Method, new DisposalTracker());
        AssertRows(rows, 1);
    }

    private static void AssertRows(IReadOnlyCollection<ITheoryDataRow> rows, int expected)
    {
        Assert.Equal(expected, rows.Count);

        foreach (ITheoryDataRow row in rows)
        {
            S3Provider provider = (S3Provider)row.GetData()[0]!;

            if (ProviderSetup.Instance.MissingProviders.Contains(provider))
                Assert.Equal(ProviderSetup.GetMissingProfileReason(provider), row.Skip);
        }
    }
}
