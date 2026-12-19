using System;
using BolaoVille.Domain.Bolao;

namespace BolaoVille.Tests;

/// <summary>Cláusula 14 do contrato: 30 dias para reclamações, contados da data do sorteio.</summary>
public class PrazoReclamacoesTests
{
    [Fact]
    public void Prazo_vai_ate_30_dias_depois_do_sorteio()
    {
        var concurso = new Concurso { DataSorteio = new DateOnly(2026, 12, 1), Situacao = SituacaoConcurso.Encerrado };

        Assert.Equal(new DateOnly(2026, 12, 31), concurso.PrazoReclamacoes);
        Assert.False(concurso.ValoresAceitos(new DateOnly(2026, 12, 1)));
        Assert.False(concurso.ValoresAceitos(new DateOnly(2026, 12, 31)));
        Assert.True(concurso.ValoresAceitos(new DateOnly(2027, 1, 1)));
    }

    [Theory]
    [InlineData(SituacaoConcurso.Arrecadando)]
    [InlineData(SituacaoConcurso.Apostado)]
    public void Antes_de_encerrar_o_concurso_nao_corre_prazo(SituacaoConcurso situacao)
    {
        var concurso = new Concurso { DataSorteio = new DateOnly(2026, 12, 1), Situacao = situacao };

        Assert.Null(concurso.PrazoReclamacoes);
        Assert.False(concurso.ValoresAceitos(new DateOnly(2027, 6, 1)));
    }

    [Fact]
    public void Sem_a_data_do_sorteio_nao_ha_prazo()
    {
        var concurso = new Concurso { Situacao = SituacaoConcurso.Encerrado };

        Assert.Null(concurso.PrazoReclamacoes);
        Assert.False(concurso.ValoresAceitos(new DateOnly(2027, 6, 1)));
    }
}
