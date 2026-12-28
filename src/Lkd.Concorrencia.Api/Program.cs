using Lkd.Concorrencia.Api.Configuration;
using Lkd.Concorrencia.Api.Services;
using Lkd.Concorrencia.Api.Web;

var builder = WebApplication.CreateBuilder(args);

// O container valida o grafo no startup em todos os ambientes (lição do post #2).
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});

// Logging: IncludeScopes = true faz o "CorrelationId:..." aberto pelo CorrelationIdMiddleware
// (logger.BeginScope) aparecer em TODA linha de log da requisição — o equivalente do %X{...} do MDC.
builder.Logging.AddSimpleConsole(options =>
{
    options.IncludeScopes = true;
    options.SingleLine = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z' ";
});

// Configuração errada (chave em branco) = o app não sobe.
builder.Services.AddAppOptions(builder.Configuration);

builder.Services.AddControllers().AddLkdJson();

// Nomes das chaves e formato do 400. DEPOIS do AddControllers: mexe nas options dele.
builder.Services.AddLkdModelBinding();

// Todo erro sai como ProblemDetails (RFC 9457) e passa pelo mesmo gancho (instance e correlationId).
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsCustomization.Apply);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// OpenAPI nativo (Microsoft.AspNetCore.OpenApi): título, esquema ApiKey e exemplos via transformers.
builder.Services.AddLkdOpenApi();

builder.Services.AddMongo(builder.Configuration); // client, repository e os índices (sku_unique, price_asc)
builder.Services.AddSingleton(TimeProvider.System); // o relógio da auditoria; nos testes, um relógio fixo
builder.Services.AddScoped<IProductService, ProductService>();

// O tema deste post. SINGLETON é quem guarda estado entre requisições (o semáforo, os contadores) ou não tem estado nenhum.
builder.Services.AddSingleton<SimulatedLatency>();
builder.Services.AddSingleton<StockGateway>();
builder.Services.AddSingleton<SupplierCounters>();
builder.Services.AddSingleton<SupplierGateway>();
builder.Services.AddSingleton<LabelPrinter>();
builder.Services.AddScoped<AvailabilityService>();
builder.Services.AddScoped<QuoteService>();
builder.Services.AddScoped<LabelService>();
builder.Services.AddScoped<ExportService>();
builder.Services.AddExportLimiter(); // AddRateLimiter: 2 rodando, 2 na fila, 503 para o resto

var app = builder.Build();

// PIPELINE: a ordem de registro é a ordem de execução (tema do post #1). Na volta, a ordem se inverte.
app.UseMiddleware<CorrelationIdMiddleware>(); // 1º: os dois de baixo precisam do id
app.UseExceptionHandler();                    // exceção -> GlobalExceptionHandler (400 do sort, 404, 409, 500)
app.UseStatusCodePages();                     // 4xx/5xx SEM corpo (404 de rota, 405) -> ProblemDetails

// Swagger UI em /swagger (só arquivos estáticos). Habilitado sempre: é um projeto de estudo.
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "v1");
    options.RoutePrefix = "swagger";
});

app.UseRouting();

// DEPOIS do UseRouting: é ele que escolhe o endpoint. Antes disso o middleware não enxergaria o [EnableRateLimiting] e
// deixaria tudo passar, sem erro nenhum.
app.UseRateLimiter();
app.MapControllers();

// Documento OpenAPI em /openapi/v1.json (endpoint de infraestrutura, não é Minimal API de negócio).
app.MapOpenApi();

app.Logger.LogInformation("Modo de concorrência: {Mode}", app.Services.GetRequiredService<SimulatedLatency>().Mode);

app.Run();

/// <summary>
/// Expõe a classe Program (gerada pelos top-level statements) para o
/// <c>WebApplicationFactory&lt;Program&gt;</c> dos testes de integração.
/// </summary>
public partial class Program
{
}
