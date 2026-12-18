#!/usr/bin/env dotnet
// The Builder actions of this repository. Run "dotnet Build.cs -- --help" for the actions and options.
// global.json pins Genbox.Sdk.Build, the SDK that references Builder.
#:sdk Genbox.Sdk.Build

return BuilderHost.Run(args,
[
    new Solution("SimpleS3.slnx",
        Package.Library("Genbox.SimpleS3.Core.Abstracts"),
        Package.Library("Genbox.SimpleS3.Core.Common"),
        Package.Library("Genbox.SimpleS3.Core"),
        Package.Library("Genbox.SimpleS3.ProviderBase"),
        Package.Library("Genbox.SimpleS3.Extensions.HttpClient"),
        Package.Library("Genbox.SimpleS3.Extensions.HttpClientFactory"),
        Package.Library("Genbox.SimpleS3.Extensions.HttpClientFactory.Polly"),
        Package.Library("Genbox.SimpleS3.Extensions.ProfileManager"),
        Package.Library("Genbox.SimpleS3.Extensions.AmazonS3"),
        Package.Library("Genbox.SimpleS3.Extensions.BackBlazeB2"),
        Package.Library("Genbox.SimpleS3.Extensions.GenericS3"),
        Package.Library("Genbox.SimpleS3.Extensions.GoogleCloudStorage"),
        Package.Library("Genbox.SimpleS3.Extensions.Wasabi"),
        Package.Library("Genbox.SimpleS3.AmazonS3"),
        Package.Library("Genbox.SimpleS3.BackBlazeB2"),
        Package.Library("Genbox.SimpleS3.GenericS3"),
        Package.Library("Genbox.SimpleS3.GoogleCloudStorage"),
        Package.Library("Genbox.SimpleS3.Wasabi")),
    new Test("*.Tests"),
    // Live tests against real provider accounts. They need the TestSetup profiles; run them with "test --group live".
    new Test("SimpleS3.ProviderTests") { Group = "live" },
    new Benchmark("SimpleS3.Core.Benchmarks")
]);
