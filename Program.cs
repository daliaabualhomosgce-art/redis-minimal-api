using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var configuration = builder.Configuration;

// Redis Config
string redisHost = configuration["Redis:Host"];
int redisPort = int.Parse(configuration["Redis:Port"]);
string redisPassword = configuration["Redis:Password"];

// API Auth
string apiUser = configuration["ApiUser"];
string apiPassword = configuration["ApiPassword"];

// Redis Connection
var redisConfig = new ConfigurationOptions
{
    EndPoints = { $"{redisHost}:{redisPort}" },
    Password = string.IsNullOrEmpty(redisPassword) ? null : redisPassword,
    AbortOnConnectFail = false
};

var redis = ConnectionMultiplexer.Connect(redisConfig);
var db = redis.GetDatabase();

var app = builder.Build();


// Basic Auth Middleware
app.Use(async (ctx, next) =>
{
    if (!ctx.Request.Headers.ContainsKey("Authorization"))
    {
        ctx.Response.Headers["WWW-Authenticate"] = "Basic";
        ctx.Response.StatusCode = 401;
        await ctx.Response.WriteAsync("Authorization required");
        return;
    }

    var authHeader = ctx.Request.Headers["Authorization"].ToString();

    if (!authHeader.StartsWith("Basic "))
    {
        ctx.Response.StatusCode = 401;
        await ctx.Response.WriteAsync("Invalid auth header");
        return;
    }

    var encoded = authHeader.Substring("Basic ".Length).Trim();
    var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
    var parts = decoded.Split(':');

    if (parts.Length != 2 || parts[0] != apiUser || parts[1] != apiPassword)
    {
        ctx.Response.StatusCode = 401;
        await ctx.Response.WriteAsync("Invalid username or password");
        return;
    }

    await next();
});


//  GET
app.MapGet("/redis/get", (HttpContext ctx) =>
{
    var key = ctx.Request.Query["key"].ToString();

    if (string.IsNullOrEmpty(key))
        return Results.BadRequest(new { error = "Key is required" });

    var value = db.StringGet(key);

    return Results.Json(new
    {
        key,
        value = value.ToString()
    });
});


// SET
app.MapPost("/redis/set", async (RedisItem item) =>
{
    if (item == null || string.IsNullOrEmpty(item.Key))
        return Results.BadRequest(new { error = "Invalid data" });

    bool result;

    if (item.TTL > 0)
    {
        result = await db.StringSetAsync(
            item.Key,
            item.Value,
            TimeSpan.FromSeconds(item.TTL)
        );
    }
    else
    {
        result = await db.StringSetAsync(item.Key, item.Value);
    }

    return Results.Json(new
    {
        success = result
    });
});


// DELETE
app.MapDelete("/redis/del", (HttpContext ctx) =>
{
    var key = ctx.Request.Query["key"].ToString();

    if (string.IsNullOrEmpty(key))
        return Results.BadRequest(new { error = "Key is required" });

    bool deleted = db.KeyDelete(key);

    return Results.Json(new
    {
        deleted
    });
});


app.Run();

record RedisItem(string Key, string Value, int TTL = 0);