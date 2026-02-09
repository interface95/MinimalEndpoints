using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MinimalEndpoints.Generator;
using Xunit;

namespace MinimalEndpoints.Tests;

public class GeneratorTests
{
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

        // 添加 ASP.NET Core 路由相关引用
        var aspNetAssembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "Microsoft.AspNetCore.Routing.Abstractions");
        if (aspNetAssembly != null)
            references.Add(MetadataReference.CreateFromFile(aspNetAssembly.Location));

        // 尝试加载 Microsoft.AspNetCore.Routing.Abstractions
        try
        {
            var aspNetRoutingPath = Path.Combine(
                Path.GetDirectoryName(typeof(object).Assembly.Location)!,
                "..", "Microsoft.AspNetCore.App.Ref", "ref", "net8.0",
                "Microsoft.AspNetCore.Routing.Abstractions.dll");
            if (File.Exists(aspNetRoutingPath))
                references.Add(MetadataReference.CreateFromFile(aspNetRoutingPath));
        }
        catch { /* optional */ }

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
}
