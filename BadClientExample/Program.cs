// ❌ 错误示例：每次请求都创建新的HttpClient
// 这会导致端口耗尽问题（Socket Exhaustion）

Console.WriteLine("=== BadClientExample - 演示端口耗尽问题 ===");
Console.WriteLine("每次请求都创建新的HttpClient实例");
Console.WriteLine("按Ctrl+C停止\n");

var serverUrl = "http://localhost:5000/api/test";
int requestCount = 0;

try
{
    while (true)
    {
        try
        {
            // ❌ 错误：每次循环都创建新的HttpClient
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(5);
            
            var response = await client.GetAsync(serverUrl);
            var content = await response.Content.ReadAsStringAsync();
            
            requestCount++;
            
            if (requestCount % 10 == 0)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] 已完成 {requestCount} 个请求");
            }
            
            // 快速发送请求以更快触发问题
            // await Task.Delay(10);
        }
        catch (HttpRequestException ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n❌ 请求失败 (请求 #{requestCount + 1})");
            Console.WriteLine($"错误: {ex.Message}");
            
            if (ex.InnerException != null)
            {
                Console.WriteLine($"内部异常: {ex.InnerException.Message}");
            }
            
            Console.ResetColor();
            
            // 继续尝试，看能否恢复
            await Task.Delay(1000);
        }
        catch (TaskCanceledException ex)
        {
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

Console.WriteLine($"\n总共完成 {requestCount} 个请求");
