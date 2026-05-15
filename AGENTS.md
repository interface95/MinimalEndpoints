# AGENTS.md

## Commands

- Build like CI: `dotnet build --configuration Release`.
- Test like CI: `dotnet test --configuration Release`.
- Run one generator test: `dotnet test --filter "FullyQualifiedName~GeneratorTests.Skip_Attribute_Excludes_Endpoint"`.
- Run the end-to-end sample: `dotnet run --project samples/SampleWebApi`.
- Pack locally: `dotnet pack src/MinimalEndpoints.Abstractions/MinimalEndpoints.Abstractions.csproj -c Release -o ./nupkgs` and `dotnet pack src/MinimalEndpoints.Generator/MinimalEndpoints.Generator.csproj -c Release -o ./nupkgs`.

## Package boundaries

- This repo ships two NuGet packages: `src/MinimalEndpoints.Abstractions` is the public runtime surface (`net8.0`, `Microsoft.AspNetCore.App` framework reference); `src/MinimalEndpoints.Generator` is the Roslyn incremental source generator (`netstandard2.0`, `IsRoslynComponent=true`).
- The generator must not reference `MinimalEndpoints.Abstractions`; it resolves public types by metadata-name strings in `MinimalEndpointsGenerator.cs`.
- Consumers load the generator as an analyzer with `OutputItemType="Analyzer"` and `ReferenceOutputAssembly="false"`; see `samples/SampleWebApi/SampleWebApi.csproj`.

## Generator invariants

- Endpoint discovery is compile-time only: non-abstract classes are included when they inherit the configured/default base type, implement the configured/default interface, carry `[ApiEndpoint]`, or expose supported public static methods with MinimalEndpoints HTTP method attributes.
- `[ApiEndpoint(Skip = true)]` excludes an endpoint; lifetime defaults to singleton unless assembly options or endpoint attributes override it.
- Emitted endpoint order is `Order`, then fully qualified type name using ordinal comparison.
- Generated output is `{GeneratedClassName}.g.cs`; defaults include `GeneratedApiEndpoints`, `AddApiEndpoints`, and `MapApiEndpoints`.
- `Register(WebApplication)` and `Register(IEndpointRouteBuilder)` are detected separately; generated map overloads adapt to the available signatures.
- `EndpointLifetime` is duplicated inside the generator and read from attribute typed constants as `int`; keep numeric values aligned with `Abstractions/EndpointLifetime.cs`.
- `IsExternalInit.cs` exists because the generator targets `netstandard2.0` while using records.

## Tests and samples

- `tests/MinimalEndpoints.Tests` references only the generator project, not Abstractions.
- `GeneratorTests.cs` inlines copies of the Abstractions API into source strings passed to `CSharpGeneratorDriver`; changing public attributes/options/interfaces/base types means updating those inline copies.
- Generated code assertions are direct `Assert.Contains` / `Assert.DoesNotContain` string checks; there is no snapshot framework.
- The test harness manually adds ASP.NET Core routing references from the `Microsoft.AspNetCore.App.Ref` pack.
- `samples/SampleWebApi` is the integration smoke path for generated `AddApiEndpoints()` and `MapApiEndpoints()` plus base-class, method-attribute routing, attribute order/lifetime, and skip behavior.

## CI and packaging gotchas

- CI uses .NET `8.0.x`, then `dotnet restore`, `dotnet build --no-restore --configuration Release`, and `dotnet test --no-build --configuration Release --verbosity normal`.
- NuGet publish runs only for tags matching `v*`.
- The publish job packs with `dotnet pack --no-build`; keep the generator DLL packed via the static `<None Include="$(OutputPath)/MinimalEndpoints.Generator.dll" Pack="true" PackagePath="analyzers/dotnet/cs" />` item unless intentionally changing analyzer packaging semantics.
