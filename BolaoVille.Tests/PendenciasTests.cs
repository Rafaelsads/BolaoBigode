using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Conferencia;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Conferencia;
using Microsoft.Extensions.Options;

namespace BolaoVille.Tests;

/// <summary>Painel "O que falta fazer" da administração.</summary>
public class PendenciasTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 19);

    private static readonly ConcursoService Servico = new(new ConferenciaService(Options.Create(new PremiacaoOptions())));

    [Fact]
    public void Concurso_em_dia_nao_tem_avisos()
    {
        Assert.Empty(Textos(EmAndamento()));
    }

    [Theory]
    [InlineData(75, "Falta apostar R$ 15,00 do arrecadado (dá para 2 jogos de R$ 6,00).")]
    [InlineData(66, "Falta apostar R$ 6,00 do arrecadado (dá para 1 jogo de R$ 6,00).")]
    [InlineData(63, "Falta apostar R$ 3,00 do arrecadado (menos que um jogo de R$ 6,00).")]
    [InlineData(50, "Os jogos passam do arrecadado em R$ 10,00: é a margem, disponível para quem entrar de última hora. O que sobrar, assuma antes de encerrar: credite o valor na sua carteira de participante e vincule-se ao concurso.")]
    public void Valor_que_nao_virou_jogo_e_a_margem(decimal apostado, string aviso)
    {
        // 10 apostas de R$ 6,00 = R$ 60,00 em jogos.
        Assert.Equal(new[] { aviso }, Textos(EmAndamento(apostado)));
    }

    [Fact]
    public void Jogos_da_fila_ainda_nao_pagos()
    {
        var concurso = EmAndamento();
        concurso.Fila.Add(new JogoFila { Dezenas = "1,2,3,4,5,6", Pago = true });
        concurso.Fila.Add(new JogoFila { Dezenas = "7,8,9,10,11,12" });

        Assert.Equal(new[] { "1 jogo da fila ainda não foi pago na Caixa." }, Textos(concurso));

        concurso.Fila.Add(new JogoFila { Dezenas = "13,14,15,16,17,18" });

        Assert.Equal(new[] { "2 jogos da fila ainda não foram pagos na Caixa." }, Textos(concurso));
    }

    [Fact]
    public void Comprovantes_contam_as_apostas_simples_de_cada_jogo()
    {
        // Mega-Sena: um jogo de 7 dezenas vale 7 apostas simples.
        var concurso = EmAndamento(72m, 12, "1,2,3,4,5,6,7", "10,11,12,13,14,15");

        Assert.Equal(8, Pendencias.ApostasNosJogos(concurso));
        Assert.Equal(new[] { "Faltam comprovantes de 4 apostas: 12 apostas efetivadas e 8 nos PDFs enviados." }, Textos(concurso));

        concurso.Jogos.Add("20,21,22,23,24,25,26");

        Assert.Equal(15, Pendencias.ApostasNosJogos(concurso));
        Assert.Contains("Os PDFs enviados têm 15 apostas, e as apostas efetivadas são 12: atualize as apostas efetivadas.", Textos(concurso));
    }

    [Fact]
    public void Lotofacil_de_16_dezenas_vale_16_apostas()
    {
        var concurso = EmAndamento(60m, 10, "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16");
        concurso.Loteria = TipoConcurso.LotoFacil;

        Assert.Equal(16, Pendencias.ApostasNosJogos(concurso));
    }

    [Fact]
    public void Sorteio_ja_realizado_pede_para_encerrar()
    {
        var concurso = EmAndamento();
        concurso.DataSorteio = Hoje;

        Assert.Empty(Textos(concurso));

        concurso.DataSorteio = Hoje.AddDays(-1);

        Assert.Equal(new[] { "O sorteio foi em 18/12/2026: informe o resultado e encerre o concurso." }, Textos(concurso));

        var oficial = new ConcursoOficial(3000, Hoje.AddDays(-1), new[] { new[] { 4, 10, 28, 34, 49, 59 } });

        Assert.Equal(new[] { "O resultado da Caixa já saiu (sorteio de 18/12/2026): confira o resultado e encerre o concurso." },
            Textos(concurso, Contexto() with { Oficial = oficial }));
    }

    [Fact]
    public void Participante_acima_do_limite_e_o_administrador_isento()
    {
        var concurso = EmAndamento(apostado: 0m);
        concurso.Participantes.Clear();
        concurso.Participantes.Add(new ParticipanteConcurso { Nome = "Bia Modelo", ValorApostado = 10m });
        concurso.Participantes.Add(new ParticipanteConcurso { Nome = "Ana Exemplo", ValorApostado = 450m });
        concurso.Participantes.Add(new ParticipanteConcurso { Nome = "Caio Admin", ValorApostado = 900m, Administrador = true });

        Assert.Contains("1 participante passa do limite de R$ 400,00: Ana Exemplo (R$ 50,00 acima).", Textos(concurso));
        Assert.DoesNotContain(Textos(concurso, Contexto() with { LimiteAporte = 0m }), t => t.Contains("limite", StringComparison.Ordinal));
    }

    [Fact]
    public void Encerrado_antes_da_carteira_fica_de_fora()
    {
        var concurso = Encerrado(premio: 1_200m, jogo: "1,2,3,4,70");
        concurso.LancaNaCarteira = false;
        concurso.Resultado = null;

        Assert.False(Pendencias.Avalia(concurso));
        Assert.Empty(Textos(concurso));
    }

    [Fact]
    public void Encerrado_sem_resultado()
    {
        var concurso = Encerrado(premio: 1_200m, jogo: "1,2,3,4,70");
        concurso.Resultado = null;

        Assert.Equal(new[] { "Encerrado sem o resultado: informe as dezenas sorteadas para conferir os jogos." }, Textos(concurso));
    }

    [Theory]
    [InlineData(1_200, "1,2,3,4,70", "Os jogos ganharam R$ 1.200,00: lance o pagamento do prêmio nas carteiras.")]
    [InlineData(600_000_000, "1,2,3,4,70",
        "Os jogos ganharam R$ 1.200,00: troque o prêmio estimado pelo valor recebido e lance o pagamento nas carteiras.")]
    [InlineData(1_200, "1,60,61,62,63", null)]
    public void Premio_ganho_e_ainda_nao_lancado(decimal premio, string jogo, string? aviso)
    {
        var concurso = Encerrado(premio, jogo);

        Assert.Equal(aviso == null ? Array.Empty<string>() : new[] { aviso }, Textos(concurso, ContextoEncerrado(concurso)));
        Assert.Empty(Textos(concurso, ContextoEncerrado(concurso) with { PremioPago = true }));
    }

    [Fact]
    public void Faixa_premiada_sem_valor()
    {
        var concurso = Encerrado(premio: 0m, jogo: "1,2,3,4,70");
        concurso.PremiosFaixa.Clear();

        Assert.Equal(new[] { "Há jogos premiados em faixa sem valor: informe o prêmio por faixa e lance o pagamento nas carteiras." },
            Textos(concurso, ContextoEncerrado(concurso)));
    }

    [Fact]
    public void Fundo_de_reserva_liberado_depois_do_prazo()
    {
        var concurso = Encerrado(premio: 1_000m, jogo: "1,60,61,62,63");
        concurso.DataSorteio = new DateOnly(2026, 10, 1);
        var pago = Contexto() with { PremioPago = true };

        Assert.Equal(new[] { "O prazo para reclamações acabou em 31/10/2026: distribua o fundo de reserva de R$ 100,00 nas carteiras." },
            Textos(concurso, pago));
        Assert.Empty(Textos(concurso, pago with { ReservaDistribuida = true }));
        Assert.Empty(Textos(concurso, Contexto()));

        // Dentro do prazo para reclamações (até 31/12/2026).
        concurso.DataSorteio = new DateOnly(2026, 12, 1);

        Assert.Empty(Textos(concurso, pago));
    }

    // ------------------------------------------------------------------

    /// <summary>Mega-Sena com 10 apostas de R$ 6,00, arrecadando, sorteio daqui a alguns dias.</summary>
    private static Concurso EmAndamento(decimal apostado = 60m, int apostas = 10, params string[] jogos) => new()
    {
        Id = "mega-teste",
        Titulo = "Mega Teste",
        Loteria = TipoConcurso.MegaSena,
        NumeroConcurso = 3000,
        DataSorteio = Hoje.AddDays(4),
        Situacao = SituacaoConcurso.Arrecadando,
        ValorPorJogo = 6m,
        ApostasEfetivadas = apostas,
        LancaNaCarteira = true,
        Participantes = { new ParticipanteConcurso { Nome = "Ana Exemplo", ValorApostado = apostado } },
        Jogos = jogos.Length > 0
            ? jogos.ToList()
            : Enumerable.Range(1, apostas).Select(i => string.Join(",", Enumerable.Range(0, 6).Select(d => i + 10 * d))).ToList()
    };

    /// <summary>Quina encerrada com um jogo e o resultado 1, 2, 3, 4, 5 (a quadra vale R$ 1.200,00).</summary>
    private static Concurso Encerrado(decimal premio, string jogo) => new()
    {
        Id = "quina-teste",
        Titulo = "Quina Teste",
        Loteria = TipoConcurso.Quina,
        NumeroConcurso = 6000,
        DataSorteio = new DateOnly(2026, 12, 10),
        Situacao = SituacaoConcurso.Encerrado,
        Premio = premio,
        ValorPorJogo = 2.5m,
        ApostasEfetivadas = 1,
        LancaNaCarteira = true,
        Resultado = "1,2,3,4,5",
        PremiosFaixa = new Dictionary<int, decimal> { [2] = 4m, [3] = 60m, [4] = 1_200m, [5] = 9_000_000m },
        Participantes = { new ParticipanteConcurso { Nome = "Ana Exemplo", ValorApostado = 2.5m } },
        Jogos = new List<string> { jogo }
    };

    private static ContextoPendencias Contexto() => new(null, null, false, false, Hoje, LimiteAporte.DoContrato);

    private static ContextoPendencias ContextoEncerrado(Concurso concurso) =>
        Contexto() with { Conferencia = Servico.Conferir(concurso).Conferencia };

    private static string[] Textos(Concurso concurso, ContextoPendencias? contexto = null) =>
        Pendencias.Listar(concurso, contexto ?? Contexto())
            .Select(p => p.Texto.Replace('\u00A0', ' '))
            .ToArray();
}
