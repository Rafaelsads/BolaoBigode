using System;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BolaoVille.Tests;

/// <summary>Jogos favoritos de cada modalidade no banco.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class JogoFavoritoRepositoryTests
{
    private readonly PostgresFixture _banco;

    public JogoFavoritoRepositoryTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    private T Favoritos<T>(Func<JogoFavoritoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new JogoFavoritoRepository(db));
    }

    [Fact]
    public void Cadastra_por_modalidade_na_ordem_e_sem_repetir()
    {
        Assert.Equal(new ResultadoFavoritos(2, 1), Favoritos(r => r.Adicionar(TipoConcurso.MegaSena, new[] { "7,8,9,10,11,12", "6,5,4,3,2,1", "1,2,3,4,5,6" })));
        Assert.Equal(new ResultadoFavoritos(0, 1), Favoritos(r => r.Adicionar(TipoConcurso.MegaSena, new[] { "12,11,10,9,8,7" })));
        // O mesmo jogo pode ser favorito em outra modalidade.
        Assert.Equal(new ResultadoFavoritos(1, 0), Favoritos(r => r.Adicionar(TipoConcurso.DuplaSena, new[] { "1,2,3,4,5,6" })));

        Assert.Equal(new[] { "7,8,9,10,11,12", "1,2,3,4,5,6" }, Favoritos(r => r.Listar(TipoConcurso.MegaSena)).Select(f => f.Texto));
        var totais = Favoritos(r => r.ContarPorLoteria());
        Assert.Equal(2, totais.Count);
        Assert.Equal(2, totais[TipoConcurso.MegaSena]);
    }

    [Fact]
    public void Exclui_um_ou_todos_da_modalidade()
    {
        Favoritos(r => r.Adicionar(TipoConcurso.MegaSena, new[] { "1,2,3,4,5,6", "7,8,9,10,11,12", "1,2,3,4,5,7" }));
        Favoritos(r => r.Adicionar(TipoConcurso.Quina, new[] { "1,2,3,4,5" }));
        var id = Favoritos(r => r.Listar(TipoConcurso.MegaSena))[0].Id;

        Assert.Equal("1,2,3,4,5,6", Favoritos(r => r.Excluir(id)).Texto);
        Assert.Null(Favoritos(r => r.Excluir(id)));
        Assert.Equal(2, Favoritos(r => r.ExcluirTodos(TipoConcurso.MegaSena)));
        Assert.Empty(Favoritos(r => r.Listar(TipoConcurso.MegaSena)));
        Assert.Single(Favoritos(r => r.Listar(TipoConcurso.Quina)));
    }

    [Fact]
    public void Lista_acima_do_limite_e_recusada_inteira()
    {
        var jogos = Enumerable.Range(0, JogoFavoritoRepository.MaximoPorLoteria + 1)
            .Select(i => $"1,2,3,{4 + i / 40},{45 + i % 40}").ToArray();

        Assert.Throws<InvalidOperationException>(() => Favoritos(r => r.Adicionar(TipoConcurso.Quina, jogos)));
        Assert.Empty(Favoritos(r => r.Listar(TipoConcurso.Quina)));
    }

    [Fact]
    public void Migracao_cria_a_tabela_com_os_oito_favoritos_da_mega_sena()
    {
        using var db = _banco.CriarContexto();
        var migrador = db.GetService<IMigrator>();
        migrador.Migrate("20261227175716_RemoverJogoDosAnimais");
        migrador.Migrate();

        Assert.Equal(
            new[]
            {
                "1,4,22,34,47,51", "3,5,12,18,25,38", "4,12,17,27,33,40", "10,11,24,38,39,41",
                "1,3,8,25,53,55", "3,15,25,36,41,47", "1,5,10,18,23,55", "7,14,25,33,49,56"
            },
            Favoritos(r => r.Listar(TipoConcurso.MegaSena)).Select(f => f.Texto));
    }
}
