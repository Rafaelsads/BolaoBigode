using System.Collections.Generic;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;

namespace BolaoVille.Tests;

/// <summary>Total aplicado em jogos: as apostas digitadas e as dos jogos pagos na Caixa.</summary>
public class ApostasConsideradasTests
{
    /// <summary>Um jogo de 7 dezenas (7 apostas) e um de 6 (1 aposta): 8 apostas pagas.</summary>
    private static Concurso Concurso(SituacaoConcurso situacao, int efetivadas) => new()
    {
        Loteria = TipoConcurso.MegaSena,
        Situacao = situacao,
        ValorPorJogo = 6m,
        ApostasEfetivadas = efetivadas,
        Jogos = new List<string> { "1,2,3,4,5,6,7", "10,20,30,40,50,60" }
    };

    [Theory]
    [InlineData(SituacaoConcurso.Arrecadando, 0, 8)]
    [InlineData(SituacaoConcurso.Apostado, 3, 8)]
    [InlineData(SituacaoConcurso.Apostado, 20, 20)]
    [InlineData(SituacaoConcurso.Encerrado, 0, 8)]
    [InlineData(SituacaoConcurso.Encerrado, 3, 3)]
    public void Em_andamento_vale_o_maior_e_encerrado_vale_o_digitado(SituacaoConcurso situacao, int efetivadas, long consideradas)
    {
        var concurso = Concurso(situacao, efetivadas);

        Assert.Equal(8, concurso.ApostasNosJogos);
        Assert.Equal(consideradas, concurso.ApostasConsideradas);
        Assert.Equal(consideradas * 6m, concurso.TotalAplicado);
    }

    [Fact]
    public void Sem_jogos_vale_o_digitado_e_os_jogos_pagos_diminuem_o_a_realizar()
    {
        var concurso = Concurso(SituacaoConcurso.Arrecadando, 0);
        concurso.Participantes.Add(new ParticipanteConcurso { Nome = "Ana Exemplo", ValorApostado = 60m });

        Assert.Equal(48m, concurso.TotalAplicado);
        Assert.Equal(12m, concurso.ARealizar);

        concurso.Jogos.Clear();
        concurso.ApostasEfetivadas = 4;
        Assert.Equal(24m, concurso.TotalAplicado);
    }
}
