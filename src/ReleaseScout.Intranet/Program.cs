// Grundgerüst aus RS-00. Anmeldung, Datenbank und Melde-API folgen mit RS-03.
var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Services.AddRazorPages();
builder.Services.AddHealthChecks();

var app = builder.Build();
app.MapHealthChecks("/health");
app.MapRazorPages();
app.Run();

public partial class Program;
