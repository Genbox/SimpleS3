using System.Diagnostics.CodeAnalysis;
using System.Net;
using Genbox.SimpleS3.Core.Abstracts.Wrappers;
using Genbox.SimpleS3.Core.Common.Extensions;
using Genbox.SimpleS3.Core.Common.Validation;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Internal;
using Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Retry;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace Genbox.SimpleS3.Extensions.HttpClientFactory.Polly.Extensions;

/// <summary>Provides the <c>HttpClientBuilderExtensions</c> API.</summary>
[PublicAPI]
public static class HttpClientBuilderExtensions
{
    private static readonly Func<HttpResponseMessage, bool> _transientResponses = resp => (int)resp.StatusCode >= (int)HttpStatusCode.InternalServerError || resp.StatusCode == HttpStatusCode.RequestTimeout || resp.Content is BufferedErrorContent { IsRequestTimeout: true };
    [SuppressMessage("Security", "S2245", Justification = "Retry jitter is non-security-sensitive; Random avoids unnecessary cryptographic allocation.")]
    private static readonly Random _rng = new Random();

    /// <summary>Provides the <c>UseRetryAndTimeout</c> API.</summary>
    public static IHttpClientBuilder UseRetryAndTimeout(this IHttpClientBuilder builder, int retries, TimeSpan timeout)
    {
        Validator.RequireNotNull(builder);

        builder.Services.Configure<PollyConfig>(builder.Name, x =>
        {
            x.Timeout = timeout;
            x.Retries = retries;
        });

        return builder.UseRetryAndTimeout();
    }

    /// <summary>Provides the <c>UseRetryAndTimeout</c> API.</summary>
    public static IHttpClientBuilder UseRetryAndTimeout(this IHttpClientBuilder builder, Action<PollyConfig> configure)
    {
        Validator.RequireNotNull(builder);

        builder.Services.Configure(builder.Name, configure);
        return builder.UseRetryAndTimeout();
    }

    /// <summary>Provides the <c>UseRetryAndTimeout</c> API.</summary>
    public static IHttpClientBuilder UseRetryAndTimeout(this IHttpClientBuilder builder)
    {
        Validator.RequireNotNull(builder);

        //Add IRequestStreamWrapper if it does not already exist. We need to add it such that it is combined with other IRequestStreamWrapper
        builder.Services.AddSingleton<IRequestStreamWrapper>(provider => ActivatorUtilities.CreateInstance<RetryableBufferingStreamWrapper>(provider, builder.Name));

        if (TryAddPolicyRegistration(builder.Services, builder.Name))
        {
            builder.Services.Configure<HttpClientFactoryOptions>(builder.Name, (x, provider) =>
            {
                IOptionsMonitor<PollyConfig> options = provider.GetRequiredService<IOptionsMonitor<PollyConfig>>();
                PollyConfig config = options.Get(builder.Name);

                // Add a policy that will handle transient HTTP & Networking errors
                PolicyBuilder<HttpResponseMessage> b = Policy<HttpResponseMessage>
                                                       .Handle<IOException>() // Handle network errors
                                                       .Or<HttpRequestException>() // Handle other HttpClient errors
                                                       .Or<TimeoutRejectedException>() // Handle Polly timeouts
                                                       .OrResult(_transientResponses); // Handle transient-error responses

                //When we use Polly, we don't want to use HttpClient's weird timeout
                x.HttpClientActions.Add(client => client.Timeout = TimeSpan.FromHours(100));

                AsyncRetryPolicy<HttpResponseMessage> retryPolicy = b.WaitAndRetryAsync(config.Retries, retryAttempt => GetDelay(config, retryAttempt),
                    (outcome, _, _, _) => outcome.Result?.Dispose());

                AsyncTimeoutPolicy<HttpResponseMessage> timeoutPolicy = Policy.TimeoutAsync<HttpResponseMessage>(config.Timeout);

                IAsyncPolicy<HttpResponseMessage>? finalPolicy = retryPolicy.WrapAsync(timeoutPolicy);
                x.HttpMessageHandlerBuilderActions.Add(h => h.AdditionalHandlers.Add(new PollyHttpMessageHandler(finalPolicy)));
            });
        }

        return builder;
    }

    private static bool TryAddPolicyRegistration(IServiceCollection services, string name)
    {
        foreach (ServiceDescriptor descriptor in services)
        {
            if (descriptor.ServiceType == typeof(PollyPolicyRegistration) && descriptor.ImplementationInstance is PollyPolicyRegistration registration && registration.Name == name)
                return false;
        }

        services.AddSingleton(new PollyPolicyRegistration(name));
        return true;
    }

    private static TimeSpan GetDelay(PollyConfig config, int retryAttempt) => config.RetryMode switch
    {
        RetryMode.NoDelay => TimeSpan.Zero,
        RetryMode.LinearDelay => TimeSpan.FromSeconds(retryAttempt),
        RetryMode.LinearDelayJitter => TimeSpan.FromSeconds(retryAttempt) + GetJitter(config),
        RetryMode.ExponentialBackoff => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
        RetryMode.ExponentialBackoffJitter => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)) + GetJitter(config),
        _ => throw new InvalidOperationException($"Unsupported retry mode: {config.RetryMode}")
    };

    [SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Retry jitter is non-security-sensitive; Random avoids unnecessary cryptographic allocation.")]
    private static TimeSpan GetJitter(PollyConfig config)
    {
        int maxDelay = (int)config.MaxRandomDelay.TotalMilliseconds;

        if (maxDelay <= 0)
            return TimeSpan.Zero;

        lock (_rng)
            return TimeSpan.FromMilliseconds(_rng.Next(0, maxDelay));
    }

    private sealed class PollyPolicyRegistration(string name)
    {
        public string Name { get; } = name;
    }
}