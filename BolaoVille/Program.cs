using BolaoVille.Controllers;
using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Loterias;
using BolaoVille.Infraestrutura;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Conferencia;
using BolaoVille.Services.Comprovantes;
using BolaoVille.Services.Extrato;
using BolaoVille.Services.Geracao;
using BolaoVille.Services.Resultados;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Hospedagem (Railway e similares): a porta vem na variável PORT.
if (int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var porta) && porta > 0)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{porta}");
}

// Atrás do proxy da hospedagem, o IP do visitante e o "https" chegam nos
// cabeçalhos X-Forwarded-*. Só o último valor (o que o proxy acrescentou) é
// considerado: um visitante não consegue forjar o IP para driblar o limite
// de tentativas de senha. Ligado por Proxy:Habilitado (no Dockerfile).
var atrasDeProxy = builder.Configuration.GetValue("Proxy:Habilitado", false);
if (atrasDeProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(opcoes =>
    {
        opcoes.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        opcoes.ForwardLimit = 1;
        opcoes.KnownIPNetworks.Clear();
        opcoes.KnownProxies.Clear();
    });
}

builder.Services.AddControllersWithViews(opcoes =>
{
    // Valores em reais lidos sempre do mesmo jeito no navegador e no servidor ("10.50" = 10,50).
    opcoes.ModelBinderProviders.Insert(0, new ValorDigitadoBinderProvider());

    // Mensagens de leitura dos formulários em português.
    var mensagens = opcoes.ModelBindingMessageProvider;
    mensagens.SetValueMustNotBeNullAccessor(_ => "Informe um valor.");
    mensagens.SetMissingBindRequiredValueAccessor(campo => $"Informe {campo}.");
    mensagens.SetMissingKeyOrValueAccessor(() => "Informe um valor.");
    mensagens.SetMissingRequestBodyRequiredValueAccessor(() => "Os dados do formulário não foram enviados.");
    mensagens.SetAttemptedValueIsInvalidAccessor((valor, campo) => $"\"{valor}\" não é um valor válido para {campo}.");
    mensagens.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"\"{valor}\" não é um valor válido.");
    mensagens.SetUnknownValueIsInvalidAccessor(campo => $"O valor informado não é válido para {campo}.");
    mensagens.SetNonPropertyUnknownValueIsInvalidAccessor(() => "O valor informado não é válido.");
    mensagens.SetValueIsInvalidAccessor(valor => $"\"{valor}\" não é um valor válido.");
    mensagens.SetValueMustBeANumberAccessor(campo => $"{campo}: informe um número.");
    mensagens.SetNonPropertyValueMustBeANumberAccessor(() => "Informe um número.");

    // Campos numéricos, de seleção e de marcar: mensagem de obrigatório em português.
    opcoes.ModelMetadataDetailsProviders.Add(new CampoObrigatorioProvider());
});

// Sem isto o Razor escapa todo caractere acentuado (ex.: "&#xE3;" no lugar de "ã").
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(opcoes =>
    opcoes.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

// Configuração (appsettings.json, user-secrets e variáveis de ambiente)
builder.Services.Configure<HistoricoOptions>(builder.Configuration.GetSection(HistoricoOptions.Secao));
builder.Services.Configure<PremiacaoOptions>(builder.Configuration.GetSection(PremiacaoOptions.Secao));
builder.Services.Configure<BolaoOptions>(builder.Configuration.GetSection(BolaoOptions.Secao));
builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection(AdminOptions.Secao));

// Administração: senha única, sessão em cookie.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(opcoes =>
    {
        opcoes.LoginPath = "/Admin/Entrar";
        opcoes.AccessDeniedPath = "/Admin/Entrar";
        opcoes.Cookie.Name = "bb.admin";
        opcoes.Cookie.HttpOnly = true;
        opcoes.Cookie.SameSite = SameSiteMode.Strict;
        opcoes.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        opcoes.ExpireTimeSpan = TimeSpan.FromHours(8);
        opcoes.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();

// Limita tentativas de senha: 5 por minuto por endereço IP.
builder.Services.AddRateLimiter(opcoes =>
{
    opcoes.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opcoes.OnRejected = (contexto, _) =>
    {
        contexto.HttpContext.Response.Headers.RetryAfter = "600";
        return ValueTask.CompletedTask;
    };
    opcoes.AddPolicy(AcessoController.PoliticaLogin, contexto =>
        RateLimitPartition.GetFixedWindowLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));

    // Aceite das regras (formulário público): até 30 por 10 minutos por endereço IP
    // (folga para quem está na mesma rede, como o Wi-Fi de casa ou do trabalho).
    opcoes.AddPolicy(HomeController.PoliticaAceite, contexto =>
        RateLimitPartition.GetFixedWindowLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(10) }));
});

// Dados
// Arquivos de histórico: só para a carga inicial da tabela "sorteios" das
// modalidades que a Caixa não publica (as demais vêm das APIs de resultados).
// Hoje todas as modalidades do catálogo têm API: a pasta pode nem existir.
builder.Services.AddSingleton(sp =>
{
    var opcoes = sp.GetRequiredService<IOptions<HistoricoOptions>>().Value;
    var ambiente = sp.GetRequiredService<IWebHostEnvironment>();
    return new HistoricoArquivoRepository(Path.Combine(ambiente.ContentRootPath, opcoes.Diretorio));
});

// Banco PostgreSQL. Desenvolvimento: appsettings.Development.json (docker compose);
// produção: variável de ambiente ConnectionStrings__Bolao ou, no Railway,
// a DATABASE_URL (postgresql://...) do serviço de banco.
var conexao = builder.Configuration.GetConnectionString("Bolao");
if (string.IsNullOrWhiteSpace(conexao))
{
    conexao = ConexaoBanco.DeUrl(builder.Configuration["DATABASE_URL"]);
}

