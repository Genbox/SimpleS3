using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using JetBrains.Annotations;

namespace Genbox.SimpleS3.Core.Benchmarks.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "XmlSerializer requires public model types; nesting keeps these benchmark-only models with their fixture.")]
public class XmlReaderBenchmarks
{
    private readonly byte[] _data = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
                                                           + "<XmlTestObject>"
                                                           + "\t<Person>"
                                                           + "\t\t<Name>Santa Claus</Name>"
                                                           + "\t\t<Age>800</Age>"
                                                           + "\t\t<IsMissing>true</IsMissing>"
                                                           + "\t</Person>"
                                                           + "\t<Person>"
                                                           + "\t\t<Name>Donald Trump</Name>"
                                                           + "\t\t<Age>7</Age>"
                                                           + "\t\t<IsMissing>false</IsMissing>"
                                                           + "\t</Person>"
                                                           + "</XmlTestObject>");

    [Benchmark]
    public XmlTestObject? WithXmlDeserializer()
    {
        XmlSerializer xmlSerializer = new XmlSerializer(typeof(XmlTestObject));
        using MemoryStream ms = new MemoryStream(_data);
        using XmlTextReader reader = new XmlTextReader(ms);
        reader.Namespaces = false;
        return (XmlTestObject?)xmlSerializer.Deserialize(reader);
    }

    [Benchmark]
    public XmlTestObject WithXmlReader()
    {
        using MemoryStream ms = new MemoryStream(_data);
        using XmlTextReader reader = new XmlTextReader(ms);
        XmlTestObject obj = new XmlTestObject();
        obj.People = new List<Person>(2);

        while (reader.Read())
        {
            if (!reader.IsStartElement())
                continue;

            if (reader.LocalName != "Person")
                continue;

            Person p = new Person();

            while (reader.Read())
            {
                switch (reader.LocalName)
                {
                    case "Name":
                        p.Name = reader.ReadString();
                        break;
                    case "Age":
                        p.Age = reader.ReadElementContentAsInt();
                        break;
                    case "IsMissing":
                        p.IsMissing = reader.ReadElementContentAsBoolean();
                        break;
                }

                if (reader.LocalName == "Person" && reader.NodeType == XmlNodeType.EndElement)
                    break;
            }

            obj.People.Add(p);
        }

        return obj;
    }

    [UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
    public class Person
    {
        public string Name { get; set; } = null!;
        public int Age { get; set; }
        public bool IsMissing { get; set; }
    }

    [XmlRoot]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The manual XML reader assigns a pre-sized collection to the same model used by the serializer benchmark.")]
    public class XmlTestObject
    {
        [XmlElement("Person")]
        public IList<Person> People { get; set; } = null!;
    }
}