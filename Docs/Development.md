# Development

Run the commands below from the repository root with the .NET 10 SDK. `Build.cs` lists the Builder actions; run `dotnet Build.cs -- --help` for the options.

```powershell
dotnet Build.cs -- build
dotnet Build.cs -- test
dotnet Build.cs -- pack
```

`test` runs the offline test projects (`Src/*.Tests`). The provider tests in `Src/SimpleS3.ProviderTests` are in the `live` group and only run with `dotnet Build.cs -- test --group live`. CI never runs them.

## Provider tests

These tests use real Amazon S3, Backblaze B2, Google Cloud Storage, and Wasabi accounts. They create and delete objects and buckets and change bucket configurations. Use accounts and resources intended for testing.

A plain `dotnet test` of the solution or of the project also runs them against every provider that has a profile on the machine.

### Set up profiles and test buckets

Run the interactive setup utility:

```powershell
dotnet run --project Src/SimpleS3.Utility.TestSetup/SimpleS3.Utility.TestSetup.csproj
```

Select the providers to configure. The utility creates or loads profiles with these names:

- `TestSetup-AmazonS3`
- `TestSetup-BackBlazeB2`
- `TestSetup-GoogleCloudStorage`
- `TestSetup-Wasabi`

Setup uses a test bucket named `testbucket-` followed by the first eight characters of the profile's key ID, converted to lowercase. It configures provider-specific settings on that bucket.

Use credentials for a dedicated test account with permission to exercise the APIs covered by the provider suite.

### Run the provider tests

```powershell
dotnet Build.cs -- test --group live
```

A provider without a profile produces skipped rows that name the missing profile. Tests also skip providers that do not support a feature. Authentication and download failures can fail the run.

Review the passed, failed, and skipped counts and the skip reasons. A successful run with skipped providers does not establish coverage of those providers.

### Request/response auditing

Provider clients use `Src/SimpleS3.ProviderTests/Code/AuditingNetworkDriver.cs` to capture network exchanges. Files are written beneath `NetworkAudit/<run>/<provider>/<sequence>-<response-type>/` in the test output directory.

Each exchange contains `request.json` (UTC timestamp, method, exact signed URL, headers), `response.json` (UTC timestamp, status code, headers), and raw `request.body` / `response.body` files when content streams exist. Transport failures are recorded in `error.txt`.

Bodies are copied to disk as the transport or caller reads them, without buffering the entire payload in memory. An unread or partially read download therefore has an empty or partial body file; repeated reads after seeking are appended. Files are flushed after each read so they can be inspected during a test. These are driver-level captures; headers added internally by HttpClient are not included.

> [!WARNING]
> Headers and bodies are captured verbatim, including the signed `Authorization` header, presigned URLs, session tokens and object contents. Do not share or commit the `NetworkAudit` folder.

### Clean up temporary buckets

Run cleanup after the provider tests:

```powershell
dotnet run --project Src/SimpleS3.Utility.TestCleanup/SimpleS3.Utility.TestCleanup.csproj
```

Select the providers to clean up. The utility empties and deletes buckets matching `tempbucket-{guid}` for those providers and reports the result for each bucket. It leaves the configured `testbucket-...` bucket and locally stored profiles in place.
