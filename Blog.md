# 2026年了，HttpClient还是不能用using吗？

前几天在群里聊天，有个朋友问了一句："HttpClient 到底能不能用 using 啊？我看网上说不能，但不是说新版 .NET 修复了吗？"

我愣了一下。这个问题我记得 2016 年就有人讨论过，怎么 2025 年底了还在问？

于是我决定亲自测一测——用最新的 .NET 10，看看这个"老毛病"到底治好了没有。

剧透一下：**没有。**

## 老生常谈：到底是什么问题？

先给不了解背景的朋友简单说一下。

我们写 C# 的都知道，凡是实现了 `IDisposable` 的对象，用完就该 `using` 一下，让它好好释放资源。这是从入门就被教导的规矩，放到数据库连接、文件流上都没毛病。

但 HttpClient 是个另类。

```csharp
// 看起来人畜无害
using var client = new HttpClient();
var response = await client.GetAsync("http://example.com");
```

这段代码在低并发时跑得好好的，一旦请求量上来，就会喜提一个经典报错：

```
SocketException: 通常每个套接字地址(协议/网络地址/端口)只允许使用一次。
```

翻译成人话就是：**端口用完了**。

## 为什么会端口耗尽？

简单说几点：

1. 每次 `new HttpClient()` 都会建立新的 TCP 连接
2. 当你 `Dispose` 它的时候，底层的 Socket 并不会立刻释放，而是进入 `TIME_WAIT` 状态
3. `TIME_WAIT` 默认要等 4 分钟才会真正释放
4. Windows 的动态端口大概只有 16000 多个

所以你疯狂 new 的时候，旧连接还在 TIME_WAIT 里躺着，新连接又要端口，很快就把端口池薅秃了。

## 实测：.NET 10 到底行不行

光说不练假把式。我用 .NET 10 搭了个简单的测试环境：

```
http-client-test/
├── SimpleHttpServer/      # 一个返回 JSON 的简单服务
├── BadClientExample/      # 错误写法
└── GoodClientExample/     # 正确写法
```

错误示例长这样：

```csharp
while (true)
{
    using var client = new HttpClient();
    var response = await client.GetAsync("http://localhost:5000/api/test");
    requestCount++;
}
```

正确示例就是把 HttpClient 提到循环外面：

```csharp
var client = new HttpClient();

while (true)
{
    var response = await client.GetAsync("http://localhost:5000/api/test");
    requestCount++;
}
```

就这么点区别，结果天差地别。

## 错误示例翻车现场

跑起来之后，我用 PowerShell 监控端口状态：

```powershell
netstat -ano | Select-String "5000" | Select-String "TIME_WAIT" | Measure-Object
```

一开始 TIME_WAIT 连接数稳定在 8000 多：

```
23:24:59 TIME_WAIT: 8302
23:25:01 TIME_WAIT: 8232
23:25:03 TIME_WAIT: 8238
```

我心想，嚯，看起来还挺稳？

但这只是假象。8000 多个端口被占着，已经是总数的一半了。我把代码里的 `Task.Delay(10)` 删掉，让它全速发请求，结果没跑多久：

```
[23:27:38] 已完成 12220 个请求

❌ 请求失败 (请求 #12223)
错误: 通常每个套接字地址(协议/网络地址/端口)只允许使用一次。
```

这时候再看端口状态：

```
TIME_WAIT: 15431
端口使用率: 94.18%
```

1.5 万个端口全占满了，程序直接躺平。

## 正确示例稳如老狗

切换到正确示例，同样全速跑。监控数据：

```
23:29:45  TIME_WAIT: 7906  | ESTABLISHED: 2
23:29:48  TIME_WAIT: 7651  | ESTABLISHED: 2
23:29:51  TIME_WAIT: 7401  | ESTABLISHED: 2
23:29:55  TIME_WAIT: 7178  | ESTABLISHED: 2
```

几个关键点：

- `ESTABLISHED` 始终只有 2 个，说明在复用连接
- `TIME_WAIT` 一直在降（那些是之前错误示例留下的遗产）
- 程序跑了几万个请求，稳得一批

## 数据对比

直接上表格：

| 指标 | 错误写法 | 正确写法 |
|------|---------|---------|
| 请求数 | 12220 后崩溃 | 随便跑 |
| TIME_WAIT 峰值 | 15431 | 基本不涨 |
| ESTABLISHED | 不稳定 | 稳定 2 个 |
| 端口使用率 | 94% 后炸了 | < 1% |

## 那应该怎么写？

### 简单粗暴：复用实例

```csharp
private static readonly HttpClient _client = new HttpClient();

public async Task<string> GetDataAsync(string url)
{
    return await _client.GetStringAsync(url);
}
```

小项目够用了。但有个小问题：目标服务的 IP 变了（比如 DNS 更新），这个连接不会自动刷新。

### 正经项目用 IHttpClientFactory

这是微软官方推荐的姿势：

```csharp
// 注册
builder.Services.AddHttpClient();

// 使用
public class MyService(IHttpClientFactory factory)
{
    public async Task<string> GetDataAsync(string url)
    {
        var client = factory.CreateClient();
        return await client.GetStringAsync(url);
    }
}
```

`IHttpClientFactory` 会帮你管理连接的生命周期，定期回收，还能配合 Polly 做重试。生产环境就该用这个。

### 需要精细控制就用 SocketsHttpHandler

```csharp
var handler = new SocketsHttpHandler
{
    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    MaxConnectionsPerServer = 10
};

var client = new HttpClient(handler);
```

## 为什么微软不修这个问题？

每次聊这个，总有人问：都这么多年了，咋不修？

其实这真不是 bug：

1. **TCP 协议的锅**：TIME_WAIT 是 TCP 标准的一部分，不是 .NET 能改的
2. **HttpClient 本来就该复用**：它内部有连接池，设计上就是当单例用的
3. **没法改**：改了 Dispose 的行为，不知道多少老项目要炸

所以这事儿只能开发者自己注意。

## 写在最后

写这篇文章的时候，我翻了一下，最早讨论这个问题的文章是 2016 年的。九年过去了，.NET 都从 Framework 时代迭代到 .NET 10 了，这个"坑"还在。

不是框架的问题，是我们用的姿势不对。

记住一句话就行：

> **HttpClient is intended to be instantiated once and reused throughout the life of an application.**

下次 Code Review 看到 `using var client = new HttpClient()` 的时候，记得提醒一下同事。

## 参考资料

- [You're using HttpClient wrong and it is destabilizing your software](https://aspnetmonsters.com/2016/08/2016-08-27-httpclientwrong/)
- [HttpClient Class - Microsoft Docs](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient)
- [Use IHttpClientFactory to implement resilient HTTP requests](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/implement-resilient-applications/use-httpclientfactory-to-implement-resilient-http-requests)

---

本文完整代码：[GitHub - sdcb/http-client-test](https://github.com/sdcb/http-client-test)
