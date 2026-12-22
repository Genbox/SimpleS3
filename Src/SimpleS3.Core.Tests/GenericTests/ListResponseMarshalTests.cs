using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Xml;
using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Response;
using Genbox.SimpleS3.Core.Enums;
using Genbox.SimpleS3.Core.Internals.Errors;
using Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Multipart;
using Genbox.SimpleS3.Core.Internals.Marshallers.Responses.Objects;
using Genbox.SimpleS3.Core.Network.Responses.Multipart;
using Genbox.SimpleS3.Core.Network.Responses.Objects;

namespace Genbox.SimpleS3.Core.Tests.GenericTests;

public class ListResponseMarshalTests
{
    [Fact]
    public void UrlEncodedKeyMarkersDecodePlusAsSpace()
    {
        const string markers = "<EncodingType>url</EncodingType><KeyMarker>a+b%2Bc</KeyMarker><NextKeyMarker>d+e%2Bf</NextKeyMarker>";

        using ContentStream versionContent = CreateContent($"<ListVersionsResult>{markers}</ListVersionsResult>");
        ListObjectVersionsResponse versions = new ListObjectVersionsResponse();
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), versions, new Dictionary<string, string>(StringComparer.Ordinal), versionContent);
        Assert.Equal("a b+c", versions.KeyMarker);
        Assert.Equal("d e+f", versions.NextKeyMarker);

        using ContentStream uploadContent = CreateContent($"<ListMultipartUploadsResult>{markers}</ListMultipartUploadsResult>");
        ListMultipartUploadsResponse uploads = new ListMultipartUploadsResponse();
        new ListMultipartUploadsResponseMarshal().MarshalResponse(CreateConfig(), uploads, new Dictionary<string, string>(StringComparer.Ordinal), uploadContent);
        Assert.Equal("a b+c", uploads.KeyMarker);
        Assert.Equal("d e+f", uploads.NextKeyMarker);
    }

    [Fact]
    public void ListObjectsDecodesCommonPrefixes()
    {
        const string xml = """
                           <ListBucketResult>
                             <EncodingType>url</EncodingType>
                             <CommonPrefixes><Prefix>foo%20bar/</Prefix></CommonPrefixes>
                           </ListBucketResult>
                           """;
        ListObjectsResponse response = new ListObjectsResponse();

        using ContentStream content = CreateContent(xml);
        new ListObjectsResponseMarshal().MarshalResponse(CreateConfig(), response, new Dictionary<string, string>(StringComparer.Ordinal), content);

        Assert.Equal("foo bar/", Assert.Single(response.CommonPrefixes));
    }

    [Fact]
    public void ListObjectVersionsDecodesCommonPrefixes()
    {
        const string xml = """
                           <ListVersionsResult>
                             <EncodingType>url</EncodingType>
                             <CommonPrefixes><Prefix>foo%20bar/</Prefix></CommonPrefixes>
                           </ListVersionsResult>
                           """;
        ListObjectVersionsResponse response = new ListObjectVersionsResponse();

        using ContentStream content = CreateContent(xml);
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), response, new Dictionary<string, string>(StringComparer.Ordinal), content);

        Assert.Equal("foo bar/", Assert.Single(response.CommonPrefixes));
    }

    [Fact]
    public void ListObjectVersionsReadsSizesLargerThanInt32()
    {
        const string xml = """
                           <ListVersionsResult>
                             <Version>
                               <Key>large-object</Key><VersionId>v1</VersionId><IsLatest>true</IsLatest>
                               <LastModified>2026-09-26T12:00:00.000Z</LastModified><ETag>"etag"</ETag><Size>4294967296</Size>
                             </Version>
                           </ListVersionsResult>
                           """;

        using ContentStream content = CreateContent(xml);
        ListObjectVersionsResponse response = new ListObjectVersionsResponse();
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), response, new Dictionary<string, string>(StringComparer.Ordinal), content);

        Assert.Equal(4294967296L, Assert.Single(response.Versions).Size);
    }

    [Fact]
    public void ListingsAcceptOwnersWithoutCanonicalIds()
    {
        const string objectsXml = """
                                  <ListBucketResult>
                                    <Contents><Key>one</Key><LastModified>2026-09-26T12:00:00Z</LastModified><Size>1</Size><Owner><DisplayName>alice</DisplayName></Owner></Contents>
                                    <Contents><Key>two</Key><LastModified>2026-09-26T12:00:00Z</LastModified><Size>2</Size></Contents>
                                  </ListBucketResult>
                                  """;
        const string versionsXml = """
                                   <ListVersionsResult>
                                     <Version><Key>one</Key><VersionId>v1</VersionId><IsLatest>true</IsLatest><LastModified>2026-09-26T12:00:00Z</LastModified><ETag>"etag"</ETag><Size>1</Size><Owner><DisplayName>alice</DisplayName></Owner></Version>
                                     <Version><Key>two</Key><VersionId>v2</VersionId><IsLatest>false</IsLatest><LastModified>2026-09-26T12:00:00Z</LastModified><ETag>"etag"</ETag><Size>2</Size></Version>
                                   </ListVersionsResult>
                                   """;

        using ContentStream objectsContent = CreateContent(objectsXml);
        ListObjectsResponse objects = new ListObjectsResponse();
        new ListObjectsResponseMarshal().MarshalResponse(CreateConfig(), objects, new Dictionary<string, string>(StringComparer.Ordinal), objectsContent);

        using ContentStream versionsContent = CreateContent(versionsXml);
        ListObjectVersionsResponse versions = new ListObjectVersionsResponse();
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), versions, new Dictionary<string, string>(StringComparer.Ordinal), versionsContent);

        Assert.Equal("alice", objects.Objects[0].Owner?.Name);
        Assert.Equal(string.Empty, objects.Objects[0].Owner?.Id);
        Assert.Equal("two", objects.Objects[1].ObjectKey);
        Assert.Equal("alice", versions.Versions[0].Owner?.Name);
        Assert.Equal(string.Empty, versions.Versions[0].Owner?.Id);
        Assert.Equal("two", versions.Versions[1].ObjectKey);
    }

    [Fact]
    public void ListingsPreserveMultipleChecksumAlgorithms()
    {
        const string objectsXml = """
                                  <ListBucketResult>
                                    <Contents><Key>object</Key><LastModified>2026-09-26T12:00:00Z</LastModified><Size>1</Size><ChecksumAlgorithm>CRC32</ChecksumAlgorithm><ChecksumAlgorithm>SHA256</ChecksumAlgorithm></Contents>
                                  </ListBucketResult>
                                  """;
        const string versionsXml = """
                                   <ListVersionsResult>
                                     <Version><Key>object</Key><VersionId>v1</VersionId><IsLatest>true</IsLatest><LastModified>2026-09-26T12:00:00Z</LastModified><ETag>"etag"</ETag><Size>1</Size><ChecksumAlgorithm>CRC32</ChecksumAlgorithm><ChecksumAlgorithm>SHA256</ChecksumAlgorithm></Version>
                                   </ListVersionsResult>
                                   """;

        using ContentStream objectsContent = CreateContent(objectsXml);
        ListObjectsResponse objects = new ListObjectsResponse();
        new ListObjectsResponseMarshal().MarshalResponse(CreateConfig(), objects, new Dictionary<string, string>(StringComparer.Ordinal), objectsContent);

        using ContentStream versionsContent = CreateContent(versionsXml);
        ListObjectVersionsResponse versions = new ListObjectVersionsResponse();
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), versions, new Dictionary<string, string>(StringComparer.Ordinal), versionsContent);

        Assert.Equal(new[] { ChecksumAlgorithm.Crc32, ChecksumAlgorithm.Sha256 }, Assert.Single(objects.Objects).ChecksumAlgorithms);
        Assert.Equal(new[] { ChecksumAlgorithm.Crc32, ChecksumAlgorithm.Sha256 }, Assert.Single(versions.Versions).ChecksumAlgorithms);
    }

    [Theory]
    [InlineData("<StorageClass></StorageClass><ChecksumAlgorithm></ChecksumAlgorithm><ChecksumType></ChecksumType>", StorageClass.Unknown)]
    [InlineData("<StorageClass/><ChecksumAlgorithm/><ChecksumType/>", StorageClass.Unknown)]
    [InlineData("", StorageClass.Unknown)]
    [InlineData("<StorageClass>STANDARD_IA</StorageClass>", StorageClass.StandardIa)]
    public void ListMultipartUploadsAcceptsEmptyOptionalValues(string optional, StorageClass expected)
    {
        // MinIO sends the elements but leaves them empty.
        string xml = $"""
                      <ListMultipartUploadsResult>
                        <Upload><Key>first</Key><UploadId>id1</UploadId><Initiator><ID></ID><DisplayName></DisplayName></Initiator><Owner><ID></ID><DisplayName></DisplayName></Owner>{optional}<Initiated>2026-09-26T12:00:00.000Z</Initiated></Upload>
                        <Upload><Key>second</Key><UploadId>id2</UploadId><StorageClass>STANDARD</StorageClass><Initiated>2026-09-26T12:00:00.000Z</Initiated></Upload>
                      </ListMultipartUploadsResult>
                      """;
        ListMultipartUploadsResponse response = new ListMultipartUploadsResponse();

        using ContentStream content = CreateContent(xml);
        new ListMultipartUploadsResponseMarshal().MarshalResponse(CreateConfig(), response, new Dictionary<string, string>(StringComparer.Ordinal), content);

        Assert.Equal(["first", "second"], response.Uploads.Select(static upload => upload.ObjectKey));
        Assert.Equal([expected, StorageClass.Standard], response.Uploads.Select(static upload => upload.StorageClass));
        Assert.Equal(ChecksumAlgorithm.Unknown, response.Uploads[0].ChecksumAlgorithm);
        Assert.Equal(ChecksumType.Unknown, response.Uploads[0].ChecksumType);
    }

    [Fact]
    public void ListPartsAcceptsEmptyOptionalValues()
    {
        const string xml = """
                           <ListPartsResult>
                             <Key>object</Key><UploadId>id</UploadId><StorageClass></StorageClass><IsTruncated>false</IsTruncated><ChecksumAlgorithm></ChecksumAlgorithm><ChecksumType></ChecksumType>
                             <Part><PartNumber>1</PartNumber><LastModified>2026-09-26T12:00:00.000Z</LastModified><ETag>"etag"</ETag><Size>5</Size></Part>
                           </ListPartsResult>
                           """;
        ListPartsResponse response = new ListPartsResponse();

        using ContentStream content = CreateContent(xml);
        new ListPartsResponseMarshal().MarshalResponse(CreateConfig(), response, new Dictionary<string, string>(StringComparer.Ordinal), content);

        Assert.Equal(StorageClass.Unknown, response.StorageClass);
        Assert.Equal(ChecksumAlgorithm.Unknown, response.ChecksumAlgorithm);
        Assert.Equal(ChecksumType.Unknown, response.ChecksumType);
        Assert.Equal(5, Assert.Single(response.Parts).Size);
    }

    [Fact]
    public void ListingsAcceptEmptyChecksumValues()
    {
        const string optional = "<ChecksumAlgorithm></ChecksumAlgorithm><ChecksumType></ChecksumType>";
        const string objectsXml = "<ListBucketResult><Contents><Key>object</Key><LastModified>2026-09-26T12:00:00Z</LastModified><Size>1</Size>" + optional + "</Contents></ListBucketResult>";
        const string versionsXml = "<ListVersionsResult><Version><Key>object</Key><VersionId>v1</VersionId><IsLatest>true</IsLatest><LastModified>2026-09-26T12:00:00Z</LastModified><ETag>\"etag\"</ETag><Size>1</Size>" + optional + "</Version></ListVersionsResult>";

        using ContentStream objectsContent = CreateContent(objectsXml);
        ListObjectsResponse objects = new ListObjectsResponse();
        new ListObjectsResponseMarshal().MarshalResponse(CreateConfig(), objects, new Dictionary<string, string>(StringComparer.Ordinal), objectsContent);

        using ContentStream versionsContent = CreateContent(versionsXml);
        ListObjectVersionsResponse versions = new ListObjectVersionsResponse();
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), versions, new Dictionary<string, string>(StringComparer.Ordinal), versionsContent);

        Assert.Empty(Assert.Single(objects.Objects).ChecksumAlgorithms);
        Assert.Equal(ChecksumType.Unknown, objects.Objects[0].ChecksumType);
        Assert.Empty(Assert.Single(versions.Versions).ChecksumAlgorithms);
        Assert.Equal(ChecksumType.Unknown, versions.Versions[0].ChecksumType);
    }

    [Fact]
    public void CompletionAndCopyAcceptAnEmptyChecksumType()
    {
        using ContentStream completeContent = CreateContent("<CompleteMultipartUploadResult><ETag>etag</ETag><ChecksumType></ChecksumType></CompleteMultipartUploadResult>");
        CompleteMultipartUploadResponse complete = new CompleteMultipartUploadResponse();
        new CompleteMultipartUploadResponseMarshal().MarshalResponse(CreateConfig(), complete, new Dictionary<string, string>(StringComparer.Ordinal), completeContent);

        using ContentStream copyContent = CreateContent("<CopyObjectResult><ETag>etag</ETag><ChecksumType></ChecksumType></CopyObjectResult>");
        CopyObjectResponse copy = new CopyObjectResponse();
        new CopyObjectResponseMarshal().MarshalResponse(CreateConfig(), copy, new Dictionary<string, string>(StringComparer.Ordinal), copyContent);

        Assert.Equal(ChecksumType.Unknown, complete.ChecksumType);
        Assert.Equal(ChecksumType.Unknown, copy.ChecksumType);
    }

    [Fact]
    public void ListingsAcceptAnEmptyStorageClass()
    {
        const string objectsXml = "<ListBucketResult><Contents><Key>object</Key><LastModified>2026-09-26T12:00:00Z</LastModified><Size>1</Size><StorageClass></StorageClass></Contents></ListBucketResult>";
        const string versionsXml = "<ListVersionsResult><Version><Key>object</Key><VersionId>v1</VersionId><IsLatest>true</IsLatest><LastModified>2026-09-26T12:00:00Z</LastModified><ETag>\"etag\"</ETag><Size>1</Size><StorageClass></StorageClass></Version></ListVersionsResult>";

        using ContentStream objectsContent = CreateContent(objectsXml);
        ListObjectsResponse objects = new ListObjectsResponse();
        new ListObjectsResponseMarshal().MarshalResponse(CreateConfig(), objects, new Dictionary<string, string>(StringComparer.Ordinal), objectsContent);

        using ContentStream versionsContent = CreateContent(versionsXml);
        ListObjectVersionsResponse versions = new ListObjectVersionsResponse();
        new ListObjectVersionsResponseMarshal().MarshalResponse(CreateConfig(), versions, new Dictionary<string, string>(StringComparer.Ordinal), versionsContent);

        Assert.Equal(StorageClass.Unknown, Assert.Single(objects.Objects).StorageClass);
        Assert.Equal(StorageClass.Unknown, Assert.Single(versions.Versions).StorageClass);
    }

    [Fact]
    public void ErrorXmlReaderRejectsDtds()
    {
        const string xml = """
                           <!DOCTYPE Error [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
                           <Error><Code>InvalidArgument</Code><Message>&xxe;</Message></Error>
                           """;

        using ContentStream content = CreateContent(xml);
        using XmlReader reader = XmlReader.Create(content);
        Assert.Throws<XmlException>(() => ErrorHandler.Create(reader));
    }

    private static SimpleS3Config CreateConfig() => new SimpleS3Config { AutoUrlDecodeResponses = true };

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "The returned ContentStream owns and disposes the memory stream.")]
    private static ContentStream CreateContent(string xml)
    {
        MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return new ContentStream(stream, stream.Length);
    }
}