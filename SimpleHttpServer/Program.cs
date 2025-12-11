var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// 简单的GET端点
app.MapGet("/api/test", () =>
{
    return Results.Ok(new
    {
        Message = "Hello from server!",
        Timestamp = DateTime.UtcNow,
        RequestId = Guid.NewGuid()
    });
});

// 显示服务器信息
app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        Status = "Server is running",
        Endpoint = "/api/test"
    });
});

app.Run("http://localhost:5000");
