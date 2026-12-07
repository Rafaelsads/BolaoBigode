using System;
using System.Linq;
using System.Text.Json;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Resultados;

namespace BolaoBigode.Tests;

/// <summary>Leitura das respostas da API da Caixa e da loterias-api (trechos de respostas reais).</summary>
public class RespostaApiReaderTests
{
    private static readonly Loteria Mega = CatalogoLoterias.Obter(TipoConcurso.MegaSena);
    private static readonly Loteria Dupla = CatalogoLoterias.Obter(TipoConcurso.DuplaSena);
    private static readonly Loteria Timemania = CatalogoLoterias.Obter(TipoConcurso.TimeMania);

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement;

    private const string CaixaMega3094 = """
        {
          "acumulado": true,
          "dataApuracao": "03/12/2026",
          "dataProximoConcurso": "06/12/2026",
          "dezenasSorteadasOrdemSorteio": ["53", "09", "17", "22", "01", "28"],
          "listaDezenas": ["01", "09", "17", "22", "28", "53"],
          "listaDezenasSegundoSorteio": null,
          "listaRateioPremio": [
            { "descricaoFaixa": "6 acertos", "faixa": 1, "numeroDeGanhadores": 0, "valorPremio": 0.0 },
            { "descricaoFaixa": "5 acertos", "faixa": 2, "numeroDeGanhadores": 98, "valorPremio": 20333.05 },
            { "descricaoFaixa": "4 acertos", "faixa": 3, "numeroDeGanhadores": 5748, "valorPremio": 495.23 }
          ],
          "nomeTimeCoracaoMesSorte": "\u0000\u0000\u0000",
          "numero": 3094,
          "numeroConcursoProximo": 3095,
          "tipoJogo": "MEGA_SENA",
          "valorEstimadoProximoConcurso": 130000000.0
        }
        """;

    [Fact]
    public void Caixa_mega_sena_traz_ordem_do_sorteio_rateio_e_proximo_concurso()
    {
        var lido = RespostaApiReader.LerCaixa(Mega, Json(CaixaMega3094));
        var r = lido.Resultado;

        Assert.Equal(3094, r.Concurso);
        Assert.Equal(new DateOnly(2026, 12, 3), r.Data);
        Assert.Equal(new[] { 53, 9, 17, 22, 1, 28 }, Assert.Single(r.Extracoes));

        Assert.Equal(new[] { 1, 2, 3 }, r.Rateio.Select(f => f.Faixa));
        Assert.Equal(new int?[] { 6, 5, 4 }, r.Rateio.Select(f => f.Acertos));
        Assert.All(r.Rateio, f => Assert.Equal(1, f.Sorteio));
        Assert.Equal(98, r.Rateio[1].Ganhadores);
        Assert.Equal(20333.05m, r.Rateio[1].ValorPremio);

        Assert.Equal(new ProximoApi(3095, new DateOnly(2026, 12, 6), 130_000_000m, true), lido.Proximo);
    }

    [Fact]
    public void Premios_por_acertos_ignoram_faixas_sem_ganhadores()
    {
        var r = RespostaApiReader.LerCaixa(Mega, Json(CaixaMega3094)).Resultado;
        var oficial = new ConcursoOficial(r.Concurso, r.Data, r.Extracoes.Select(e => (System.Collections.Generic.IReadOnlyList<int>)e).ToList()) { Rateio = r.Rateio };

        var premios = oficial.PremiosPorAcertos();

        Assert.Equal(2, premios.Count);
        Assert.Equal(20333.05m, premios[5]);
        Assert.Equal(495.23m, premios[4]);
    }

