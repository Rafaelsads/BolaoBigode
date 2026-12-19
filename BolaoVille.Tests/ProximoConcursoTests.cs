using System;
using System.Globalization;
using BolaoVille.Domain.Loterias;
using BolaoVille.ViewModels;

namespace BolaoVille.Tests;

/// <summary>Próximo concurso ("jogo em aberto") nas telas.</summary>
public class ProximoConcursoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 6);

    private static ProximoConcurso Proximo(int numero, DateOnly? data) =>
        new(TipoConcurso.MegaSena, numero, data, 130_000_000m, true, numero - 1, DateTime.UtcNow);

    [Theory]
    [InlineData(3_200_000_000, "R$ 3,2 bilhões")]
    [InlineData(1_500_000_000, "R$ 1,5 bilhão")]
    [InlineData(1_000_000_000, "R$ 1 bilhão")]
    [InlineData(999_999_999, "R$ 1 bilhão")]
    [InlineData(999_499_999, "R$ 999 milhões")]
    [InlineData(130_000_000, "R$ 130 milhões")]
    [InlineData(3_200_000, "R$ 3,2 milhões")]
    [InlineData(2_000_000, "R$ 2 milhões")]
    [InlineData(1_500_000, "R$ 1,5 milhão")]
    [InlineData(999_999, "R$ 1 milhão")]
    [InlineData(600_000, "R$ 600 mil")]
    [InlineData(999_499, "R$ 999 mil")]
    [InlineData(1_200, "R$ 1,2 mil")]
    public void Estimativa_resumida_como_a_caixa_divulga(long valor, string esperado)
    {
        Assert.Equal(esperado, ProximoConcursoViewModel.Resumir(valor));
    }

    [Fact]
    public void Valor_pequeno_aparece_por_extenso()
    {
        Assert.Equal(850m.ToString("C", CultureInfo.GetCultureInfo("pt-BR")), ProximoConcursoViewModel.Resumir(850m));
    }

    [Fact]
    public void Proximo_vencido_ou_ja_sorteado_nao_aparece()
    {
        Assert.Null(ProximoConcursoViewModel.Criar(null, 3094, Hoje));
        Assert.Null(ProximoConcursoViewModel.Criar(Proximo(3095, Hoje), 3095, Hoje));
        Assert.Null(ProximoConcursoViewModel.Criar(Proximo(3095, Hoje.AddDays(-1)), 3094, Hoje));
    }

    [Fact]
    public void Data_do_sorteio_em_texto()
    {
        Assert.Equal("hoje", ProximoConcursoViewModel.Criar(Proximo(3095, Hoje), 3094, Hoje).DataTexto);
        Assert.Equal("amanhã", ProximoConcursoViewModel.Criar(Proximo(3095, Hoje.AddDays(1)), 3094, Hoje).DataTexto);
        Assert.Equal(new DateOnly(2026, 12, 12).ToString("ddd dd/MM", CultureInfo.GetCultureInfo("pt-BR")),
            ProximoConcursoViewModel.Criar(Proximo(3095, new DateOnly(2026, 12, 12)), 3094, Hoje).DataTexto);
        Assert.Null(ProximoConcursoViewModel.Criar(Proximo(3095, null), 3094, Hoje).DataTexto);
    }
}
