using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BolaoBigode.Data;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Resultados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace BolaoBigode.Tests;

/// <summary>
/// Atualização do histórico pelas APIs, com as duas APIs simuladas e o
/// PostgreSQL real: carga completa, concursos novos, rateio e próximo concurso.
/// </summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class SincronizadorResultadosTests
{
    private static readonly TipoConcurso[] SoMega = { TipoConcurso.MegaSena };

    private readonly PostgresFixture _banco;
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private readonly ApisFalsas _apis = new();

    public SincronizadorResultadosTests(PostgresFixture banco)
    {
        _banco = banco;
        using var db = _banco.CriarContexto();
        db.Database.ExecuteSqlRaw("TRUNCATE sorteios, rateios, proximos_concursos RESTART IDENTITY");
    }

    /// <summary>Dezenas distintas e válidas da Mega-Sena para o concurso <paramref name="n"/>.</summary>
    private static int[] Dezenas(int n) => Enumerable.Range(0, 6).Select(i => (n * 7 + i * 9) % 60 + 1).ToArray();

    private T Executar<T>(Func<HistoricoSorteiosRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new HistoricoSorteiosRepository(db, _cache));
    }

    private async Task<ResultadoSincronizacao> Sincronizar(SituacaoSincronizacao? situacao = null)
    {
        using var db = _banco.CriarContexto();
        var sincronizador = new SincronizadorResultados(
            new HistoricoSorteiosRepository(db, _cache),
            new CaixaResultadosClient(new HttpClient(_apis.Caixa) { BaseAddress = new Uri("https://caixa.teste/api/") }),
            new LoteriasApiClient(new HttpClient(_apis.LoteriasApi) { BaseAddress = new Uri("https://loterias.teste/api/") }),
            situacao ?? new SituacaoSincronizacao(),
            TimeProvider.System,
            NullLogger<SincronizadorResultados>.Instance);

        var resultados = await sincronizador.SincronizarAsync(CancellationToken.None, SoMega);
        return Assert.Single(resultados);
    }

    /// <summary>Histórico carregado de arquivo (como a carga inicial faz): sem número de concurso.</summary>
    private void HistoricoDeArquivo()
    {
        using var db = _banco.CriarContexto();
        db.Sorteios.Add(new SorteioEntidade
        {
            Loteria = TipoConcurso.MegaSena,
            Sequencia = 1,
            Extracao = 1,
            Dezenas = new[] { 1, 2, 3, 4, 5, 6 },
            CriadoEm = DateTime.UtcNow
        });
        db.SaveChanges();
    }

    /// <summary>Histórico 1..<paramref name="ultimo"/> já oficial e com rateio, sem passar pelas APIs.</summary>
    private void HistoricoOficial(int ultimo, bool comRateio = true) =>
        Executar(r => r.Importar(TipoConcurso.MegaSena,
            Enumerable.Range(1, ultimo).Select(n => new ResultadoOficial(n, null, new[] { Dezenas(n) })
            {
                Rateio = comRateio ? new[] { new RateioOficial(3, "4 acertos", 4, 1, 1, 100m) } : Array.Empty<RateioOficial>()
            }).ToList()));

    [Fact]
    public async Task Historico_oficial_sem_rateio_recebe_a_carga_completa_uma_vez()
    {
        HistoricoOficial(5, comRateio: false);
        _apis.Todos = new[] { 1, 2, 3, 4, 5 };
        _apis.UltimoDaCaixa = 5;

        var resultado = await Sincronizar();

        Assert.True(resultado.CargaCompleta);
        Assert.Equal(5, Executar(r => r.ContarComRateio(TipoConcurso.MegaSena)));
        Assert.Equal(500m, Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 2)).PremiosPorAcertos()[4]);

        var pedidos = _apis.PedidosLoteriasApi.Count;
        Assert.False((await Sincronizar()).CargaCompleta);
        Assert.Equal(pedidos, _apis.PedidosLoteriasApi.Count);
    }

    [Fact]
    public async Task Historico_que_nao_e_oficial_e_trocado_pela_carga_completa()
    {
        HistoricoDeArquivo();
        Assert.False(Executar(r => r.Situacao(TipoConcurso.MegaSena)).Oficial);

        // A lista completa não tem o 3 nem o 6 (mais novo que ela); a Caixa tem os dois.
        _apis.Todos = new[] { 1, 2, 4, 5 };
        _apis.NaCaixa = new[] { 3, 5, 6 };
        _apis.UltimoDaCaixa = 5;

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.True(resultado.CargaCompleta);
        Assert.Equal(6, resultado.Ultimo);

        var situacao = Executar(r => r.Situacao(TipoConcurso.MegaSena));
        Assert.Equal(new SituacaoHistorico(6, 6, true), situacao);
        Assert.Equal(Dezenas(3), Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 3)).Extracoes[0]);

        var ultimo = Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 6));
        Assert.Equal(new DateOnly(2026, 1, 6), ultimo.Data);
        Assert.Equal(3, ultimo.Rateio.Count);
        Assert.Equal(600m, ultimo.PremiosPorAcertos()[4]);

        var proximo = Assert.Single(Executar(r => r.ListarProximos()));
        Assert.Equal(TipoConcurso.MegaSena, proximo.Loteria);
        Assert.Equal(7, proximo.Numero);
        Assert.Equal(6, proximo.UltimoConcurso);
        Assert.Equal(7_000_000m, proximo.ValorEstimado);
    }

    [Fact]
    public async Task Historico_oficial_recebe_so_os_concursos_novos()
    {
        HistoricoOficial(5);

        // O "último" da Caixa vem de um cache atrasado (4): os novos são buscados pelo número.
        _apis.NaCaixa = new[] { 4, 5, 6, 7 };
        _apis.UltimoDaCaixa = 4;

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.False(resultado.CargaCompleta);
        Assert.Equal(2, resultado.Novos);
        Assert.Equal(7, resultado.Ultimo);
        Assert.Equal(new SituacaoHistorico(7, 7, true), Executar(r => r.Situacao(TipoConcurso.MegaSena)));
        Assert.Equal(8, Assert.Single(Executar(r => r.ListarProximos())).Numero);
        Assert.Empty(_apis.PedidosLoteriasApi);

        // Rateio renovado do último concurso que já estava no histórico.
        Assert.Equal(3, Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 5)).Rateio.Count);
    }

    [Fact]
    public async Task Sem_concurso_novo_so_renova_o_rateio_e_o_proximo()
    {
        HistoricoOficial(5);
        _apis.NaCaixa = new[] { 5 };
        _apis.UltimoDaCaixa = 5;

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.Equal(0, resultado.Novos);
        Assert.Equal(5, resultado.Ultimo);
        Assert.Equal(6, Assert.Single(Executar(r => r.ListarProximos())).Numero);
    }

    [Fact]
    public async Task Resultado_digitado_errado_e_corrigido_pela_api()
    {
        HistoricoOficial(5);
        Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 1, 2, 3, 4, 5, 6 } }, 6, null));
        _apis.NaCaixa = new[] { 5, 6 };
        _apis.UltimoDaCaixa = 5;

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.Equal(Dezenas(6), Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 6)).Extracoes[0]);
    }

    [Fact]
    public async Task Com_a_caixa_fora_do_ar_usa_a_loterias_api()
    {
        HistoricoOficial(5);
        _apis.CaixaForaDoAr = true;
        _apis.Todos = new[] { 1, 2, 3, 4, 5, 6 };

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.Equal(1, resultado.Novos);
        Assert.Equal(Dezenas(6), Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 6)).Extracoes[0]);

        // Depois da primeira falha, a Caixa não é mais consultada nesta atualização.
        Assert.Single(_apis.PedidosCaixa);
    }

    [Fact]
    public async Task Lacuna_que_nenhuma_api_tem_mantem_o_historico_e_avisa()
    {
        HistoricoDeArquivo();
        _apis.Todos = new[] { 1, 2, 4 };
        _apis.NaCaixa = Array.Empty<int>();
        _apis.UltimoDaCaixa = 4;

        var situacao = new SituacaoSincronizacao();
        var resultado = await Sincronizar(situacao);

        Assert.False(resultado.Sucesso);
        Assert.Contains("3", resultado.Erro);
        Assert.Equal(new SituacaoHistorico(1, 1, false), Executar(r => r.Situacao(TipoConcurso.MegaSena)));
        Assert.Same(resultado, Assert.Single(situacao.Ultima!.Value.Resultados));
    }

    [Fact]
    public async Task Atraso_grande_vira_carga_completa()
    {
        HistoricoOficial(2);
        _apis.Todos = Enumerable.Range(1, 40).ToArray();
        _apis.UltimoDaCaixa = 40;

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.True(resultado.CargaCompleta);
        Assert.Equal(new SituacaoHistorico(40, 40, true), Executar(r => r.Situacao(TipoConcurso.MegaSena)));
    }

    [Fact]
    public async Task Concurso_com_dados_errados_na_caixa_vem_da_loterias_api_sem_desligar_a_caixa()
    {
        HistoricoOficial(5);
        _apis.NaCaixa = new[] { 5, 6, 7 };
        _apis.ErradosNaCaixa = new[] { 6 };
        _apis.Todos = new[] { 6 };
        _apis.UltimoDaCaixa = 5;

        var resultado = await Sincronizar();

        Assert.True(resultado.Sucesso, resultado.Erro);
        Assert.Equal(2, resultado.Novos);
        Assert.Equal(Dezenas(6), Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 6)).Extracoes[0]);
        Assert.Contains("/api/megasena/7", _apis.PedidosCaixa);
    }

    [Fact]
    public async Task Rateio_gravado_e_atualizado_no_lugar()
    {
        HistoricoOficial(5);
        _apis.NaCaixa = new[] { 5 };
        _apis.UltimoDaCaixa = 5;
        await Sincronizar();

        // A Caixa revisa o rateio: o novo substitui o anterior, sem duplicar faixas.
        _apis.Ganhadores4 = 9;
        await Sincronizar();

        var rateio = Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 5)).Rateio;
        Assert.Equal(new[] { 1, 2, 3 }, rateio.Select(f => f.Faixa));
        Assert.Equal(9, rateio.Single(f => f.Acertos == 4).Ganhadores);
    }

    /// <summary>As duas APIs, respondendo como as reais para a Mega-Sena.</summary>
    private sealed class ApisFalsas
    {
        public int[] Todos { get; set; } = Array.Empty<int>();
        public int[] NaCaixa { get; set; } = Array.Empty<int>();
        public int UltimoDaCaixa { get; set; }
        public bool CaixaForaDoAr { get; set; }
        public int[] ErradosNaCaixa { get; set; } = Array.Empty<int>();
        public int Ganhadores4 { get; set; } = 2;

        public List<string> PedidosCaixa { get; } = new();
        public List<string> PedidosLoteriasApi { get; } = new();

        public HttpMessageHandler Caixa => new Manipulador(pedido =>
        {
            var caminho = pedido.RequestUri!.AbsolutePath;
            PedidosCaixa.Add(caminho);

            if (CaixaForaDoAr)
            {
                return Resposta(HttpStatusCode.ServiceUnavailable, "fora do ar");
            }

            var numero = caminho.Split('/').Last();
            if (numero == "megasena")
            {
                return Resposta(HttpStatusCode.OK, CaixaJson(UltimoDaCaixa));
            }

            // Concurso ainda não sorteado: 500 com o 404 interno na mensagem (como a Caixa faz).
            return NaCaixa.Contains(int.Parse(numero))
                ? Resposta(HttpStatusCode.OK, CaixaJson(int.Parse(numero)))
                : Resposta(HttpStatusCode.InternalServerError,
                    "{\"exceptionMessage\":\"{\\\"StatusCode\\\":404,\\\"ReasonPhrase\\\":\\\"\\\"}\",\"message\":\"Ocorreu um erro inesperado.\"}");
        });

        public HttpMessageHandler LoteriasApi => new Manipulador(pedido =>
        {
            var caminho = pedido.RequestUri!.AbsolutePath;
            PedidosLoteriasApi.Add(caminho);
            var final = caminho.Split('/').Last();

            return final switch
            {
                "megasena" => Resposta(HttpStatusCode.OK, "[" + string.Join(",", Todos.OrderByDescending(n => n).Select(LoteriasApiJson)) + "]"),
                "latest" => Resposta(HttpStatusCode.OK, LoteriasApiJson(Todos.Max())),
                _ when Todos.Contains(int.Parse(final)) => Resposta(HttpStatusCode.OK, LoteriasApiJson(int.Parse(final))),
                _ => Resposta(HttpStatusCode.NotFound, "{\"message\":\"Not found\"}")
            };
        });

        private string CaixaJson(int n) => JsonSerializer.Serialize(new
        {
            numero = n,
            dataApuracao = $"{n:00}/01/2026",
            dezenasSorteadasOrdemSorteio = Dezenas(n).Take(ErradosNaCaixa.Contains(n) ? 5 : 6).Select(d => d.ToString("00")),
            listaDezenas = Dezenas(n).Take(ErradosNaCaixa.Contains(n) ? 5 : 6).OrderBy(d => d).Select(d => d.ToString("00")),
            listaDezenasSegundoSorteio = (string[]?)null,
            listaRateioPremio = new[]
            {
                new { descricaoFaixa = "6 acertos", faixa = 1, numeroDeGanhadores = 0, valorPremio = 0.0 },
                new { descricaoFaixa = "5 acertos", faixa = 2, numeroDeGanhadores = 1, valorPremio = 50000.0 },
                new { descricaoFaixa = "4 acertos", faixa = 3, numeroDeGanhadores = Ganhadores4, valorPremio = 600.0 }
            },
            acumulado = true,
            numeroConcursoProximo = n + 1,
            dataProximoConcurso = $"{n + 1:00}/01/2026",
            valorEstimadoProximoConcurso = (n + 1) * 1_000_000.0
        });

        private static string LoteriasApiJson(int n) => JsonSerializer.Serialize(new
        {
            loteria = "megasena",
            concurso = n,
            data = $"{n:00}/01/2026",
            dezenasOrdemSorteio = Dezenas(n).Select(d => d.ToString("00")),
            dezenas = Dezenas(n).OrderBy(d => d).Select(d => d.ToString("00")),
            premiacoes = new[] { new { descricao = "4 acertos", faixa = 3, ganhadores = 3, valorPremio = 500.0 } },
            acumulou = false,
            proximoConcurso = n + 1,
            dataProximoConcurso = $"{n + 1:00}/01/2026",
            valorEstimadoProximoConcurso = 3.5E6
        });

        private static HttpResponseMessage Resposta(HttpStatusCode codigo, string corpo) =>
            new(codigo) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
    }

    private sealed class Manipulador : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public Manipulador(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responder(request));
    }
}
