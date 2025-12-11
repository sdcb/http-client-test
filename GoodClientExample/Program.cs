// ✅ 正确示例：使用静态/单例HttpClient
// 这样可以重用连接，避免端口耗尽问题

Console.WriteLine("=== GoodClientExample - 正确使用静态HttpClient ===");
Console.WriteLine("使用静态HttpClient实例，重用连接");
Console.WriteLine("按Ctrl+C停止\n");

// ✅ 正确：使用静态HttpClient实例
var client = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(5)
};

var serverUrl = "http://localhost:5000/api/test";
int requestCount = 0;
int successCount = 0;
int errorCount = 0;

try
{
    while (true)
    {
        try
        {
            // ✅ 正确：重用同一个HttpClient实例
            var response = await client.GetAsync(serverUrl);
            var content = await response.Content.ReadAsStringAsync();
            
            requestCount++;
            successCount++;
            
            if (requestCount % 100 == 0)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] ✅ 已完成 {requestCount} 个请求 (成功: {successCount}, 失败: {errorCount})");
                Console.ResetColor();
            }
            
            // 快速发送请求
            // await Task.Delay(10);
        }
        catch (HttpRequestException ex)
        {
            errorCount++;
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n❌ 请求失败 (请求 #{requestCount + 1})");
            Console.WriteLine($"错误: {ex.Message}");
            
            if (ex.InnerException != null)
            {
                Console.WriteLine($"内部异常: {ex.InnerException.Message}");
            }
            
            Console.ResetColor();
            await Task.Delay(1000);
        }
        catch (TaskCanceledException ex)
        {
            errorCount++;
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n⚠️ 请求超时 (请求 #{requestCount + 1}): {ex.Message}");
            Console.ResetColor();
            await Task.Delay(1000);
        }
    }
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"\n严重错误: {ex.Message}");
    Console.ResetColor();
}
finally
{
    client.Dispose();
}

Console.WriteLine($"\n总统计:");
Console.WriteLine($"  总请求: {requestCount}");
Console.WriteLine($"  成功: {successCount}");
Console.WriteLine($"  失败: {errorCount}");
