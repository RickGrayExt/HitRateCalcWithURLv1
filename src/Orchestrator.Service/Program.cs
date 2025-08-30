using Contracts;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<HitRateCalculatedConsumer>();
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host("rabbitmq", h => { });
        cfg.ConfigureEndpoints(context);
    });
});

var app = builder.Build();

app.MapGet("/health", () => "ok");

app.MapGet("/result/{runId:guid}", (Guid runId) =>
{
    if (Program.TryGetResult(runId, out var result))
    {
        if (result.HitRate < 0)
        {
            return Results.Json(new { runId, status = "error", message = "Calculation failed" });
        }
        return Results.Json(new { 
            runId, 
            hitRate = result.HitRate, 
            status = "completed",
            dailyResults = result.DailyResults
        });
    }
    return Results.Json(new { runId, status = "processing" });
});

app.Run("http://0.0.0.0:8080");

public class HitRateCalculatedConsumer : IConsumer<HitRateCalculated>
{
    private readonly ILogger<HitRateCalculatedConsumer> _logger;

    public HitRateCalculatedConsumer(ILogger<HitRateCalculatedConsumer> logger)
    {
        _logger = logger;
    }

    public Task Consume(ConsumeContext<HitRateCalculated> context)
    {
        _logger.LogInformation("Received hit rate calculation result: RunId={RunId}, HitRate={HitRate}, DailyResults={DailyCount}", 
            context.Message.RunId, context.Message.HitRate, context.Message.DailyResults?.Count ?? 0);

        Program.StoreResult(context.Message.RunId, context.Message);
        return Task.CompletedTask;
    }
}

public static partial class Program
{
    private static readonly Dictionary<Guid, (HitRateCalculated result, DateTime timestamp)> _results = new();

    public static void StoreResult(Guid runId, HitRateCalculated result)
    {
        _results[runId] = (result, DateTime.UtcNow);
        
        // Clean up old results (older than 1 hour)
        var cutoff = DateTime.UtcNow.AddHours(-1);
        var keysToRemove = _results.Where(kvp => kvp.Value.timestamp < cutoff).Select(kvp => kvp.Key).ToList();
        foreach (var key in keysToRemove)
        {
            _results.Remove(key);
        }
    }

    public static bool TryGetResult(Guid runId, out HitRateCalculated result)
    {
        if (_results.TryGetValue(runId, out var stored))
        {
            result = stored.result;
            return true;
        }
        result = null!;
        return false;
    }
}