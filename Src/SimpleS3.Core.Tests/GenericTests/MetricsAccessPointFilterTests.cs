using System.Text;
using System.Xml;
using Genbox.SimpleS3.Core.Internals.Helpers;
using Genbox.SimpleS3.Core.Internals.Marshallers.Requests.Buckets;
using Genbox.SimpleS3.Core.Internals.Xml;
using Genbox.SimpleS3.Core.Network.Requests.S3Types;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class MetricsAccessPointFilterTests
{
    private const string Arn = "arn:aws:s3:us-east-1:123456789012:accesspoint/example";

    [Fact]
    public void SingleAccessPointSurvivesRoundTrip()
    {
        S3Filter filter = RoundTrip(new S3Filter { AccessPointArn = Arn }, out string xml);

        Assert.Contains($"<Filter><AccessPointArn>{Arn}</AccessPointArn></Filter>", xml, StringComparison.Ordinal);
        Assert.Equal(Arn, filter.AccessPointArn);
        Assert.Null(filter.AndConditions);
    }

    [Fact]
    public void CombinedAccessPointSurvivesRoundTrip()
    {
        S3AndCondition and = new S3AndCondition { Prefix = "logs/", AccessPointArn = Arn };
        and.Tags.Add(new KeyValuePair<string, string>("a", "b"));

        S3Filter filter = RoundTrip(new S3Filter { AndConditions = and }, out string xml);

        Assert.Contains($"<And><Prefix>logs/</Prefix><Tag><Key>a</Key><Value>b</Value></Tag><AccessPointArn>{Arn}</AccessPointArn></And>", xml, StringComparison.Ordinal);
        Assert.Equal(Arn, filter.AndConditions!.AccessPointArn);
        Assert.Equal("logs/", filter.AndConditions.Prefix);
        Assert.Single(filter.AndConditions.Tags);
    }

    [Fact]
    public void AccessPointIsRejectedWhereItCannotBeSent()
    {
        Assert.Throws<ArgumentException>(() => FilterHelper.Validate(new S3Filter { AccessPointArn = Arn, Prefix = "logs/" }, "Metrics", false, true));
        Assert.Throws<ArgumentException>(() => FilterHelper.Validate(new S3Filter { AccessPointArn = Arn }, "Analytics", false, false));
        Assert.Throws<ArgumentException>(() => FilterHelper.Validate(new S3Filter { AndConditions = new S3AndCondition { AccessPointArn = Arn } }, "Lifecycle", true, false));
    }

    private static S3Filter RoundTrip(S3Filter filter, out string xml)
    {
        FastXmlWriter writer = new FastXmlWriter(300);
        MetricsConfigurationXml.Write(writer, new S3MetricsConfiguration("id") { Filter = filter });
        xml = Encoding.UTF8.GetString(writer.GetBytes());

        using StringReader text = new StringReader(xml);
        using XmlReader reader = XmlReader.Create(text);
        reader.MoveToContent();
        return MetricsConfigurationXml.Parse(reader).Filter!;
    }
}
