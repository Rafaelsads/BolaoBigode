using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Conferencia;
using BolaoVille.ViewModels;
using Microsoft.Extensions.Options;

namespace BolaoVille.Tests;

/// <summary>Página pública do participante: o prêmio de cada concurso e os totais.</summary>
public class ParticipanteViewModelTests
{
    private static readonly ConcursoService Servico = new(new ConferenciaService(Options.Create(new PremiacaoOptions())));

    private static readonly IReadOnlyDictionary<string, ConcursoOficial> SemOficiais = new Dictionary<string, ConcursoOficial>();
    private static readonly IReadOnlySet<string> NenhumPago = new HashSet<string>();
    private static readonly IReadOnlyDictionary<string, CreditoDoParticipante> SemCreditos = new Dictionary<string, CreditoDoParticipante>();

    /// <summary>
    /// Ana com R$ 30 e Bruno com R$ 20 (R$ 50, sem margem): Ana fica com
    /// 30 × 85 ÷ 50 = 51% do prêmio. Um jogo com a quadra de 1 a 6.
    /// </summary>
    private static Concurso NovoConcurso(string id, SituacaoConcurso situacao, decimal premio = 1_000m, string? resultado = null) => new()
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        NumeroConcurso = 2950,
        DataSorteio = new DateOnly(2026, 12, 10),
        Situacao = situacao,
        Premio = premio,
        ValorPorJogo = 6m,
        ApostasEfetivadas = 1,
        Resultado = resultado,
        Jogos = new List<string> { "1,2,3,4,10,11" },
        Participantes = new List<ParticipanteConcurso>
        {
            new() { Nome = "Ana Exemplo", Apostado = 30m, ValorPix = 30m },
            new() { Nome = "Bruno Teste", Apostado = 20m, ValorPix = 20m }
        }
    };

    private static ParticipanteViewModel Pagina(string nome, IReadOnlyList<Concurso> concursos,
        IReadOnlyDictionary<string, ConcursoOficial>? oficiais = null, IReadOnlySet<string>? pagos = null,
        IReadOnlyDictionary<string, CreditoDoParticipante>? creditos = null) =>
        ParticipanteViewModel.Criar(nome, concursos, Servico, oficiais ?? SemOficiais, pagos ?? NenhumPago, creditos ?? SemCreditos);

    [Fact]
    public void Em_andamento_mostra_a_parte_no_premio_estimado()
    {
        var linha = Assert.Single(Pagina("Ana Exemplo", new[] { NovoConcurso("aberto", SituacaoConcurso.Arrecadando) }).Concursos);

        Assert.Equal(OrigemPremio.Estimado, linha.Origem);
        Assert.Equal(51m, linha.Percentual);
        Assert.Equal(510m, linha.Premio);
        Assert.False(linha.PremioRealizado);
    }

    [Fact]
    public void Encerrado_com_premio_lancado_mostra_o_creditado_e_o_fundo_de_reserva()
    {
        var concurso = NovoConcurso("pago", SituacaoConcurso.Encerrado, resultado: "1,2,3,4,5,6");
        var pagina = Pagina("Ana Exemplo", new[] { concurso }, pagos: new HashSet<string> { "pago" },
            creditos: new Dictionary<string, CreditoDoParticipante> { ["pago"] = new(433.5m, 51m) });

        var linha = Assert.Single(pagina.Concursos);
        Assert.Equal((OrigemPremio.Creditado, 433.5m, 51m), (linha.Origem, linha.Premio, linha.Reserva));
        Assert.Equal(484.5m, pagina.TotalPremios);
    }

    [Fact]
    public void Premio_lancado_sem_lancamento_do_participante_e_zero()
    {
        var concurso = NovoConcurso("pago", SituacaoConcurso.Encerrado, resultado: "1,2,3,4,5,6");

        var linha = Assert.Single(Pagina("Bruno Teste", new[] { concurso }, pagos: new HashSet<string> { "pago" }).Concursos);

        Assert.Equal((OrigemPremio.Creditado, 0m, 0m), (linha.Origem, linha.Premio, linha.Reserva));
    }

    [Fact]
    public void Encerrado_sem_lancamento_mostra_a_parte_no_que_os_jogos_ganharam_truncada_no_centavo()
    {
        // Prêmio informado ainda é a estimativa da Caixa: vale o que os jogos ganharam (quadra de R$ 1.000,01).
        var concurso = NovoConcurso("antigo", SituacaoConcurso.Encerrado, premio: 50_000_000m, resultado: "1,2,3,4,5,6");
        concurso.PremiosFaixa = new Dictionary<int, decimal> { [4] = 1_000.01m };

        var linha = Assert.Single(Pagina("Ana Exemplo", new[] { concurso }).Concursos);

        // 1.000,01 × 51% = 510,0051: fica 510,00, como no lançamento nas carteiras.
        Assert.Equal((OrigemPremio.Ganho, 510m), (linha.Origem, linha.Premio));
        Assert.True(linha.PremioRealizado);
    }

    [Fact]
    public void Faixa_premiada_sem_valor_fica_a_confirmar()
    {
        var concurso = NovoConcurso("sem-rateio", SituacaoConcurso.Encerrado, resultado: "1,2,3,4,5,6");

        var linha = Assert.Single(Pagina("Ana Exemplo", new[] { concurso }).Concursos);

        Assert.Equal((OrigemPremio.AConfirmar, 0m), (linha.Origem, linha.Premio));
    }

    [Fact]
    public void Encerrado_sem_resultado_fica_sem_conferencia()
    {
        var linha = Assert.Single(Pagina("Ana Exemplo", new[] { NovoConcurso("sem-resultado", SituacaoConcurso.Encerrado) }).Concursos);

        Assert.Equal((OrigemPremio.SemConferencia, 0m), (linha.Origem, linha.Premio));
        Assert.False(linha.PremioRealizado);
    }

    [Fact]
    public void Sem_resultado_digitado_vale_o_resultado_e_o_rateio_oficiais()
    {
        var concurso = NovoConcurso("oficial", SituacaoConcurso.Encerrado);
        var oficial = new ConcursoOficial(2950, new DateOnly(2026, 12, 10), new[] { new[] { 6, 5, 4, 3, 2, 1 } })
        {
            Rateio = new[] { new RateioOficial(3, "Quadra", 4, 1, 3_000, 800m) }
        };

        var linha = Assert.Single(Pagina("Ana Exemplo", new[] { concurso },
            new Dictionary<string, ConcursoOficial> { ["oficial"] = oficial }).Concursos);

        Assert.Equal((OrigemPremio.Ganho, 408m), (linha.Origem, linha.Premio));
    }

    [Fact]
    public void Nome_vale_sem_acentos_e_maiusculas_e_a_pagina_mostra_o_do_cadastro()
    {
        var aberto = NovoConcurso("aberto", SituacaoConcurso.Arrecadando);
        var outro = NovoConcurso("outro", SituacaoConcurso.Arrecadando);
        outro.Participantes.RemoveAll(p => p.Nome == "Ana Exemplo");

        var pagina = Pagina("  ÂNA   exemplo ", new[] { aberto, outro });

        Assert.Equal("Ana Exemplo", pagina.Nome);
        Assert.Equal("aberto", Assert.Single(pagina.Concursos).Concurso.Id);
    }

    [Fact]
    public void Totais_somam_o_apostado_e_deixam_os_premios_estimados_de_fora()
    {
        var aberto = NovoConcurso("aberto", SituacaoConcurso.Arrecadando);
        aberto.Participantes[0].SaldoEmConta = 5m;
        var encerrado = NovoConcurso("encerrado", SituacaoConcurso.Encerrado, resultado: "1,2,3,4,5,6");
        encerrado.PremiosFaixa = new Dictionary<int, decimal> { [4] = 100m };

        var pagina = Pagina("Ana Exemplo", new[] { aberto, encerrado });

        Assert.Equal(new[] { "aberto", "encerrado" }, pagina.Concursos.Select(c => c.Concurso.Id));
        Assert.Equal(60m, pagina.TotalApostado);
        Assert.Equal(5m, pagina.TotalSaldoEmConta);

        // Ana tem R$ 35 de R$ 55 no aberto: 54,09% de R$ 1.000 é estimado e não entra. No encerrado, 51% de R$ 100.
        Assert.Equal(51m, pagina.TotalPremios);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("  an  ", false)]
    [InlineData("a n", false)]
    [InlineData("ana", true)]
    [InlineData("a n a", true)]
    [InlineData("Zé 1", true)]
    public void Busca_pede_pelo_menos_tres_letras_sem_contar_espacos(string? termo, bool pode)
    {
        Assert.Equal(pode, BuscaParticipanteViewModel.PodeProcurar(termo));
    }
}
