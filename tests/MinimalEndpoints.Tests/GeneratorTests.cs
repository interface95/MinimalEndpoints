using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MinimalEndpoints.Generator;
using Xunit;

namespace MinimalEndpoints.Tests;

public class GeneratorTests
{
    private const string CommonAbstractions = """
        using Microsoft.AspNetCore.Routing;

        namespace MinimalEndpoints.Abstractions
        {
            public interface IApiEndpoint { void Register(IEndpointRouteBuilder routes); }
            public abstract class ApiEndpointBase : IApiEndpoint { public virtual void Register(IEndpointRouteBuilder routes) { } }
            public enum EndpointLifetime { Unspecified = 0, Singleton = 1, Scoped = 2, Transient = 3 }
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class ApiEndpointAttribute : System.Attribute
            {
                public EndpointLifetime Lifetime { get; set; }
                public bool Skip { get; set; }
                public int Order { get; set; }
            }
            [System.AttributeUsage(System.AttributeTargets.Assembly)]
            public sealed class ApiEndpointsOptionsAttribute : System.Attribute
            {
                public System.Type? BaseType { get; set; }
                public System.Type? InterfaceType { get; set; }
                public string? GeneratedNamespace { get; set; }
                public string? GeneratedClassName { get; set; }
                public string AddMethodName { get; set; } = "AddApiEndpoints";
                public string MapMethodName { get; set; } = "MapApiEndpoints";
                public EndpointLifetime DefaultLifetime { get; set; } = EndpointLifetime.Singleton;
                public bool EmitWebApplicationOverload { get; set; } = true;
                public bool EmitEndpointRouteBuilderOverload { get; set; } = true;
            }
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class RoutePrefixAttribute : System.Attribute
            {
                public RoutePrefixAttribute(string prefix) { Prefix = prefix; }
                public string Prefix { get; }
            }
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class HttpGetAttribute : System.Attribute
            {
                public HttpGetAttribute(string pattern) { Pattern = pattern; }
                public string Pattern { get; }
            }
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class HttpPostAttribute : System.Attribute
            {
                public HttpPostAttribute(string pattern) { Pattern = pattern; }
                public string Pattern { get; }
            }
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class HttpPutAttribute : System.Attribute
            {
                public HttpPutAttribute(string pattern) { Pattern = pattern; }
                public string Pattern { get; }
            }
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class HttpDeleteAttribute : System.Attribute
            {
                public HttpDeleteAttribute(string pattern) { Pattern = pattern; }
                public string Pattern { get; }
            }
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class HttpPatchAttribute : System.Attribute
            {
                public HttpPatchAttribute(string pattern) { Pattern = pattern; }
                public string Pattern { get; }
            }
        }

        """;

    /// <summary>
    /// 辅助方法：运行 Generator 并返回生成的源码
    /// </summary>
    private static (ImmutableArray<Diagnostic> Diagnostics, string[] GeneratedSources) RunGenerator(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);

