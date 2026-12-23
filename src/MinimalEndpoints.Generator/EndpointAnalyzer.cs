using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MinimalEndpoints.Generator;

/// <summary>
/// 判断一个类型是不是端点、能映射哪些路由；认出来却映射不了的一律给出诊断。
/// </summary>
internal static class EndpointAnalyzer
{
    private const int MaxDelegateParameters = 16;

    /// <summary>
    /// 分析按约定发现的类型：继承基类、实现接口或带 [ApiEndpoint]。
    /// </summary>
    public static EndpointAnalysis AnalyzeConventionType(INamedTypeSymbol type, KnownSymbols symbols)
    {
        return IsEndpointType(type, symbols) ? AnalyzeEndpoint(type, symbols) : EndpointAnalysis.None;
    }

    /// <summary>
    /// 分析带动词特性的类型，不要求它符合端点约定。
    /// </summary>
    public static EndpointAnalysis AnalyzeEndpoint(INamedTypeSymbol type, KnownSymbols symbols)
    {
        if (IsSkipped(type, symbols))
        {
            return EndpointAnalysis.None;
        }

        // 特性有歧义或缺参数时读不出路由，这时已有编译错误，不能再把普通类当成端点。
        var routeMethods = GetRouteMethods(type, symbols);
        if (routeMethods.IsEmpty && !IsEndpointType(type, symbols))
        {
            return EndpointAnalysis.None;
        }

        if (GetUnsupportedTypeReason(type) is { } unsupportedReason)
        {
            return new EndpointAnalysis(null, ReportUnsupportedType(type, routeMethods, unsupportedReason));
        }

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var routes = CollectMethodRoutes(type, routeMethods, symbols, diagnostics);
        var register = FindRegister(type, symbols);

        // 有路由特性的类已经逐个方法给过诊断，这里只处理完全没有映射入口的端点。
        if (routeMethods.IsEmpty && register.IgnoredReason is { } ignoredReason)
        {
            diagnostics.Add(CreateIgnoredEndpoint(type, ignoredReason));
        }

        // 没有 Register 的端点也注册，用户可能自己从容器取出来用；只有静态路由方法的类不需要实例。
        var isRegisteredInContainer = !type.IsStatic && (register.IgnoredReason is null || routeMethods.IsEmpty);

        var endpoint = new EndpointInfo(
            TypeName: type.ToGlobalName(),
            Order: type.GetAttribute(symbols.EndpointAttribute).GetNamedArgument("Order", 0),
            IsRegisteredInContainer: isRegisteredInContainer,
            HasRegisterWebApplication: register.AcceptsWebApplication,
            HasRegisterEndpointRouteBuilder: register.AcceptsEndpointRouteBuilder,
            RegisterInterface: register.InterfaceName,
            MethodRoutes: new EquatableArray<MethodRoute>(routes));

        return new EndpointAnalysis(endpoint, diagnostics.ToImmutable());
    }

    /// <summary>
    /// public static 方法不可能是 MVC 的 Action，挂了 MVC 的动词特性就是引错了命名空间。
    /// </summary>
    public static EndpointAnalysis AnalyzeMvcMethod(IMethodSymbol method, string attributeName, KnownSymbols symbols)
    {
        if (GetUnsupportedMethodReason(method) is not null || IsSkipped(method.ContainingType, symbols))
        {
            return EndpointAnalysis.None;
        }

        var diagnostic = Diagnostic.Create(
            EndpointDiagnostics.MvcRouteAttribute,
            method.GetSourceLocation(),
            method.ContainingType.Name,
            method.Name,
            attributeName);

        return new EndpointAnalysis(null, ImmutableArray.Create(diagnostic));
    }

    private static bool IsSkipped(INamedTypeSymbol type, KnownSymbols symbols)
    {
        return type.GetAttribute(symbols.EndpointAttribute).GetNamedArgument("Skip", false);
    }

    private static bool IsEndpointType(INamedTypeSymbol type, KnownSymbols symbols)
    {
        return type.GetAttribute(symbols.EndpointAttribute) is not null ||
               type.InheritsFrom(symbols.BaseType) ||
               type.Implements(symbols.InterfaceType);
    }

