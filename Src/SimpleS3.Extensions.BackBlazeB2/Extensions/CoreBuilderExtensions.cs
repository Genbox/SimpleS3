using Genbox.SimpleS3.Core.Abstracts;
using Genbox.SimpleS3.Core.Abstracts.Provider;
using Genbox.SimpleS3.Core.Abstracts.Region;
using Genbox.SimpleS3.Core.Common.Extensions;
using Genbox.SimpleS3.Core.Common.Helpers;
using Genbox.SimpleS3.Core.Common.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Genbox.SimpleS3.Extensions.BackBlazeB2.Extensions;

/// <summary>Provides the <c>CoreBuilderExtensions</c> API.</summary>
public static class CoreBuilderExtensions
{
    /// <summary>Provides the <c>UseBackBlazeB2</c> API.</summary>
    public static ICoreBuilder UseBackBlazeB2(this ICoreBuilder clientBuilder, Action<BackBlazeB2Config> config) => clientBuilder.UseBackBlazeB2((b2Config, _) => config.Invoke(b2Config));

    /// <summary>Provides the <c>UseBackBlazeB2</c> API.</summary>
    public static ICoreBuilder UseBackBlazeB2(this ICoreBuilder clientBuilder, Action<BackBlazeB2Config, IServiceProvider> config)
    {
        Validator.RequireNotNull(clientBuilder);

        clientBuilder.Services.Configure(config);
        return clientBuilder.UseBackBlazeB2();
    }

    /// <summary>Provides the <c>UseBackBlazeB2</c> API.</summary>
    public static ICoreBuilder UseBackBlazeB2(this ICoreBuilder clientBuilder)
    {
        Validator.RequireNotNull(clientBuilder);

        clientBuilder.Services.AddSingleton<IRegionData, BackblazeB2RegionData>();
        clientBuilder.Services.AddSingleton<IInputValidator, BackblazeB2InputValidator>();

        clientBuilder.Services.PostConfigure<SimpleS3Config>((x, y) =>
        {
            IOptions<BackBlazeB2Config> awsCfg = y.GetRequiredService<IOptions<BackBlazeB2Config>>();
            PropertyHelper.MapObjects(awsCfg.Value, x);
        });

        return clientBuilder;
    }
}