using System.Diagnostics.CodeAnalysis;
using System.Net;
using Genbox.SimpleS3.Core.Common.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Genbox.SimpleS3.Extensions.HttpClient.Extensions;

/// <summary>Provides the <c>HttpClientBuilderExtensions</c> API.</summary>
public static class HttpClientBuilderExtensions
{
    /// <summary>Provides the <c>UseProxy</c> API.</summary>
    public static IHttpClientBuilder UseProxy(this IHttpClientBuilder builder, Func<IServiceProvider, IWebProxy> proxyFactory)
    {
        Validator.RequireNotNull(builder);

        builder.Services.Configure<HttpBuilderActions>(builder.Name, actions =>
        {
            actions.HttpHandlerActions.Add((provider, baseHandler) =>
            {
                //When compiled to Blazor, the baseHandler is a BrowserHttpHandler, which does not support setting the settings below
                if (baseHandler is HttpClientHandler handler)
                {
                    handler.Proxy = proxyFactory(provider);
                    handler.UseProxy = true;
                }
            });
        });

        return builder;
    }

    /// <summary>Provides the <c>UseProxy</c> API.</summary>
    public static IHttpClientBuilder UseProxy(this IHttpClientBuilder builder, IWebProxy proxy) => builder.UseProxy(_ => proxy);

    /// <summary>Provides the <c>UseProxy</c> API.</summary>
    [SuppressMessage("Design", "CA1054", Justification = "Shipped convenience overload; the IWebProxy overload covers callers that already have a Uri.")]
    public static IHttpClientBuilder UseProxy(this IHttpClientBuilder builder, string proxyUrl) => builder.UseProxy(new WebProxy(proxyUrl));
}