        // 收集必要的引用
        var references = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Attribute).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location),
        };

        // 添加运行时程序集引用
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        references.Add(MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")));
        references.Add(MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.ComponentModel.dll")));

        // 添加 ASP.NET Core 路由相关引用
        var aspNetAssembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "Microsoft.AspNetCore.Routing.Abstractions");
        if (aspNetAssembly != null)
            references.Add(MetadataReference.CreateFromFile(aspNetAssembly.Location));

        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Routing.Abstractions.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Routing.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Http.Abstractions.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Http.Extensions.dll");
        AddAspNetCoreReference(references, "Microsoft.Extensions.DependencyInjection.Abstractions.dll");
        AddAspNetCoreReference(references, "Microsoft.Extensions.Hosting.Abstractions.dll");

        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new MinimalEndpointsGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);

        var runResult = driver.GetRunResult();
        var generatedSources = runResult.GeneratedTrees
            .Select(t => t.GetText().ToString())
            .ToArray();

        return (diagnostics, generatedSources);
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<Diagnostic> CompilationDiagnostics, string[] GeneratedSources) RunGeneratorWithCompilation(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);

        var references = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Attribute).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location),
        };

        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        references.Add(MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")));
        references.Add(MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.ComponentModel.dll")));
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Routing.Abstractions.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Routing.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Http.Abstractions.dll");
        AddAspNetCoreReference(references, "Microsoft.AspNetCore.Http.Extensions.dll");
        AddAspNetCoreReference(references, "Microsoft.Extensions.DependencyInjection.Abstractions.dll");
        AddAspNetCoreReference(references, "Microsoft.Extensions.Hosting.Abstractions.dll");

        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new MinimalEndpointsGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);

        var runResult = driver.GetRunResult();
        var generatedSources = runResult.GeneratedTrees
            .Select(t => t.GetText().ToString())
            .ToArray();

        var compilationDiagnostics = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return (diagnostics, compilationDiagnostics, generatedSources);
    }

    private static void AddAspNetCoreReference(List<MetadataReference> references, string assemblyName)
    {
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var packsRoot = Path.GetFullPath(Path.Combine(runtimeDir, "..", "..", "..", "packs", "Microsoft.AspNetCore.App.Ref"));
        if (!Directory.Exists(packsRoot))
            return;

        var path = Directory.GetDirectories(packsRoot)
            .Select(dir => Path.Combine(dir, "ref", "net8.0", assemblyName))
            .FirstOrDefault(File.Exists);

        if (path is not null)
            references.Add(MetadataReference.CreateFromFile(path));
    }

    [Fact]
    public void BaseClass_Convention_Generates_Registration()
    {
        var source = """
            using Microsoft.AspNetCore.Routing;

            namespace MinimalEndpoints.Abstractions
            {
                public interface IApiEndpoint { void Register(IEndpointRouteBuilder routes); }
                public abstract class ApiEndpointBase : IApiEndpoint { public abstract void Register(IEndpointRouteBuilder routes); }
                public enum EndpointLifetime { Unspecified = 0, Singleton = 1, Scoped = 2, Transient = 3 }
                [System.AttributeUsage(System.AttributeTargets.Class)]
                public sealed class ApiEndpointAttribute : System.Attribute
                {
                    public EndpointLifetime Lifetime { get; set; }
                    public bool Skip { get; set; }
                    public int Order { get; set; }
                }
                [System.AttributeUsage(System.AttributeTargets.Assembly)]
                public sealed class ApiEndpointsOptionsAttribute : System.Attribute
                {
                    public System.Type? BaseType { get; set; }
                    public System.Type? InterfaceType { get; set; }
                    public string? GeneratedNamespace { get; set; }
                    public string? GeneratedClassName { get; set; }
                    public string AddMethodName { get; set; } = "AddApiEndpoints";
                    public string MapMethodName { get; set; } = "MapApiEndpoints";
                    public EndpointLifetime DefaultLifetime { get; set; } = EndpointLifetime.Singleton;
                    public bool EmitWebApplicationOverload { get; set; } = true;
                    public bool EmitEndpointRouteBuilderOverload { get; set; } = true;
                }
            }

            namespace TestApp
            {
                public class MyEndpoint : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (diagnostics, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("AddSingleton<TestApp.MyEndpoint>", generated);
        Assert.Contains("AddApiEndpoints", generated);
    }

    [Fact]
    public void Skip_Attribute_Excludes_Endpoint()
    {
        var source = """
            using Microsoft.AspNetCore.Routing;

            namespace MinimalEndpoints.Abstractions
            {
                public interface IApiEndpoint { void Register(IEndpointRouteBuilder routes); }
                public abstract class ApiEndpointBase : IApiEndpoint { public abstract void Register(IEndpointRouteBuilder routes); }
                public enum EndpointLifetime { Unspecified = 0, Singleton = 1, Scoped = 2, Transient = 3 }
                [System.AttributeUsage(System.AttributeTargets.Class)]
                public sealed class ApiEndpointAttribute : System.Attribute
                {
                    public EndpointLifetime Lifetime { get; set; }
                    public bool Skip { get; set; }
                    public int Order { get; set; }
                }
                [System.AttributeUsage(System.AttributeTargets.Assembly)]
                public sealed class ApiEndpointsOptionsAttribute : System.Attribute
                {
                    public System.Type? BaseType { get; set; }
                    public System.Type? InterfaceType { get; set; }
                    public string? GeneratedNamespace { get; set; }
                    public string? GeneratedClassName { get; set; }
                    public string AddMethodName { get; set; } = "AddApiEndpoints";
                    public string MapMethodName { get; set; } = "MapApiEndpoints";
                    public EndpointLifetime DefaultLifetime { get; set; } = EndpointLifetime.Singleton;
                    public bool EmitWebApplicationOverload { get; set; } = true;
                    public bool EmitEndpointRouteBuilderOverload { get; set; } = true;
                }
            }

            namespace TestApp
            {
                public class GoodEndpoint : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(IEndpointRouteBuilder routes) { }
                }

                [MinimalEndpoints.Abstractions.ApiEndpoint(Skip = true)]
                public class SkippedEndpoint : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("GoodEndpoint", generated);
        Assert.DoesNotContain("SkippedEndpoint", generated);
    }

    [Fact]
    public void Lifetime_Override_Uses_Scoped()
    {
        var source = """
            using Microsoft.AspNetCore.Routing;

            namespace MinimalEndpoints.Abstractions
            {
                public interface IApiEndpoint { void Register(IEndpointRouteBuilder routes); }
                public abstract class ApiEndpointBase : IApiEndpoint { public abstract void Register(IEndpointRouteBuilder routes); }
                public enum EndpointLifetime { Unspecified = 0, Singleton = 1, Scoped = 2, Transient = 3 }
                [System.AttributeUsage(System.AttributeTargets.Class)]
                public sealed class ApiEndpointAttribute : System.Attribute
                {
                    public EndpointLifetime Lifetime { get; set; }
                    public bool Skip { get; set; }
                    public int Order { get; set; }
                }
                [System.AttributeUsage(System.AttributeTargets.Assembly)]
                public sealed class ApiEndpointsOptionsAttribute : System.Attribute
                {
                    public System.Type? BaseType { get; set; }
                    public System.Type? InterfaceType { get; set; }
                    public string? GeneratedNamespace { get; set; }
                    public string? GeneratedClassName { get; set; }
                    public string AddMethodName { get; set; } = "AddApiEndpoints";
                    public string MapMethodName { get; set; } = "MapApiEndpoints";
                    public EndpointLifetime DefaultLifetime { get; set; } = EndpointLifetime.Singleton;
                    public bool EmitWebApplicationOverload { get; set; } = true;
                    public bool EmitEndpointRouteBuilderOverload { get; set; } = true;
                }
            }

            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.ApiEndpoint(Lifetime = MinimalEndpoints.Abstractions.EndpointLifetime.Scoped)]
                public class ScopedEndpoint : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("AddScoped<TestApp.ScopedEndpoint>", generated);
    }

    [Fact]
    public void Interface_Convention_Generates_Registration()
    {
        var source = """
            using Microsoft.AspNetCore.Routing;

            namespace MinimalEndpoints.Abstractions
            {
                public interface IApiEndpoint { void Register(IEndpointRouteBuilder routes); }
                public abstract class ApiEndpointBase : IApiEndpoint { public abstract void Register(IEndpointRouteBuilder routes); }
                public enum EndpointLifetime { Unspecified = 0, Singleton = 1, Scoped = 2, Transient = 3 }
                [System.AttributeUsage(System.AttributeTargets.Class)]
                public sealed class ApiEndpointAttribute : System.Attribute
                {
                    public EndpointLifetime Lifetime { get; set; }
                    public bool Skip { get; set; }
                    public int Order { get; set; }
                }
                [System.AttributeUsage(System.AttributeTargets.Assembly)]
                public sealed class ApiEndpointsOptionsAttribute : System.Attribute
                {
                    public System.Type? BaseType { get; set; }
                    public System.Type? InterfaceType { get; set; }
                    public string? GeneratedNamespace { get; set; }
                    public string? GeneratedClassName { get; set; }
                    public string AddMethodName { get; set; } = "AddApiEndpoints";
                    public string MapMethodName { get; set; } = "MapApiEndpoints";
                    public EndpointLifetime DefaultLifetime { get; set; } = EndpointLifetime.Singleton;
                    public bool EmitWebApplicationOverload { get; set; } = true;
                    public bool EmitEndpointRouteBuilderOverload { get; set; } = true;
                }
            }

            namespace TestApp
            {
                public class InterfaceEndpoint : MinimalEndpoints.Abstractions.IApiEndpoint
                {
                    public void Register(IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("InterfaceEndpoint", generated);
    }

    [Fact]
    public void HttpGet_Attribute_On_Static_Method_Generates_MapGet_Without_DI_Registration()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("routes.MapGet(\"/items\", TestApp.Items.List);", generated);
        Assert.DoesNotContain("AddSingleton<TestApp.Items>", generated);
        Assert.DoesNotContain("GetRequiredService<TestApp.Items>", generated);
    }

    [Fact]
    public void RoutePrefix_Is_Combined_With_Method_Patterns()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.RoutePrefix("/api")]
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("")]
                    public static string List() => "ok";

                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string Get() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("routes.MapGet(\"/api\", TestApp.Items.List);", generated);
        Assert.Contains("routes.MapGet(\"/api/items\", TestApp.Items.Get);", generated);
    }

    [Fact]
    public void Method_Attribute_And_Manual_Register_Coexist()
    {
        var source = CommonAbstractions + """
            using Microsoft.AspNetCore.Routing;

            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";

                    public override void Register(IEndpointRouteBuilder routes)
                    {
                        routes.MapGet("/manual", () => "manual");
                    }
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("services.AddSingleton<TestApp.Items>();", generated);
        Assert.Contains("routes.MapGet(\"/items\", TestApp.Items.List);", generated);
        Assert.Contains("endpoint.Register(routes);", generated);
    }

    [Fact]
    public void All_Five_Http_Verbs_Are_Emitted()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string Get() => "ok";
                    [MinimalEndpoints.Abstractions.HttpPost("/items")]
                    public static string Post() => "ok";
                    [MinimalEndpoints.Abstractions.HttpPut("/items/{id}")]
                    public static string Put(int id) => "ok";
                    [MinimalEndpoints.Abstractions.HttpDelete("/items/{id}")]
                    public static string Delete(int id) => "ok";
                    [MinimalEndpoints.Abstractions.HttpPatch("/items/{id}")]
                    public static string Patch(int id) => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("routes.MapGet(\"/items\", TestApp.Items.Get);", generated);
        Assert.Contains("routes.MapPost(\"/items\", TestApp.Items.Post);", generated);
        Assert.Contains("routes.MapPut(\"/items/{id}\", TestApp.Items.Put);", generated);
        Assert.Contains("routes.MapDelete(\"/items/{id}\", TestApp.Items.Delete);", generated);
        Assert.Contains("routes.MapPatch(\"/items/{id}\", TestApp.Items.Patch);", generated);
    }

    [Fact]
    public void Skip_Attribute_Excludes_Method_Routes()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.ApiEndpoint(Skip = true)]
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.Empty(sources);
    }

    [Fact]
    public void Method_Only_Class_With_No_Base_Or_Class_Attribute_Is_Discovered()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        Assert.Contains("routes.MapGet(\"/items\", TestApp.Items.List);", sources[0]);
    }

    [Fact]
    public void Invalid_Method_Route_Candidates_Are_Ignored()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/private")]
                    private static string Private() => "no";

                    [MinimalEndpoints.Abstractions.HttpGet("/instance")]
                    public string Instance() => "no";

                    [MinimalEndpoints.Abstractions.HttpGet("/generic")]
                    public static string Generic<T>() => "no";

                    [MinimalEndpoints.Abstractions.HttpGet("/valid")]
                    public static string Valid() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("routes.MapGet(\"/valid\", TestApp.Items.Valid);", generated);
        Assert.DoesNotContain("Private", generated);
        Assert.DoesNotContain("Instance", generated);
        Assert.DoesNotContain("Generic", generated);
    }

    [Fact]
    public void Route_Pattern_Is_Emitted_As_Valid_CSharp_String_Literal()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items/{name:regex(^\\\"x\\\"$)}")]
                    public static string Get(string name) => name;
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.NotEmpty(sources);
        Assert.Empty(compilationDiagnostics);
        Assert.Contains("TestApp.Items.Get", sources[0]);
    }

    [Fact]
    public void Disabled_RouteBuilder_Overload_Does_Not_Emit_Method_Routes_For_Routes()
    {
        var source = """
            [assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(EmitEndpointRouteBuilderOverload = false)]

            """ + CommonAbstractions + """

            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.DoesNotContain("this IEndpointRouteBuilder routes", generated);
        Assert.Contains("this WebApplication app", generated);
        Assert.Contains("app.MapGet(\"/items\", TestApp.Items.List);", generated);
    }

    [Fact]
    public void Partial_Class_Method_Routes_Are_Not_Duplicated()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.RoutePrefix("/api")]
                public partial class Items
                {
                }

                public partial class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("items")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Equal(1, CountOccurrences(generated, "routes.MapGet(\"/api/items\", TestApp.Items.List);"));
    }

    [Fact]
    public void Overloaded_Route_Method_Reports_Diagnostic_And_Does_Not_Emit_Ambiguous_Method_Group()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items/{id:int}")]
                    public static string Get(int id) => "ok";

                    public static string Get(string id) => "ambiguous";
                }
            }
            """;

        var (diagnostics, sources) = RunGenerator(source);

        Assert.Contains(diagnostics, d => d.Id == "ME0001");
        Assert.NotEmpty(sources);
        Assert.DoesNotContain("TestApp.Items.Get", sources[0]);
    }

    [Fact]
    public void Keyword_Method_Name_Is_Escaped_In_Generated_Method_Group()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items/default")]
                    public static string @default() => "ok";
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.NotEmpty(sources);
        Assert.Empty(compilationDiagnostics);
        Assert.Contains("routes.MapGet(\"/items/default\", TestApp.Items.@default);", sources[0]);
    }

    [Fact]
    public void No_Endpoints_Generates_Nothing()
    {
        var source = """
            namespace TestApp
            {
                public class NotAnEndpoint { }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.Empty(sources);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
