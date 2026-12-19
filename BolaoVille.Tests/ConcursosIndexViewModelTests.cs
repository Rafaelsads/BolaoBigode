using System;
using System.Linq;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.ViewModels;

namespace BolaoVille.Tests;

/// <summary>Filtros da lista pública de concursos.</summary>
public class ConcursosIndexViewModelTests
{
    private static readonly Concurso[] Todos =
    {
        new() { Id = "mega-27", Loteria = TipoConcurso.MegaSena, Situacao = SituacaoConcurso.Arrecadando, DataSorteio = new DateOnly(2027, 1, 10) },
        new() { Id = "quina-26", Loteria = TipoConcurso.Quina, Situacao = SituacaoConcurso.Encerrado, DataSorteio = new DateOnly(2026, 12, 1) },
        new() { Id = "mega-25", Loteria = TipoConcurso.MegaSena, Situacao = SituacaoConcurso.Encerrado, DataSorteio = new DateOnly(2025, 12, 31) },
        new() { Id = "sem-data", Loteria = TipoConcurso.LotoFacil, Situacao = SituacaoConcurso.Apostado }
    };

    [Fact]
    public void Sem_filtro_mostra_todos_e_as_opcoes_vem_dos_concursos()
    {
        var modelo = ConcursosIndexViewModel.Criar(Todos, null, null, null);

        Assert.False(modelo.Filtrado);
        Assert.Equal(4, modelo.Concursos.Count);
        Assert.Equal(new[] { TipoConcurso.LotoFacil, TipoConcurso.MegaSena, TipoConcurso.Quina }, modelo.Modalidades);
        Assert.Equal(new[] { 2027, 2026, 2025 }, modelo.Anos);
    }

    [Theory]
    [InlineData(TipoConcurso.MegaSena, null, null, "mega-27,mega-25")]
    [InlineData(null, SituacaoConcurso.Encerrado, null, "quina-26,mega-25")]
    [InlineData(TipoConcurso.MegaSena, SituacaoConcurso.Encerrado, null, "mega-25")]
    [InlineData(null, null, 2026, "quina-26")]
    [InlineData(TipoConcurso.Quina, null, 2027, "")]
    public void Filtros_se_somam(TipoConcurso? loteria, SituacaoConcurso? situacao, int? ano, string esperados)
    {
        var modelo = ConcursosIndexViewModel.Criar(Todos, loteria, situacao, ano);

        Assert.True(modelo.Filtrado);
        Assert.Equal(4, modelo.Total);
        Assert.Equal(esperados, string.Join(",", modelo.Concursos.Select(c => c.Id)));
    }
}
