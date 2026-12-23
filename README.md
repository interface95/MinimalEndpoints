# MinimalEndpoints

A compile-time source generator for ASP.NET Core that auto-registers Minimal API endpoints — no assembly scanning, no boilerplate.

一个编译时 Source Generator，为 ASP.NET Core 自动注册 Minimal API 端点 —— 无需扫描程序集、无样板代码。

---

## ✨ Features / 功能特性

| Feature | Description |
|---------|-------------|
| **Convention-based discovery** | Any class inheriting `ApiEndpointBase` or implementing `IApiEndpoint` is auto-registered |
| **Attribute-based control** | Use `[ApiEndpoint]` to set ordering or skip endpoints |
| **Assembly-level options** | Customize generated class/namespace/method names via `[ApiEndpointsOptions]` |
| **Compile-time discovery** | Endpoints are found and wired up by a Roslyn incremental source generator, without scanning assemblies at runtime |
| **Multiple overloads** | Generated `MapApiEndpoints` supports both `WebApplication` and `IEndpointRouteBuilder` |
| **Build-time diagnostics** | Endpoints or handlers that would be silently ignored are reported as warnings |
| **Method-level attributes** | `[HttpGet/Post/Put/Delete/Patch]` + optional `[RoutePrefix]` on static methods — no `Register` override needed |

| 功能 | 说明 |
|------|------|
| **约定式发现** | 继承 `ApiEndpointBase` 或实现 `IApiEndpoint` 的类自动注册 |
| **特性配置** | 使用 `[ApiEndpoint]` 设置排序、跳过 |
| **程序集级选项** | 通过 `[ApiEndpointsOptions]` 自定义生成的类名/命名空间/方法名 |
| **编译期发现** | 由 Roslyn 增量 Source Generator 发现并接线，运行时不扫描程序集 |
| **多重载** | 生成的 `MapApiEndpoints` 同时支持 `WebApplication` 和 `IEndpointRouteBuilder` |
| **编译期诊断** | 会被静默忽略的端点或方法以警告形式提示 |
| **方法级特性** | 静态方法上使用 `[HttpGet/Post/Put/Delete/Patch]`，可选 `[RoutePrefix]`，无需重写 `Register` |

---

## 📦 Installation / 安装

```bash
dotnet add package MinimalEndpoints.Abstractions
dotnet add package MinimalEndpoints.Generator
```

Or add to your `.csproj` / 或直接编辑 `.csproj`：

```xml
<ItemGroup>
  <PackageReference Include="MinimalEndpoints.Abstractions" Version="*" />
  <PackageReference Include="MinimalEndpoints.Generator" Version="*"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
</ItemGroup>
```

---

## 🚀 Quick Start / 快速上手

### 1. Create an endpoint / 创建端点

```csharp
using MinimalEndpoints.Abstractions;
using Microsoft.AspNetCore.Routing;

public class HelloEndpoint : ApiEndpointBase
{
    public override void Register(IEndpointRouteBuilder routes)
    {
        routes.MapGet("/hello", () => new { Message = "Hello!" });
        routes.MapGet("/hello/{name}", (string name) => new { Message = $"Hello, {name}!" });
    }
}
```

### 2. Wire up in `Program.cs` / 在 `Program.cs` 中接线

```csharp
using MyApp;   // Generated namespace: your assembly name / 生成代码的命名空间，默认为程序集名

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiEndpoints();   // DI registration (auto-generated)

var app = builder.Build();

app.MapApiEndpoints();                // Route mapping (auto-generated)

app.Run();
```

Characters that are not valid in a namespace become `_`, so assembly `my-app` generates namespace `my_app`.

程序集名中不能用于命名空间的字符会替换为 `_`，例如 `my-app` 对应 `my_app`。

That's it! All endpoints are discovered and registered at compile time.

就这样！所有端点在编译时自动发现并注册。

### Method-attribute routing / 方法级特性路由

For simple endpoints, place HTTP method attributes on `public static` methods. ASP.NET Core still owns parameter binding (`[FromBody]`, `[AsParameters]`, DI services, `CancellationToken`, etc.).

简单端点可以直接在 `public static` 方法上标注 HTTP 动词特性；参数绑定仍交给 ASP.NET Core 处理。

```csharp
using Microsoft.AspNetCore.Http;
using MinimalEndpoints.Abstractions;

[RoutePrefix("/api/items")]
public class ItemEndpoints
{
    [HttpGet("")]
    public static IResult List() => Results.Ok();

    [HttpGet("{id:int}")]
    public static IResult Get(int id) => Results.Ok(new { id });

    [HttpPost("")]
    public static IResult Create([Microsoft.AspNetCore.Mvc.FromBody] ItemDto dto) => Results.Created("/api/items/1", dto);
}

public record ItemDto(string Name);
```

**MVC attributes / 与 MVC 特性重名** — `Microsoft.AspNetCore.Mvc` has attributes with the same names. If a file imports both namespaces, `[HttpGet]` is ambiguous (`CS0104`); this also affects controllers when `MinimalEndpoints.Abstractions` is a global using. Pick one with an alias:

`Microsoft.AspNetCore.Mvc` 有同名特性。同一个文件引用两个命名空间时 `[HttpGet]` 会有歧义（`CS0104`）；把 `MinimalEndpoints.Abstractions` 设为全局 using 时，控制器也会受影响。用别名指定其中一个：

```csharp
using HttpGetAttribute = Microsoft.AspNetCore.Mvc.HttpGetAttribute;
```