    [Fact]
    public void Caixa_dupla_sena_separa_os_dois_sorteios_e_as_faixas_de_cada_um()
    {
        const string json = """
            {
              "acumulado": true, "dataApuracao": "04/12/2026", "numero": 3040,
              "dezenasSorteadasOrdemSorteio": ["07","43","28","01","32","40","37","31","42","14","50","08"],
              "listaDezenas": ["01","07","28","32","40","43"],
              "listaDezenasSegundoSorteio": ["08","14","31","37","42","50"],
              "listaRateioPremio": [
                { "descricaoFaixa": "6 acertos", "faixa": 1, "numeroDeGanhadores": 0, "valorPremio": 0.0 },
                { "descricaoFaixa": "5 acertos", "faixa": 2, "numeroDeGanhadores": 22, "valorPremio": 7311.04 },
                { "descricaoFaixa": "4 acertos", "faixa": 3, "numeroDeGanhadores": 1135, "valorPremio": 161.95 },
                { "descricaoFaixa": "3 acertos", "faixa": 4, "numeroDeGanhadores": 25056, "valorPremio": 3.66 },
                { "descricaoFaixa": "6 acertos", "faixa": 5, "numeroDeGanhadores": 0, "valorPremio": 0.0 },
                { "descricaoFaixa": "5 acertos", "faixa": 6, "numeroDeGanhadores": 29, "valorPremio": 4991.68 },
                { "descricaoFaixa": "4 acertos", "faixa": 7, "numeroDeGanhadores": 1531, "valorPremio": 120.06 },
                { "descricaoFaixa": "3 acertos", "faixa": 8, "numeroDeGanhadores": 27921, "valorPremio": 3.29 }
              ],
              "numeroConcursoProximo": 3041, "dataProximoConcurso": "07/12/2026", "valorEstimadoProximoConcurso": 2700000.0
            }
            """;

        var r = RespostaApiReader.LerCaixa(Dupla, Json(json)).Resultado;

        Assert.Equal(2, r.Extracoes.Count);
        Assert.Equal(new[] { 7, 43, 28, 1, 32, 40 }, r.Extracoes[0]);
        Assert.Equal(new[] { 37, 31, 42, 14, 50, 8 }, r.Extracoes[1]);
        Assert.Equal(new[] { 1, 1, 1, 1, 2, 2, 2, 2 }, r.Rateio.Select(f => f.Sorteio));
        Assert.Equal(7311.04m, r.Rateio.Single(f => f.Sorteio == 1 && f.Acertos == 5).ValorPremio);
        Assert.Equal(4991.68m, r.Rateio.Single(f => f.Sorteio == 2 && f.Acertos == 5).ValorPremio);
    }

    [Fact]
    public void Faixa_especial_fica_sem_acertos()
    {
        const string json = """
            {
              "numero": 2476, "dataApuracao": "04/12/2026", "acumulado": true,
              "dezenasSorteadasOrdemSorteio": ["59","06","25","53","34","69","29"],
              "listaDezenas": ["06","25","29","34","53","59","69"],
              "listaRateioPremio": [
                { "descricaoFaixa": "7 acertos", "faixa": 1, "numeroDeGanhadores": 0, "valorPremio": 0.0 },
                { "descricaoFaixa": "3 acertos", "faixa": 5, "numeroDeGanhadores": 35376, "valorPremio": 3.5 },
                { "descricaoFaixa": "Time do Coração", "faixa": 6, "numeroDeGanhadores": 16654, "valorPremio": 8.5 }
              ]
            }
            """;

        var lido = RespostaApiReader.LerCaixa(Timemania, Json(json));

        Assert.Null(lido.Resultado.Rateio.Single(f => f.Faixa == 6).Acertos);
        Assert.Equal("Time do Coração", lido.Resultado.Rateio.Single(f => f.Faixa == 6).Descricao);
        Assert.Null(lido.Proximo);
    }

    [Fact]
    public void Sem_a_ordem_do_sorteio_usa_as_dezenas_em_ordem_crescente()
    {
        const string json = """{ "numero": 10, "dezenasSorteadasOrdemSorteio": [], "listaDezenas": ["01","09","17","22","28","53"] }""";

        var r = RespostaApiReader.LerCaixa(Mega, Json(json)).Resultado;

        Assert.Equal(new[] { 1, 9, 17, 22, 28, 53 }, r.Extracoes[0]);
        Assert.Null(r.Data);
        Assert.Empty(r.Rateio);
    }

