# HttpClient 端口耗尽问题演示

这个项目演示了 C# HttpClient 的端口耗尽（Socket Exhaustion）问题，以及如何正确使用 HttpClient。

## 问题描述

当你在每次 HTTP 请求时都创建新的 `HttpClient` 实例并使用 `using` 语句时，即使 HttpClient 被 dispose，底层的 Socket 连接仍会处于 TIME_WAIT 状态（通常持续 240 秒）。如果请求频繁，会很快耗尽可用端口（Windows 默认约 16,000 个动态端口），导致 `SocketException`。

**这个问题在 .NET Framework、.NET Core、.NET 5-9，甚至最新的 .NET 10 中都存在！**

## 项目结构

```
http-client-test/
├── SimpleHttpServer/          # 简单的 HTTP 服务器
├── BadClientExample/          # ❌ 错误示例：演示端口耗尽问题
└── GoodClientExample/         # ✅ 正确示例：使用静态 HttpClient
```

## 运行步骤

### 1. 启动 HTTP 服务器

在第一个终端中：

```powershell
cd SimpleHttpServer
dotnet run
```

服务器将在 `http://localhost:5000` 启动。

### 2. 运行错误示例（演示问题）

在第二个终端中：

```powershell
cd BadClientExample
dotnet run
```

**预期结果：** 在几十到几百个请求后，你会看到错误：
- `SocketException: Only one usage of each socket address (protocol/network address/port) is normally permitted`
- 或其他连接相关错误

### 3. 运行正确示例（解决方案）

停止错误示例，等待几分钟让端口释放，然后运行：

```powershell
cd GoodClientExample
dotnet run
```

**预期结果：** 可以稳定运行成千上万个请求而不会出现端口耗尽问题。

## 查看端口状态

在 Windows PowerShell 中，你可以查看 TIME_WAIT 状态的连接数：

```powershell
# 查看所有到 5000 端口的连接
netstat -ano | Select-String "5000"

# 统计 TIME_WAIT 状态的连接数
(netstat -ano | Select-String "TIME_WAIT" | Select-String "5000").Count
```

运行错误示例时，你会看到大量 TIME_WAIT 状态的连接堆积。

## 解决方案

### ❌ 错误做法

```csharp
// 每次请求都创建新的 HttpClient
using var client = new HttpClient();
var response = await client.GetAsync(url);
```

### ✅ 正确做法

**方案 1：静态 HttpClient（简单场景）**

```csharp
// 在类级别声明静态 HttpClient
private static readonly HttpClient client = new HttpClient();

// 在方法中重用
var response = await client.GetAsync(url);
```

**方案 2：IHttpClientFactory（推荐用于生产环境）**

```csharp
// 在 Startup.cs 或 Program.cs 中注册
services.AddHttpClient();

// 在类中注入使用
public class MyService
{
    private readonly IHttpClientFactory _httpClientFactory;
    
    public MyService(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }
    
    public async Task MakeRequest()
    {
        var client = _httpClientFactory.CreateClient();
        var response = await client.GetAsync(url);
    }
}
```

**方案 3：SocketsHttpHandler（高级控制）**

```csharp
var handler = new SocketsHttpHandler
{
    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
    MaxConnectionsPerServer = 10
};

var client = new HttpClient(handler);
```

## 为什么会出现这个问题？

1. **TCP TIME_WAIT 状态**：当 TCP 连接关闭时，会进入 TIME_WAIT 状态（默认 240 秒），以确保所有数据包都被正确处理
2. **端口是有限资源**：Windows 默认动态端口范围约 16,000 个
3. **HttpClient 的 Dispose 不会立即释放端口**：即使调用 Dispose()，Socket 仍会保持在 TIME_WAIT 状态
4. **快速创建导致耗尽**：高频率创建新的 HttpClient 会快速消耗所有可用端口

## 关键点

- ✅ **HttpClient 设计为可重用的**：它内部有连接池管理
- ✅ **使用静态或单例 HttpClient**：在整个应用生命周期中重用
- ✅ **考虑使用 IHttpClientFactory**：它自动管理 HttpClient 的生命周期
- ❌ **不要在每次请求时创建新的 HttpClient**
- ❌ **不要使用 `using` 语句包裹短生命周期的 HttpClient**

## 技术要求

- .NET 9.0 SDK（或更高版本）
- Windows、macOS 或 Linux

## 参考资料

- [You're using HttpClient wrong and it is destabilizing your software](https://aspnetmonsters.com/2016/08/2016-08-27-httpclientwrong/)
- [HttpClient Class (Microsoft Docs)](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient)
- [IHttpClientFactory (Microsoft Docs)](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/implement-resilient-applications/use-httpclientfactory-to-implement-resilient-http-requests)
