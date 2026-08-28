var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/", () => Results.Ok(new { service = "TradingDataLab.Simulator.Api", status = "ready" }));
app.Run();

public partial class Program;

