using System.Collections.Immutable;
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

    private const string ItemsEndpoint = """
        namespace TestApp
        {
            public class Items
            {
                [MinimalEndpoints.Abstractions.HttpGet("/items")]
                public static string List() => "ok";
            }
        }
        """;

    /// <summary>
    /// 测试进程自身的全部运行时程序集，包含 ASP.NET Core 共享框架。
    /// </summary>
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    /// <summary>
    /// 辅助方法：运行 Generator 并返回生成的源码
    /// </summary>
    private static (ImmutableArray<Diagnostic> Diagnostics, string[] GeneratedSources) RunGenerator(string source)
    {
        var (diagnostics, _, generatedSources) = RunGeneratorWithCompilation(source);
        return (diagnostics, generatedSources);
    }

    private static CSharpCompilation CreateCompilation(string source, string assemblyName = "TestAssembly")
    {
        return CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(source)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    /// <summary>
    /// 运行 Generator，并返回加入生成代码之后的编译错误
    /// </summary>
    private static (ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<Diagnostic> CompilationDiagnostics, string[] GeneratedSources) RunGeneratorWithCompilation(string source, string assemblyName = "TestAssembly")
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MinimalEndpointsGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(
            CreateCompilation(source, assemblyName), out var outputCompilation, out var diagnostics);

        var generatedSources = driver.GetRunResult().GeneratedTrees
            .Select(tree => tree.GetText().ToString())
            .ToArray();

        var compilationDiagnostics = outputCompilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return (diagnostics, compilationDiagnostics, generatedSources);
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
        Assert.Contains("AddSingleton<global::TestApp.MyEndpoint>", generated);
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
    public void Lifetime_Override_Is_Ignored_And_Registers_Singleton()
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
        Assert.Contains("services.AddSingleton<global::TestApp.ScopedEndpoint>();", generated);
        Assert.DoesNotContain("AddScoped", generated);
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
        Assert.Contains("routes.MapGet(\"/items\", global::TestApp.Items.List);", generated);
        Assert.DoesNotContain("AddSingleton<global::TestApp.Items>", generated);
        Assert.DoesNotContain("GetRequiredService<global::TestApp.Items>", generated);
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
        Assert.Contains("routes.MapGet(\"/api\", global::TestApp.Items.List);", generated);
        Assert.Contains("routes.MapGet(\"/api/items\", global::TestApp.Items.Get);", generated);
    }

    [Fact]
    public void Method_Attribute_And_Manual_Register_Coexist()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";

                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        Assert.NotEmpty(sources);
        var generated = sources[0];
        Assert.Contains("services.AddSingleton<global::TestApp.Items>();", generated);
        Assert.Contains("routes.MapGet(\"/items\", global::TestApp.Items.List);", generated);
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
        Assert.Contains("routes.MapGet(\"/items\", global::TestApp.Items.Get);", generated);
        Assert.Contains("routes.MapPost(\"/items\", global::TestApp.Items.Post);", generated);
        Assert.Contains("routes.MapPut(\"/items/{id}\", global::TestApp.Items.Put);", generated);
        Assert.Contains("routes.MapDelete(\"/items/{id}\", global::TestApp.Items.Delete);", generated);
        Assert.Contains("routes.MapPatch(\"/items/{id}\", global::TestApp.Items.Patch);", generated);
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
        Assert.Contains("routes.MapGet(\"/items\", global::TestApp.Items.List);", sources[0]);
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
        Assert.Contains("routes.MapGet(\"/valid\", global::TestApp.Items.Valid);", generated);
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
                    [MinimalEndpoints.Abstractions.HttpGet("/items/{name:regex(^\"\\d\"$)}")]
                    public static string Get(string name) => name;
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.NotEmpty(sources);
        Assert.Empty(compilationDiagnostics);
        Assert.Contains("""routes.MapGet("/items/{name:regex(^\"\\d\"$)}", global::TestApp.Items.Get);""", sources[0]);
    }

    [Fact]
    public void Disabled_RouteBuilder_Overload_Does_Not_Emit_Method_Routes_For_Routes()
    {
        var source = AbstractionsWithAssemblyAttribute(
            "[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(EmitEndpointRouteBuilderOverload = false)]") + """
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
        Assert.DoesNotContain("this global::Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes", generated);
        Assert.Contains("this global::Microsoft.AspNetCore.Builder.WebApplication app", generated);
        Assert.Contains("app.MapGet(\"/items\", global::TestApp.Items.List);", generated);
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
        Assert.Equal(1, CountOccurrences(generated, "routes.MapGet(\"/api/items\", global::TestApp.Items.List);"));
    }

    [Fact]
    public void Class_Discovered_In_Several_Ways_Is_Emitted_Once()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.ApiEndpoint]
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";

                    [MinimalEndpoints.Abstractions.HttpPost("/items")]
                    public static string Create() => "ok";

                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        var generated = Assert.Single(sources);
        Assert.Equal(1, CountOccurrences(generated, "services.AddSingleton<global::TestApp.Items>();"));
        Assert.Equal(1, CountOccurrences(generated, "routes.MapGet("));
        Assert.Equal(1, CountOccurrences(generated, "routes.MapPost("));
        Assert.Equal(1, CountOccurrences(generated, "endpoint.Register(routes);"));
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

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("ME0001", diagnostic.Id);
        Assert.True(diagnostic.Location.IsInSource);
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
        Assert.Contains("routes.MapGet(\"/items/default\", global::TestApp.Items.@default);", sources[0]);
    }

    [Theory]
    [InlineData("[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(DefaultLifetime = MinimalEndpoints.Abstractions.EndpointLifetime.Scoped)]", "")]
    [InlineData("", "[MinimalEndpoints.Abstractions.ApiEndpoint(Lifetime = MinimalEndpoints.Abstractions.EndpointLifetime.Scoped)]")]
    [InlineData("", "[MinimalEndpoints.Abstractions.ApiEndpoint(Lifetime = MinimalEndpoints.Abstractions.EndpointLifetime.Transient)]")]
    public void Endpoints_Are_Always_Registered_As_Singleton(string assemblyAttribute, string classAttribute)
    {
        var source = AbstractionsWithAssemblyAttribute(assemblyAttribute) + $$"""
            namespace TestApp
            {
                {{classAttribute}}
                public class Manual : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("services.AddSingleton<global::TestApp.Manual>();", generated);
        Assert.DoesNotContain("AddScoped", generated);
        Assert.DoesNotContain("AddTransient", generated);
    }

    [Fact]
    public void Register_Inherited_From_Abstract_Base_Is_Mapped()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public abstract class CrudBase : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public class Users : CrudBase { }

                public class GenericBase<T> : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public class Orders : GenericBase<int> { }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("services.AddSingleton<global::TestApp.Users>();", generated);
        Assert.Contains("services.AddSingleton<global::TestApp.Orders>();", generated);
        Assert.Equal(2, CountOccurrences(generated, "endpoint.Register(routes);"));
        Assert.DoesNotContain("CrudBase", generated);
    }

    [Fact]
    public void Register_Inherited_From_Mapped_Endpoint_Is_Not_Mapped_Twice()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Parent : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public class Child : Parent { }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Equal(1, CountOccurrences(generated, "endpoint.Register(routes);"));
        Assert.Contains("services.AddSingleton<global::TestApp.Child>();", generated);
        Assert.DoesNotContain("GetRequiredService<global::TestApp.Child>", generated);
        AssertIgnored(diagnostics, "ME0003", "'Child'", "already mapped");
    }

    [Fact]
    public void Interface_Only_Register_Is_Called_Through_The_Interface()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Explicit : MinimalEndpoints.Abstractions.IApiEndpoint
                {
                    void MinimalEndpoints.Abstractions.IApiEndpoint.Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public interface IDefaulted : MinimalEndpoints.Abstractions.IApiEndpoint
                {
                    void MinimalEndpoints.Abstractions.IApiEndpoint.Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public class Defaulted : IDefaulted { }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(diagnostics);
        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("services.AddSingleton<global::TestApp.Explicit>();", generated);
        Assert.Contains("services.AddSingleton<global::TestApp.Defaulted>();", generated);
        Assert.Equal(2, CountOccurrences(
            generated, "((global::MinimalEndpoints.Abstractions.IApiEndpoint)endpoint).Register(routes);"));
    }

    [Fact]
    public void Application_Overload_Selects_The_RouteBuilder_Register()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Manual : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        Assert.Contains(
            "endpoint.Register((global::Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app);", Assert.Single(sources));
    }

    [Fact]
    public void Record_Endpoints_Are_Discovered()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public record Manual : MinimalEndpoints.Abstractions.IApiEndpoint
                {
                    public void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public sealed record class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("services.AddSingleton<global::TestApp.Manual>();", generated);
        Assert.Contains("routes.MapGet(\"/items\", global::TestApp.Items.List);", generated);
    }

    [Fact]
    public void Multiple_Verbs_On_One_Method_Emit_One_Route_Each()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpPut("/items")]
                    [MinimalEndpoints.Abstractions.HttpPatch("/items/partial")]
                    public static string Upsert() => "ok";
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(diagnostics);
        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("routes.MapPut(\"/items\", global::TestApp.Items.Upsert);", generated);
        Assert.Contains("routes.MapPatch(\"/items/partial\", global::TestApp.Items.Upsert);", generated);
    }

    [Fact]
    public void Task_With_Result_Handler_Does_Not_Bind_To_RequestDelegate()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/result")]
                    public static System.Threading.Tasks.Task<string> WithResult(Microsoft.AspNetCore.Http.HttpContext context)
                        => System.Threading.Tasks.Task.FromResult("ok");

                    [MinimalEndpoints.Abstractions.HttpGet("/plain")]
                    public static System.Threading.Tasks.Task Plain(Microsoft.AspNetCore.Http.HttpContext context)
                        => System.Threading.Tasks.Task.CompletedTask;
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("routes.MapGet(\"/result\", (global::System.Delegate)global::TestApp.Items.WithResult);", generated);
        Assert.Contains("routes.MapGet(\"/plain\", global::TestApp.Items.Plain);", generated);
    }

    [Theory]
    [InlineData("TestAssembly", "TestAssembly")]
    [InlineData("my-app", "my_app")]
    [InlineData("3DViewer", "_3DViewer")]
    [InlineData("Contoso.My App.2024", "Contoso.My_App._2024")]
    [InlineData("Contoso.event", "Contoso.@event")]
    public void Default_Namespace_Is_A_Valid_Form_Of_The_Assembly_Name(string assemblyName, string expectedNamespace)
    {
        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(CommonAbstractions + ItemsEndpoint, assemblyName);

        Assert.Empty(compilationDiagnostics);
        Assert.Contains($"namespace {expectedNamespace}\n", Assert.Single(sources).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Empty_Generated_Namespace_Falls_Back_To_The_Assembly_Name()
    {
        var source = AbstractionsWithAssemblyAttribute(
            "[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(GeneratedNamespace = \"\")]") + ItemsEndpoint;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        Assert.Contains("namespace TestAssembly", Assert.Single(sources));
    }

    [Theory]
    [InlineData("public class Items { [ROUTE] public string M() => \"\"; }", "must be static")]
    [InlineData("public class Items { [ROUTE] internal static string M() => \"\"; }", "must be public")]
    [InlineData("public class Items { [ROUTE] public static string M<T>() => \"\"; }", "must not be generic")]
    [InlineData("public class Items { [MinimalEndpoints.Abstractions.HttpGet(null!)] public static string M() => \"\"; }", "pattern is null")]
    [InlineData("public abstract class Items { [ROUTE] public static string M() => \"\"; }", "class is abstract")]
    [InlineData("public class Items<T> { [ROUTE] public static string M() => \"\"; }", "generic classes")]
    [InlineData("public struct Items { [ROUTE] public static string M() => \"\"; }", "only classes")]
    [InlineData("public class Outer { private class Items { [ROUTE] public static string M() => \"\"; } }", "not accessible")]
    public void Ignored_Route_Method_Reports_ME0002(string declaration, string reason)
    {
        var source = CommonAbstractions + "namespace TestApp { " +
                     declaration.Replace("ROUTE", "MinimalEndpoints.Abstractions.HttpGet(\"/x\")") + " }";

        var (diagnostics, compilationDiagnostics, _) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        AssertIgnored(diagnostics, "ME0002", "'Items.M'", reason);
    }

    [Theory]
    [InlineData("public class Broken : MinimalEndpoints.Abstractions.ApiEndpointBase { }", "no accessible Register")]
    [InlineData("[MinimalEndpoints.Abstractions.ApiEndpoint] public class Broken { void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { } }", "no accessible Register")]
    [InlineData("public class Broken<T> : MinimalEndpoints.Abstractions.IApiEndpoint { public void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { } }", "generic classes")]
    [InlineData("public struct Broken : MinimalEndpoints.Abstractions.IApiEndpoint { public void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { } }", "only classes")]
    [InlineData("public class Outer { private class Broken : MinimalEndpoints.Abstractions.IApiEndpoint { public void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { } } }", "not accessible")]
    [InlineData("public partial class Broken : MinimalEndpoints.Abstractions.ApiEndpointBase { } public partial class Broken : MinimalEndpoints.Abstractions.IApiEndpoint { }", "no accessible Register")]
    public void Endpoint_Without_Routes_Reports_ME0003_Once(string declaration, string reason)
    {
        var source = CommonAbstractions + "namespace TestApp { " + declaration + " }";

        var (diagnostics, compilationDiagnostics, _) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        AssertIgnored(diagnostics, "ME0003", "'Broken'", reason);
    }

    [Fact]
    public void Abstract_And_Skipped_Types_Do_Not_Report_Diagnostics()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public abstract class EmptyBase : MinimalEndpoints.Abstractions.ApiEndpointBase { }

                public interface IDerived : MinimalEndpoints.Abstractions.IApiEndpoint { }

                [MinimalEndpoints.Abstractions.ApiEndpoint(Skip = true)]
                public class Skipped : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/x")]
                    public string Instance() => "";
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, _) = RunGeneratorWithCompilation(source);

        Assert.Empty(diagnostics);
        Assert.Empty(compilationDiagnostics);
    }

    [Fact]
    public void Endpoints_Are_Ordered_By_Order_Then_By_Type_Name()
    {
        // 只生成一个重载，否则顺序错了也能在第二个映射方法里找到后面的内容。
        var source = AbstractionsWithAssemblyAttribute(
            "[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(EmitWebApplicationOverload = false)]") + """
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.ApiEndpoint(Order = 1)]
                public class A : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public class C : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }

                public class B
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/z")]
                    public static string Z() => "z";

                    [MinimalEndpoints.Abstractions.HttpGet("/y")]
                    public static string Y() => "y";
                }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        AssertInOrder(
            Assert.Single(sources),
            "routes.MapGet(\"/z\", global::TestApp.B.Z);",
            "routes.MapGet(\"/y\", global::TestApp.B.Y);",
            "GetRequiredService<global::TestApp.C>",
            "GetRequiredService<global::TestApp.A>");
    }

    [Fact]
    public void Naming_Options_Are_Applied()
    {
        var source = AbstractionsWithAssemblyAttribute(
            "[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(GeneratedNamespace = \"Custom.Space\", GeneratedClassName = \"Wiring\", AddMethodName = \"AddIt\", MapMethodName = \"MapIt\")]") +
            ItemsEndpoint;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("namespace Custom.Space", generated);
        Assert.Contains("public static class Wiring", generated);
        Assert.Contains("public static void AddIt(", generated);
        Assert.Equal(2, CountOccurrences(generated, "public static void MapIt("));
    }

    [Fact]
    public void Disabled_WebApplication_Overload_Is_Not_Emitted()
    {
        var source = AbstractionsWithAssemblyAttribute(
            "[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions(EmitWebApplicationOverload = false)]") +
            ItemsEndpoint;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("this global::Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes", generated);
        Assert.DoesNotContain("this global::Microsoft.AspNetCore.Builder.WebApplication app", generated);
    }

    [Theory]
    [InlineData("BaseType = typeof(TestApp.Custom)", "public abstract class Custom { public abstract void Register(ROUTES routes); }", "Custom")]
    [InlineData("InterfaceType = typeof(TestApp.ICustom)", "public interface ICustom { void Register(ROUTES routes); }", "ICustom")]
    [InlineData("BaseType = typeof(TestApp.Custom<>)", "public abstract class Custom<T> { public abstract void Register(ROUTES routes); }", "Custom<int>")]
    [InlineData("InterfaceType = typeof(TestApp.ICustom<>)", "public interface ICustom<T> { void Register(ROUTES routes); }", "ICustom<int>")]
    public void Custom_Discovery_Types_Are_Applied(string option, string contract, string baseList)
    {
        const string routes = "Microsoft.AspNetCore.Routing.IEndpointRouteBuilder";
        var modifier = option.StartsWith("BaseType", StringComparison.Ordinal) ? "override " : "";
        var source = AbstractionsWithAssemblyAttribute(
            $"[assembly: MinimalEndpoints.Abstractions.ApiEndpointsOptions({option})]") + $$"""
            namespace TestApp
            {
                {{contract.Replace("ROUTES", routes)}}

                public class Found : {{baseList}}
                {
                    public {{modifier}}void Register({{routes}} routes) { }
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(diagnostics);
        Assert.Empty(compilationDiagnostics);
        Assert.Contains("GetRequiredService<global::TestApp.Found>", Assert.Single(sources));
    }

    [Fact]
    public void Marked_Class_With_WebApplication_Register_Is_Mapped_In_Both_Overloads()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.ApiEndpoint]
                public class Marked
                {
                    public void Register(Microsoft.AspNetCore.Builder.WebApplication app) { }
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(diagnostics);
        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        AssertInOrder(
            generated,
            "services.AddSingleton<global::TestApp.Marked>();",
            "if (routes is global::Microsoft.AspNetCore.Builder.WebApplication app)",
            "endpoint.Register(app);",
            "Endpoint 'TestApp.Marked' requires WebApplication",
            "this global::Microsoft.AspNetCore.Builder.WebApplication app",
            "endpoint.Register(app);");
    }

    [Theory]
    [InlineData("/", "", "/")]
    [InlineData("/", "items", "/items")]
    [InlineData("/api/", "/items", "/api/items")]
    [InlineData("api", "items", "api/items")]
    [InlineData("", "items", "items")]
    public void RoutePrefix_Edge_Cases_Are_Combined(string prefix, string pattern, string expected)
    {
        var source = CommonAbstractions + $$"""
            namespace TestApp
            {
                [MinimalEndpoints.Abstractions.RoutePrefix("{{prefix}}")]
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("{{pattern}}")]
                    public static string List() => "ok";
                }
            }
            """;

        var (_, sources) = RunGenerator(source);

        Assert.Contains($"routes.MapGet(\"{expected}\", global::TestApp.Items.List);", Assert.Single(sources));
    }

    [Fact]
    public void Endpoint_Without_Register_Is_Still_Registered_In_The_Container()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Resolved : MinimalEndpoints.Abstractions.ApiEndpointBase { }
            }
            """;

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("services.AddSingleton<global::TestApp.Resolved>();", generated);
        Assert.DoesNotContain("GetRequiredService", generated);
    }

    [Theory]
    [InlineData("Todo", "namespace Todo { public class Todo { [ROUTE] public static string List() => \"\"; } }")]
    [InlineData("Contoso.Shop", "namespace Shop { public class Items { [ROUTE] public static string List() => \"\"; } }")]
    [InlineData("App", "namespace app { public class Items { [ROUTE] public static string List() => \"\"; } }")]
    [InlineData("Host", "namespace Host { public class WebApplication { } public class Items { [ROUTE] public static string List() => \"\"; } }")]
    public void Generated_Type_Names_Do_Not_Collide_With_User_Names(string assemblyName, string declaration)
    {
        var source = CommonAbstractions +
                     declaration.Replace("ROUTE", "MinimalEndpoints.Abstractions.HttpGet(\"/x\")");

        var (_, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source, assemblyName);

        Assert.Empty(compilationDiagnostics);
        Assert.Single(sources);
    }

    [Theory]
    [InlineData("internal static string Get(string id) => id;")]
    [InlineData("internal static System.Threading.Tasks.Task Get(Microsoft.AspNetCore.Http.HttpContext context) => null!;")]
    public void Internal_Overload_In_The_Same_Class_Is_Ambiguous(string overload)
    {
        var source = CommonAbstractions + $$"""
            namespace TestApp
            {
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items/{id}")]
                    public static string Get(int id) => "ok";

                    {{overload}}
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        Assert.Equal("ME0001", Assert.Single(diagnostics).Id);
        Assert.DoesNotContain("TestApp.Items.Get", Assert.Single(sources));
    }

    [Fact]
    public void Inherited_And_Generic_Overloads_Are_Disambiguated()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public abstract class ItemsBase
                {
                    public static System.Threading.Tasks.Task Get(Microsoft.AspNetCore.Http.HttpContext context) => null!;
                }

                public class Items : ItemsBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items/{id}")]
                    public static string Get(int id = 7) => "ok";

                    [MinimalEndpoints.Abstractions.HttpDelete("/items")]
                    public static void Clear() { }

                    public static void Clear<T>() { }
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.Empty(diagnostics);
        Assert.Empty(compilationDiagnostics);
        var generated = Assert.Single(sources);
        Assert.Contains("(global::System.Func<int, string>)global::TestApp.Items.Get);", generated);
        Assert.Contains("(global::System.Action)global::TestApp.Items.Clear);", generated);
    }

    [Fact]
    public void Mvc_Route_Attribute_On_A_Static_Method_Reports_ME0004()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                public class Items
                {
                    [Microsoft.AspNetCore.Mvc.HttpGet("/items")]
                    public static string List() => "ok";
                }

                public class LegacyController : Microsoft.AspNetCore.Mvc.ControllerBase
                {
                    [Microsoft.AspNetCore.Mvc.HttpGet("/legacy")]
                    public string List() => "ok";
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, _) = RunGeneratorWithCompilation(source);

        Assert.Empty(compilationDiagnostics);
        AssertIgnored(diagnostics, "ME0004", "'Items.List'", "Microsoft.AspNetCore.Mvc.HttpGetAttribute");
    }

    [Theory]
    [InlineData("using Microsoft.AspNetCore.Mvc; using MinimalEndpoints.Abstractions;", "[HttpGet(\"/x\")]")]
    [InlineData("", "[MinimalEndpoints.Abstractions.HttpGet]")]
    public void Unresolved_Route_Attribute_Does_Not_Turn_A_Class_Into_An_Endpoint(string usings, string attribute)
    {
        var source = usings + CommonAbstractions + $$"""
            namespace TestApp
            {
                public class Plain
                {
                    {{attribute}}
                    public string List() => "ok";
                }
            }
            """;

        var (diagnostics, compilationDiagnostics, sources) = RunGeneratorWithCompilation(source);

        Assert.NotEmpty(compilationDiagnostics);
        Assert.Empty(diagnostics);
        Assert.Empty(sources);
    }

    [Theory]
    [InlineData("99.1.2.0", true)]
    [InlineData(null, false)]
    public void Different_Abstractions_Version_Reports_ME0005(string? abstractionsVersion, bool isReported)
    {
        var version = abstractionsVersion ?? typeof(MinimalEndpointsGenerator).Assembly.GetName().Version!.ToString();
        var abstractions = CreateCompilation(
            AbstractionsWithAssemblyAttribute($"[assembly: System.Reflection.AssemblyVersion(\"{version}\")]"),
            "MinimalEndpoints.Abstractions");
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [CSharpSyntaxTree.ParseText(ItemsEndpoint)],
            [.. References, abstractions.ToMetadataReference()],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        CSharpGeneratorDriver.Create(new MinimalEndpointsGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);

        Assert.Equal(isReported, diagnostics.Any(diagnostic => diagnostic.Id == "ME0005"));
        Assert.Equal(isReported ? 1 : 0, diagnostics.Length);
    }

    [Fact]
    public void Only_Method_Routes_Require_Runtime_Reflection()
    {
        var manual = CommonAbstractions + """
            namespace TestApp
            {
                public class Manual : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    public override void Register(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes) { }
                }
            }
            """;

        var (_, manualSources) = RunGenerator(manual);
        var (_, routeSources) = RunGenerator(CommonAbstractions + ItemsEndpoint);

        Assert.DoesNotContain("RequiresDynamicCode", Assert.Single(manualSources));
        Assert.Equal(2, CountOccurrences(Assert.Single(routeSources), "RequiresDynamicCode("));
        Assert.Equal(2, CountOccurrences(routeSources[0], "RequiresUnreferencedCode("));
    }

    [Fact]
    public void Generated_Code_Has_No_Warnings_For_Documented_Or_Obsolete_Projects()
    {
        var source = CommonAbstractions + """
            namespace TestApp
            {
                [System.Obsolete("old")]
                public class Items
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose))],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver.Create(
            [new MinimalEndpointsGenerator().AsSourceGenerator()],
            parseOptions: new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose));
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);

        var generatedTree = outputCompilation.SyntaxTrees.Last();
        Assert.Empty(outputCompilation.GetDiagnostics().Where(
            diagnostic => diagnostic.Location.SourceTree == generatedTree && diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    [Fact]
    public void Unrelated_Edits_Do_Not_Regenerate_Code()
    {
        var endpoints = CommonAbstractions + """
            namespace TestApp
            {
                public class Items : MinimalEndpoints.Abstractions.ApiEndpointBase
                {
                    [MinimalEndpoints.Abstractions.HttpGet("/items")]
                    public static string List() => "ok";
                }
            }
            """;
        var endpointTree = CSharpSyntaxTree.ParseText(endpoints);
        var otherTree = CSharpSyntaxTree.ParseText("class Other { void M() { } }");
        var compilation = CreateCompilation("").AddSyntaxTrees(endpointTree, otherTree);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MinimalEndpointsGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);

        var edited = compilation
            .ReplaceSyntaxTree(otherTree, CSharpSyntaxTree.ParseText("class Other { void M() { M(); } }"))
            .ReplaceSyntaxTree(endpointTree, CSharpSyntaxTree.ParseText("// 只移动位置\n" + endpoints));
        driver = driver.RunGenerators(edited);

        var reasons = driver.GetRunResult().Results.Single().TrackedOutputSteps
            .SelectMany(step => step.Value)
            .SelectMany(step => step.Outputs)
            .Select(output => output.Reason);
        Assert.All(reasons, reason => Assert.Equal(IncrementalStepRunReason.Cached, reason));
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

    /// <summary>
    /// 程序集特性必须写在 using 之后、命名空间之前，否则测试源码本身编译不过。
    /// </summary>
    private static string AbstractionsWithAssemblyAttribute(string attribute)
    {
        const string firstNamespace = "namespace MinimalEndpoints.Abstractions";
        return CommonAbstractions.Replace(firstNamespace, attribute + "\n" + firstNamespace);
    }

    private static void AssertIgnored(ImmutableArray<Diagnostic> diagnostics, string id, string name, string reason)
    {
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.Contains(name, diagnostic.GetMessage());
        Assert.Contains(reason, diagnostic.GetMessage());
    }

    private static void AssertInOrder(string text, params string[] values)
    {
        var index = 0;
        foreach (var value in values)
        {
            var found = text.IndexOf(value, index, StringComparison.Ordinal);
            Assert.True(found >= 0, $"未按顺序找到：{value}\n{text}");
            index = found + value.Length;
        }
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