if (string.IsNullOrWhiteSpace(conexao))
{
    throw new InvalidOperationException(
        "Connection string \"Bolao\" não configurada. Defina ConnectionStrings:Bolao " +
        "(appsettings.Development.json, user-secrets ou a variável ConnectionStrings__Bolao) ou DATABASE_URL.");
}

builder.Services.AddDbContext<BolaoDbContext>(opcoes => opcoes
    .UseNpgsql(conexao, npgsql => npgsql.EnableRetryOnFailure())
    .UseSnakeCaseNamingConvention());
builder.Services.AddScoped<IConcursoRepository, ConcursoRepository>();
builder.Services.AddScoped<ICarteiraRepository, CarteiraRepository>();
builder.Services.AddScoped<IParticipanteRepository, ParticipanteRepository>();
builder.Services.AddScoped<IAceiteRegrasRepository, AceiteRegrasRepository>();
builder.Services.AddScoped<IJogoFavoritoRepository, JogoFavoritoRepository>();
// Registro de alterações: os repositórios gravam o IP de quem fez cada alteração.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IOrigemAlteracao, OrigemAlteracaoHttp>();
builder.Services.AddScoped<IAlteracaoRepository, AlteracaoRepository>();
// "Baixar cópia dos dados" (administração): CSV das tabelas e PDFs dos comprovantes num ZIP.
builder.Services.AddScoped<CopiaDosDados>();
builder.Services.AddMemoryCache();

// Chaves do cookie de login e do antiforgery no banco: sobrevivem a cada nova
// publicação (no contêiner, o disco é apagado a cada deploy).
builder.Services.AddDataProtection()
    .SetApplicationName("BolaoVille")
    .PersistKeysToDbContext<BolaoDbContext>();
builder.Services.AddScoped<HistoricoSorteiosRepository>();
builder.Services.AddScoped<IHistoricoSorteiosRepository>(sp => sp.GetRequiredService<HistoricoSorteiosRepository>());
builder.Services.AddScoped<IHistoricoSorteiosAdmin>(sp => sp.GetRequiredService<HistoricoSorteiosRepository>());
builder.Services.AddScoped<IResultadosOficiais>(sp => sp.GetRequiredService<HistoricoSorteiosRepository>());

// Resultados das APIs (Caixa e loterias-api): carga do histórico oficial,
// concursos novos e o próximo concurso de cada modalidade.
builder.Services.Configure<ResultadosApiOptions>(builder.Configuration.GetSection(ResultadosApiOptions.Secao));
var opcoesApi = builder.Configuration.GetSection(ResultadosApiOptions.Secao).Get<ResultadosApiOptions>() ?? new ResultadosApiOptions();
builder.Services.AddHttpClient<CaixaResultadosClient>(http =>
{
    http.BaseAddress = new Uri(opcoesApi.UrlCaixa);
    http.Timeout = TimeSpan.FromSeconds(20);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("BolaoVille/1.0");
    http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddHttpClient<LoteriasApiClient>(http =>
{
    // A lista completa da Quina tem ~6 MB.
    http.BaseAddress = new Uri(opcoesApi.UrlLoteriasApi);
    http.Timeout = TimeSpan.FromSeconds(90);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("BolaoVille/1.0");
    http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SituacaoSincronizacao>();
builder.Services.AddScoped<SincronizadorResultados>();
builder.Services.AddHostedService<SincronizacaoResultadosService>();

// Regras de negócio (os geradores guardam estado durante a execução: Transient)
builder.Services.AddTransient<GeradorJogos>();
builder.Services.AddSingleton<ConferenciaService>();
builder.Services.AddSingleton<ConcursoService>();

// OCR do extrato bancário: o modelo de português é copiado para a saída do build.
builder.Services.AddSingleton<ILeitorExtrato>(sp => new LeitorExtratoPdf(
    Path.Combine(AppContext.BaseDirectory, "Ocr", "tessdata"),
    sp.GetRequiredService<ILogger<LeitorExtratoPdf>>()));

// Leitura dos jogos nos comprovantes da Caixa (PDF com texto).
builder.Services.AddSingleton<ILeitorComprovante, LeitorComprovanteCaixa>();

var app = builder.Build();

if (atrasDeProxy)
{
    app.UseForwardedHeaders();
}

// Cria/atualiza as tabelas ao iniciar (desligue com Banco:AplicarMigracoes=false
// se preferir aplicar as migrações manualmente com "dotnet ef database update").
if (app.Configuration.GetValue("Banco:AplicarMigracoes", true))
{
    using var escopo = app.Services.CreateScope();
    var db = escopo.ServiceProvider.GetRequiredService<BolaoDbContext>();
    db.Database.Migrate();

    // Primeira execução: copia para o banco o histórico das modalidades sem API
    // (arquivos .txt). As outras são carregadas pela atualização automática.
    // Hoje não há modalidade sem API, e a carga não faz nada.
    HistoricoCargaInicial.Executar(
        db,
        escopo.ServiceProvider.GetRequiredService<HistoricoArquivoRepository>(),
        escopo.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("HistoricoCargaInicial"),
        CatalogoLoterias.Todas.Where(l => !l.TemApi));
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Valores, datas e moeda sempre no padrão brasileiro.
var culturaBrasil = Brasil.Cultura;
CultureInfo.DefaultThreadCurrentCulture = culturaBrasil;
CultureInfo.DefaultThreadCurrentUICulture = culturaBrasil;
app.UseRequestLocalization("pt-BR");

app.UseStatusCodePagesWithReExecute("/Home/Error");
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Verificação de saúde usada pela hospedagem (não acessa o banco).
app.MapGet("/saude", () => Results.Text("ok"));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
