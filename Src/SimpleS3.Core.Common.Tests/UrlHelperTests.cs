using System.Net;
using System.Net.Sockets;
using System.Text;
using Genbox.SimpleS3.Core.Common.Helpers;

namespace Genbox.SimpleS3.Core.Common.Tests;

public class UrlHelperTests
{
    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData("a/../..././b")]
    public void DotSegmentsAreNeitherEscapedNorResolved(string key)
    {
        Assert.Equal(key, UrlHelper.UrlPathEncode(key));
        Uri uri = UrlHelper.CreateUriWithoutPathNormalization("https://example.com/" + key);
        Assert.Equal("/" + key, uri.AbsolutePath);
    }

    [Theory]
    [InlineData("https://example.com/a/./b", true)]
    [InlineData("https://example.com/a/..", true)]
    [InlineData("https://example.com/%2E/b", true)]
    [InlineData("https://example.com/.%2e/b", true)]
    [InlineData("https://example.com/a/.../.b/b.", false)]
    [InlineData("https://example.com/a?prefix=/../", false)]
    [InlineData("https://example.com", false)]
    public void DotSegmentsAreDetectedForOldRuntimes(string address, bool expected) => Assert.Equal(expected, UrlHelper.ContainsDotSegment(address));

    [Fact]
    public async Task HttpClientSendsDotSegmentsUnchanged()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using HttpClient client = new HttpClient();
        Task<string> send = client.GetStringAsync(UrlHelper.CreateUriWithoutPathNormalization($"http://127.0.0.1:{port}/bucket/a/.././b"), token);

        using TcpClient connection = await listener.AcceptTcpClientAsync(token);
        await using NetworkStream stream = connection.GetStream();
        using StreamReader reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
        string? requestLine = await reader.ReadLineAsync(token);

        while (!string.IsNullOrEmpty(await reader.ReadLineAsync(token)))
        {
            // Read to the end of the headers
        }

        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), token);
        await send;

        Assert.Equal("GET /bucket/a/.././b HTTP/1.1", requestLine);
    }
}