    /// <summary>
    /// 返回该类型不能生成代码的原因；可以生成时返回 null。
    /// </summary>
    private static string? GetUnsupportedTypeReason(INamedTypeSymbol type)
    {
        if (type.TypeKind != TypeKind.Class)
        {
            return "only classes can be endpoints";
        }

        if (type.IsAbstract)
        {
            return "the class is abstract";
        }

        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.Arity > 0)
            {
                return "generic classes are not supported";
            }

            if (!current.IsVisibleInAssembly() || IsFileLocal(current))
            {
                return "the class is not accessible from generated code; make it public or internal";
            }
        }

        return null;
    }

    private static bool IsFileLocal(INamedTypeSymbol type)
    {
        // Roslyn 4.3 还没有 INamedTypeSymbol.IsFileLocal，只能看语法修饰符。
        return type.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<TypeDeclarationSyntax>()
            .Any(declaration => declaration.Modifiers.Any(modifier => modifier.ValueText == "file"));
    }

    private static ImmutableArray<Diagnostic> ReportUnsupportedType(
        INamedTypeSymbol type,
        ImmutableArray<RouteMethod> routeMethods,
        string reason)
    {
        if (!routeMethods.IsEmpty)
        {
            return routeMethods
                .Select(route => CreateIgnoredRouteMethod(route.Method, reason))
                .ToImmutableArray();
        }

        // 抽象基类和派生接口本来就不是端点，不需要提示。
        if (type.IsAbstract)
        {
            return ImmutableArray<Diagnostic>.Empty;
        }

        return ImmutableArray.Create(CreateIgnoredEndpoint(type, reason));
    }

    private static Diagnostic CreateIgnoredRouteMethod(IMethodSymbol method, string reason)
    {
        return Diagnostic.Create(
            EndpointDiagnostics.IgnoredRouteMethod,
            method.GetSourceLocation(),
            method.ContainingType.Name,
            method.Name,
            reason);
    }

    private static Diagnostic CreateIgnoredEndpoint(INamedTypeSymbol type, string reason)
    {
        return Diagnostic.Create(
            EndpointDiagnostics.IgnoredEndpoint, type.GetSourceLocation(), type.Name, reason);
    }

    /// <summary>
    /// 找出所有挂了 HTTP 动词特性的方法，不判断方法是否合法。
    /// </summary>
    private static ImmutableArray<RouteMethod> GetRouteMethods(INamedTypeSymbol type, KnownSymbols symbols)
    {
        var routeMethods = ImmutableArray.CreateBuilder<RouteMethod>();
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            // 特性参数写错时已有编译错误，不再重复提示。
            var verbs = symbols.Verbs
                .Select(verb => (verb.Verb, Attribute: method.GetAttribute(verb.Attribute)))
                .Where(match => match.Attribute is { ConstructorArguments.Length: > 0 })
                .Select(match => (match.Verb, match.Attribute!.ConstructorArguments[0].Value as string))
                .ToImmutableArray();

            if (!verbs.IsEmpty)
            {
                routeMethods.Add(new RouteMethod(method, verbs));
            }
        }

        return routeMethods.ToImmutable();
    }

    private static ImmutableArray<MethodRoute> CollectMethodRoutes(
        INamedTypeSymbol type,
        ImmutableArray<RouteMethod> routeMethods,
        KnownSymbols symbols,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        var prefix = GetRoutePrefix(type, symbols);
        var routes = ImmutableArray.CreateBuilder<MethodRoute>();
        foreach (var (method, verbs) in routeMethods)
        {
            if (GetUnsupportedMethodReason(method) is { } reason)
            {
                diagnostics.Add(CreateIgnoredRouteMethod(method, reason));
                continue;
            }

            if (GetHandlerCast(method) is not { } handlerCast)
            {
                diagnostics.Add(Diagnostic.Create(
                    EndpointDiagnostics.AmbiguousRouteMethod, method.GetSourceLocation(), type.Name, method.Name));
                continue;
            }

            foreach (var (verb, pattern) in verbs)
            {
                if (pattern is null)
                {
                    diagnostics.Add(CreateIgnoredRouteMethod(method, "the route pattern is null"));
                    continue;
                }

                routes.Add(new MethodRoute(verb, CombinePrefix(prefix, pattern), method.Name, handlerCast));
            }
        }

        return routes.ToImmutable();
    }

    private static string? GetRoutePrefix(INamedTypeSymbol type, KnownSymbols symbols)
    {
        return type.GetAttribute(symbols.RoutePrefixAttribute) is { ConstructorArguments.Length: > 0 } attribute
            ? attribute.ConstructorArguments[0].Value as string
            : null;
    }

    private static string? GetUnsupportedMethodReason(IMethodSymbol method)
    {
        if (!method.IsStatic)
        {
            return "the method must be static";
        }

        if (method.DeclaredAccessibility != Accessibility.Public)
        {
            return "the method must be public";
        }

        if (method.IsGenericMethod)
        {
            return "the method must not be generic";
        }

        return method.MethodKind == MethodKind.Ordinary ? null : "only ordinary methods are supported";
    }

    /// <summary>
    /// 返回方法组需要的转换；空字符串表示不需要，null 表示有重载且无法区分。
    /// </summary>
    private static string? GetHandlerCast(IMethodSymbol method)
    {
        var overloads = GetVisibleOverloads(method).ToArray();
        if (overloads.Any(other => !other.IsGenericMethod && other.ContainingType.IsSame(method.ContainingType)))
        {
            return null;
        }

        // 基类重载和泛型重载：C# 13 之前编译不过，也可能绑定到别的方法，用具体的委托类型固定下来。
        if (overloads.Length > 0)
        {
            return GetDelegateType(method) is { } delegateType ? $"({delegateType})" : null;
        }

        // 形如 Task<T> M(HttpContext) 的方法会优先绑定到 RequestDelegate 重载，返回值随之丢失。
        return ReturnsTaskWithResult(method) ? "(global::System.Delegate)" : string.Empty;
    }

    private static IEnumerable<IMethodSymbol> GetVisibleOverloads(IMethodSymbol method)
    {
        for (var current = method.ContainingType; current is not null; current = current.BaseType)
        {
            foreach (var other in current.GetMembers(method.Name).OfType<IMethodSymbol>())
            {
                if (other.IsStatic && !other.IsSame(method) && other.IsCallableFrom(method.ContainingAssembly))
                {
                    yield return other;
                }
            }
        }
    }

    /// <summary>
    /// 返回与方法签名完全一致的 Func / Action；签名无法用它们表达时返回 null。
    /// </summary>
    private static string? GetDelegateType(IMethodSymbol method)
    {
        var isExpressible =
            method.Parameters.Length <= MaxDelegateParameters &&
            !method.ReturnsByRef &&
            !method.ReturnsByRefReadonly &&
            method.Parameters.All(parameter =>
                parameter.RefKind == RefKind.None && parameter.Type is { IsRefLikeType: false, TypeKind: not TypeKind.Pointer });

        if (!isExpressible)
        {
            return null;
        }

        var typeArguments = method.Parameters.Select(parameter => parameter.Type.ToGlobalName()).ToList();
        if (!method.ReturnsVoid)
        {
            typeArguments.Add(method.ReturnType.ToGlobalName());
        }

        var name = method.ReturnsVoid ? "global::System.Action" : "global::System.Func";
        return typeArguments.Count == 0 ? name : $"{name}<{string.Join(", ", typeArguments)}>";
    }

    /// <summary>
    /// 返回类型是否为带结果的 Task（Task&lt;T&gt; 或其派生类型）。
    /// </summary>
    private static bool ReturnsTaskWithResult(IMethodSymbol method)
    {
        for (var type = method.ReturnType.BaseType; type is not null; type = type.BaseType)
        {
            if (type.Name == "Task" && type.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks")
            {
                return true;
            }
        }

        return false;
    }

    private static string CombinePrefix(string? prefix, string pattern)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            return pattern;
        }

        var trimmedPrefix = prefix!.TrimEnd('/');
        if (string.IsNullOrEmpty(pattern))
        {
            return trimmedPrefix.Length == 0 ? "/" : trimmedPrefix;
        }

        return pattern.StartsWith("/", StringComparison.Ordinal)
            ? trimmedPrefix + pattern
            : trimmedPrefix + "/" + pattern;
    }

    /// <summary>
    /// 查找端点的 Register 入口：先沿继承链找类自己的方法，再找显式实现或接口默认实现。
    /// </summary>
    private static RegisterMatch FindRegister(INamedTypeSymbol type, KnownSymbols symbols)
    {
        // ApiEndpointBase.Register 是空实现，不算用户提供的入口。
        for (var current = type; current is not null && !current.IsSame(symbols.DefaultBaseType); current = current.BaseType)
        {
            var methods = current.GetMembers("Register")
                .OfType<IMethodSymbol>()
                .Where(method => method.IsCallableFrom(type.ContainingAssembly));

            if (MatchRegister(methods, symbols) is { } match)
            {
                return RejectIfAlreadyMapped(match, type, current, symbols);
            }
        }

        var interfaceMethods = new[] { symbols.InterfaceType, symbols.DefaultInterfaceType }
            .OfType<INamedTypeSymbol>()
            .SelectMany(contract => type.AllInterfaces.Where(implemented => implemented.Matches(contract)))
            .SelectMany(implemented => implemented.GetMembers("Register").OfType<IMethodSymbol>());

        foreach (var method in interfaceMethods)
        {
            if (type.FindImplementationForInterfaceMember(method) is not { } implementation ||
                implementation.ContainingType.IsSame(symbols.DefaultBaseType) ||
                MatchRegister(new[] { method }, symbols) is not { } match)
            {
                continue;
            }

            var interfaceMatch = match with { InterfaceName = method.ContainingType.ToGlobalName() };
            return RejectIfAlreadyMapped(interfaceMatch, type, implementation.ContainingType, symbols);
        }

        return RegisterMatch.Ignored(
            "no accessible Register(IEndpointRouteBuilder) or Register(WebApplication) method was found");
    }

    private static RegisterMatch? MatchRegister(IEnumerable<IMethodSymbol> methods, KnownSymbols symbols)
    {
        var parameterTypes = methods
            .Where(method => !method.IsStatic && !method.IsGenericMethod && method.Parameters.Length == 1)
            .Select(method => method.Parameters[0].Type)
            .ToArray();

        var acceptsWebApplication = parameterTypes.Any(type => type.IsSame(symbols.WebApplication));
        var acceptsEndpointRouteBuilder = parameterTypes.Any(type => type.IsSame(symbols.EndpointRouteBuilder));
        if (!acceptsWebApplication && !acceptsEndpointRouteBuilder)
        {
            return null;
        }

        return new RegisterMatch(acceptsWebApplication, acceptsEndpointRouteBuilder, null, null);
    }

    /// <summary>
    /// 声明 Register 的基类如果自己就是会被映射的端点，再映射一次派生类会产生重复路由，请求时报 500。
    /// </summary>
    private static RegisterMatch RejectIfAlreadyMapped(
        RegisterMatch match,
        INamedTypeSymbol type,
        INamedTypeSymbol declaringType,
        KnownSymbols symbols)
    {
        var isMappedSeparately =
            !declaringType.IsSame(type) &&
            declaringType.ContainingAssembly.IsSame(type.ContainingAssembly) &&
            GetUnsupportedTypeReason(declaringType) is null &&
            !IsSkipped(declaringType, symbols) &&
            IsEndpointType(declaringType, symbols);

        if (!isMappedSeparately)
        {
            return match;
        }

        return RegisterMatch.Ignored(
            $"Register is inherited from '{declaringType.Name}', which is already mapped; override Register or make the base class abstract");
    }

    private readonly record struct RouteMethod(
        IMethodSymbol Method,
        ImmutableArray<(string Verb, string? Pattern)> Verbs);

    /// <param name="IgnoredReason">找不到可用入口的原因；找到时为 null。</param>
    private readonly record struct RegisterMatch(
        bool AcceptsWebApplication,
        bool AcceptsEndpointRouteBuilder,
        string? InterfaceName,
        string? IgnoredReason)
    {
        public static RegisterMatch Ignored(string reason)
        {
            return new RegisterMatch(false, false, null, reason);
        }
    }
}
