# AGENTS.md

## Commands

- Build like CI: `dotnet build --configuration Release`.
- Test like CI: `dotnet test --configuration Release`.
- Run one generator test: `dotnet test --filter "FullyQualifiedName~GeneratorTests.Skip_Attribute_Excludes_Endpoint"`.
- Run the end-to-end sample: `dotnet run --project samples/SampleWebApi`.
- Pack locally: `dotnet pack src/MinimalEndpoints.Abstractions/MinimalEndpoints.Abstractions.csproj -c Release -o ./nupkgs` and `dotnet pack src/MinimalEndpoints.Generator/MinimalEndpoints.Generator.csproj -c Release -o ./nupkgs`.
- Check the packed packages: pack both with the same `-p:Version=X`, then `eng/verify-packages.sh ./nupkgs X`.

## Package boundaries

- This repo ships two NuGet packages: `src/MinimalEndpoints.Abstractions` is the public runtime surface (`net8.0`, `Microsoft.AspNetCore.App` framework reference); `src/MinimalEndpoints.Generator` is the Roslyn incremental source generator (`netstandard2.0`, `IsRoslynComponent=true`).
- The generator must not reference `MinimalEndpoints.Abstractions`; it resolves public types by metadata-name strings in `MetadataNames.cs`.
- Consumers load the generator as an analyzer with `OutputItemType="Analyzer"` and `ReferenceOutputAssembly="false"`; see `samples/SampleWebApi/SampleWebApi.csproj`.

## Generator invariants

- Endpoint discovery is compile-time only: non-abstract classes are included when they inherit the configured/default base type, implement the configured/default interface, carry `[ApiEndpoint]`, or expose supported public static methods with MinimalEndpoints HTTP method attributes.
- `[ApiEndpoint(Skip = true)]` excludes an endpoint. Endpoints are always registered as singletons; `Lifetime`/`DefaultLifetime` are obsolete and ignored by the generator.
- Emitted endpoint order is `Order`, then fully qualified type name using ordinal comparison.
- Generated output is `{GeneratedClassName}.g.cs`; defaults include `GeneratedApiEndpoints`, `AddApiEndpoints`, and `MapApiEndpoints`.
- `Register(WebApplication)` and `Register(IEndpointRouteBuilder)` are detected separately; generated map overloads adapt to the available signatures. The lookup walks base classes (stopping at `ApiEndpointBase`), then explicit/default interface implementations. A `Register` inherited from a class that is itself mapped is not mapped again.
- Anything recognized as an endpoint or route method but not mapped must report a diagnostic (`EndpointDiagnostics.cs`) with a real source location, so `#pragma` and `.editorconfig` can suppress it.
- Code is split by stage: `MinimalEndpointsGenerator.cs` (pipeline), `GeneratorOptions.cs` (options), `EndpointAnalyzer.cs` (discovery and diagnostics), `EndpointEmitter.cs` (output). Models passed to the output stage must compare by value: no symbols, no raw `ImmutableArray` (`EquatableArray`).
- Generated code writes every type name with `global::`.
- `IsExternalInit.cs` exists because the generator targets `netstandard2.0` while using records.

## Tests and samples

- `tests/MinimalEndpoints.Tests` references only the generator project, not Abstractions.
- `GeneratorTests.cs` inlines copies of the Abstractions API into source strings passed to `CSharpGeneratorDriver`; changing public attributes/options/interfaces/base types means updating those inline copies.
- Generated code assertions are direct `Assert.Contains` / `Assert.DoesNotContain` string checks; there is no snapshot framework.
- The test project references the ASP.NET Core shared framework; the harness compiles against the assemblies of the running process and rolls forward when .NET 8 is not installed.
- `samples/SampleWebApi` is the integration smoke path for generated `AddApiEndpoints()` and `MapApiEndpoints()` plus base-class, method-attribute routing, attribute order, and skip behavior.

## CI and packaging gotchas

- `global.json` pins the .NET 10 SDK; CI also installs the .NET `8.0.x` runtime that tests target. CI restores, builds, tests, packs, and runs `eng/verify-packages.sh`, which builds and calls the sample using only the packed packages.
- NuGet publish runs only for `vMAJOR.MINOR.PATCH[-PRERELEASE]` tags on `main`.
- Pass `-p:Version` to both build and pack: `ME0005` compares the assembly versions of the two packages.
- The publish job packs with `dotnet pack --no-build`; keep the generator DLL packed via the static `<None Include="$(OutputPath)/MinimalEndpoints.Generator.dll" Pack="true" PackagePath="analyzers/dotnet/cs" />` item unless intentionally changing analyzer packaging semantics.