**Native AOT and trimming / Native AOT 与裁剪** — method-level routes are bound with runtime reflection, because ASP.NET Core's Request Delegate Generator cannot see generated code. They are not supported with Native AOT: a single unsupported signature can make every request fail. Map those routes in `Register` instead; the build reports `IL2026`/`IL3050` when it applies.

方法级路由在运行时通过反射绑定，因为官方的 Request Delegate Generator 看不到生成的代码。Native AOT 下不支持这种写法，一个不支持的签名就可能让所有请求失败。请改在 `Register` 里映射；启用 AOT 时，编译会给出 `IL2026`/`IL3050` 警告。

---

## 📖 Configuration / 配置

### Per-endpoint / 端点级配置

```csharp
[ApiEndpoint(
    Order = 10,                          // Registration order / 注册顺序
    Skip = false                         // Skip auto-registration / 跳过自动注册
)]
public class MyEndpoint : ApiEndpointBase { ... }
```

Endpoint classes are created once at startup and registered as singletons. Take scoped services such as a `DbContext` as route handler parameters, not constructor parameters. `Lifetime` and `DefaultLifetime` are obsolete and have no effect.

端点类只在启动时创建一次，一律注册为单例。`DbContext` 等 Scoped 服务请写成路由处理方法的参数，不要用构造函数注入。`Lifetime` 和 `DefaultLifetime` 已弃用，不再生效。

```csharp
routes.MapGet("/users", (AppDbContext db) => db.Users.ToListAsync());
```

### Assembly-level / 程序集级配置

```csharp
using MinimalEndpoints.Abstractions;

[assembly: ApiEndpointsOptions(
    GeneratedNamespace = "MyApp",                 // Output namespace / 输出命名空间
    GeneratedClassName = "EndpointExtensions",    // Output class name / 输出类名
    AddMethodName = "AddEndpoints",               // DI method name / DI 方法名
    MapMethodName = "MapEndpoints",               // Route method name / 路由方法名
    EmitWebApplicationOverload = true,            // Generate WebApplication overload
    EmitEndpointRouteBuilderOverload = true       // Generate IEndpointRouteBuilder overload
)]
```

### Endpoint discovery / 端点发现机制

| Method | Description |
|--------|-------------|
| Inherit `ApiEndpointBase` | Default convention / 默认约定 |
| Implement `IApiEndpoint` | Interface convention / 接口约定 |
| `[ApiEndpoint]` attribute | Explicit marking / 显式标记 |
| Custom `BaseType`/`InterfaceType` | Via `[ApiEndpointsOptions]` / 通过程序集选项自定义 |

`Register` may be declared on the endpoint itself, inherited from an abstract base class, or implemented explicitly on the interface.

`Register` 可以写在端点类上、继承自抽象基类，或显式实现接口。

`BaseType` and `InterfaceType` replace the defaults rather than adding to them. Open generic types such as `typeof(EndpointBase<>)` are supported.

`BaseType` 和 `InterfaceType` 会替换默认约定，而不是追加；支持 `typeof(EndpointBase<>)` 这样的开放泛型。

### Multiple projects / 多个项目

Each project that references the generator gets its own `AddApiEndpoints`/`MapApiEndpoints`. Give class libraries distinct names and call them from the host, otherwise the calls are ambiguous (`CS0121`).

每个引用生成器的项目都会生成自己的 `AddApiEndpoints`/`MapApiEndpoints`。请给类库设置不同的方法名，并在宿主里分别调用，否则会有歧义（`CS0121`）。

```csharp
[assembly: ApiEndpointsOptions(AddMethodName = "AddOrderEndpoints", MapMethodName = "MapOrderEndpoints")]
```

### Diagnostics / 诊断

| ID | Meaning |
|----|---------|
| `ME0001` | The route method is overloaded and is not mapped / 路由方法有重载，未映射 |
| `ME0002` | A method with an HTTP attribute is ignored (not `public static`, generic, unsupported class...) / 带 HTTP 特性的方法被忽略 |
| `ME0003` | An endpoint class maps no routes (no usable `Register`, generic or inaccessible class...) / 端点类没有映射任何路由 |
| `ME0004` | A static method uses the MVC attribute of the same name and is not mapped / 静态方法误用了 MVC 的同名特性，未映射 |
| `ME0005` | The two packages have different versions / 两个包的版本不一致 |

---

## 📂 Project Structure / 项目结构

```
MinimalEndpoints/
├── src/
│   ├── MinimalEndpoints.Abstractions/   # Runtime types (net8.0)
│   └── MinimalEndpoints.Generator/      # Source Generator (netstandard2.0)
├── tests/
│   └── MinimalEndpoints.Tests/          # Generator unit tests
├── samples/
│   └── SampleWebApi/                    # Usage example
├── eng/verify-packages.sh              # Package smoke test
└── .github/workflows/ci.yml            # CI/CD pipeline
```

---

## 🔧 Packages / 包说明

| Package | Target | Description |
|---------|--------|-------------|
| `MinimalEndpoints.Abstractions` | `net8.0` | Runtime interfaces, attributes, base classes / 运行时接口、特性、基类 |
| `MinimalEndpoints.Generator` | `netstandard2.0` | Roslyn incremental source generator / Roslyn 增量源代码生成器 |

---

## 🏗️ CI/CD

- **Build & Test** — triggered on every push and PR to `main`; also packs both packages and runs the sample against them
- **Publish to NuGet** — triggered when a version tag `vMAJOR.MINOR.PATCH` on `main` is pushed (only if the checks pass)

```bash
git tag v1.0.0 && git push origin v1.0.0
```

---

## 📄 License

MIT