    [Theory]
    [InlineData("""{ "numero": 10, "listaDezenas": ["01","09","17","22","28"] }""")]
    [InlineData("""{ "numero": 10, "listaDezenas": ["01","09","17","22","28","61"] }""")]
    [InlineData("""{ "numero": 10, "listaDezenas": ["01","09","17","22","28","28"] }""")]
    [InlineData("""{ "listaDezenas": ["01","09","17","22","28","53"] }""")]
    public void Resposta_fora_das_regras_da_modalidade_e_recusada(string json)
    {
        Assert.Throws<FormatException>(() => RespostaApiReader.LerCaixa(Mega, Json(json)));
    }

    [Fact]
    public void Bola_a_mais_na_ordem_do_sorteio_fica_de_fora()
    {
        // Como a Caixa publica o concurso 1307 da Timemania (resultado: 11 17 26 29 32 40 70).
        const string json = """
            { "numero": 1307, "dataApuracao": "19/03/2019",
              "dezenasSorteadasOrdemSorteio": ["70","32","26","29","40","17","11","54"],
              "listaDezenas": ["11","17","26","29","32","40","54","70"] }
            """;

        var r = RespostaApiReader.LerCaixa(Timemania, Json(json)).Resultado;

        Assert.Equal(new[] { 70, 32, 26, 29, 40, 17, 11 }, r.Extracoes[0]);
    }

    [Fact]
    public void Loterias_api_le_os_mesmos_dados_com_outros_nomes_de_campo()
    {
        const string json = """
            {"loteria":"megasena","concurso":3094,"data":"03/12/2026","dezenasOrdemSorteio":["53","09","17","22","01","28"],
             "dezenas":["01","09","17","22","28","53"],
             "premiacoes":[{"descricao":"6 acertos","faixa":1,"ganhadores":0,"valorPremio":0.0},
                           {"descricao":"5 acertos","faixa":2,"ganhadores":98,"valorPremio":20333.05},
                           {"descricao":"4 acertos","faixa":3,"ganhadores":5748,"valorPremio":495.23}],
             "acumulou":true,"proximoConcurso":3095,"dataProximoConcurso":"06/12/2026","valorEstimadoProximoConcurso":1.3E8}
            """;

        var api = RespostaApiReader.LerLoteriasApi(Mega, Json(json));
        var caixa = RespostaApiReader.LerCaixa(Mega, Json(CaixaMega3094));

        Assert.Equal(caixa.Resultado.Concurso, api.Resultado.Concurso);
        Assert.Equal(caixa.Resultado.Data, api.Resultado.Data);
        Assert.Equal(caixa.Resultado.Extracoes[0], api.Resultado.Extracoes[0]);
        Assert.Equal(caixa.Resultado.Rateio, api.Resultado.Rateio);
        Assert.Equal(caixa.Proximo, api.Proximo);
    }

    [Fact]
    public void Dupla_sena_antiga_com_uma_faixa_de_sena_por_sorteio()
    {
        // Layout dos primeiros concursos: sena do 1º sorteio, sena do 2º, quina, quadra.
        const string json = """
            {"concurso":5,"data":"20/11/2001","dezenasOrdemSorteio":["01","02","03","04","05","06","07","08","09","10","11","12"],
             "premiacoes":[{"descricao":"6 acertos","faixa":1,"ganhadores":0,"valorPremio":0},
                           {"descricao":"6 acertos","faixa":2,"ganhadores":1,"valorPremio":100000},
                           {"descricao":"5 acertos","faixa":3,"ganhadores":10,"valorPremio":1000},
                           {"descricao":"4 acertos","faixa":4,"ganhadores":100,"valorPremio":10}]}
            """;

        var r = RespostaApiReader.LerLoteriasApi(Dupla, Json(json)).Resultado;

        Assert.Equal(new[] { 1, 2, 1, 1 }, r.Rateio.Select(f => f.Sorteio));
    }
}
