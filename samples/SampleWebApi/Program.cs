using SampleWebApi;

var builder = WebApplication.CreateBuilder(args);

// 1. Register all discovered endpoints into DI
//    自动注册所有发现的端点到 DI 容器
builder.Services.AddApiEndpoints();

var app = builder.Build();

// 2. Map all endpoint routes
//    映射所有端点路由
app.MapApiEndpoints();

app.Run();
