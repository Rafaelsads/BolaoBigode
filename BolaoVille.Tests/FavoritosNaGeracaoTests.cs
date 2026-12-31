using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Jogos;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Geracao;

namespace BolaoVille.Tests;

/// <summary>Jogos favoritos enviados junto com os gerados.</summary>
public class FavoritosNaGeracaoTests
{
    private static JogosCaixa Gerar(TipoConcurso tipo, int total, List<string> favoritos, string? usar = null, string? excluir = null) =>
        new GeradorJogos(new HistoricoArquivoRepository(Path.Combine(AppContext.BaseDirectory, "JogosAnteriores")), new Random(11))
            .Gerar(new JogosCaixa
            {
                TipoConcurso = tipo,
                TotalJogosEnviar = total,
                JogosFavoritos = favoritos,
                NumerosUsarNoJogoView = usar,
                NumerosIgnorarJogoView = excluir
            });

    /// <summary>Um favorito simples da modalidade, com dezenas espalhadas.</summary>
    private static string Favorito(Loteria l) => string.Join(",", Enumerable.Range(0, l.DezenasPorAposta)
        .Select(i => l.DezenaMinima + i * ((l.DezenaMaxima - l.DezenaMinima + 1) / l.DezenasPorAposta)));

    [Fact]
    public void Em_todas_as_modalidades_o_favorito_vai_primeiro_e_conta_no_total()
    {
        Assert.All(CatalogoLoterias.Todas, loteria =>
        {
            var favorito = Favorito(loteria);
            var resultado = Gerar(loteria.Tipo, 6, new List<string> { favorito });

            Assert.Equal(6, resultado.JogosDaSorte.Count);
            Assert.Equal(favorito, resultado.JogosDaSorte[0]);
            Assert.Single(resultado.JogosDaSorte, j => j == favorito);
            Assert.Equal(resultado.JogosDaSorte, resultado.JogosDaSorteExibir);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Total_menor_que_os_favoritos_envia_so_os_favoritos(int total)
    {
        var favoritos = new List<string> { "1,4,22,34,47,51", "3,5,12,18,25,38" };

        var resultado = Gerar(TipoConcurso.MegaSena, total, favoritos, excluir: "1,3");

        Assert.Equal(favoritos, resultado.JogosDaSorte);
        Assert.Equal(favoritos, resultado.JogosDaSorteExibir);
    }

    [Fact]
    public void Jogo_favorito_nunca_e_gerado_de_novo()
    {
        // Com 4 dezenas fixas só há 76 quintas dezenas possíveis; metade já é favorita.
        var favoritos = Enumerable.Range(41, 40).Where(n => n != 44).Select(n => $"3,14,25,36,{n}").ToList();

        var jogos = Gerar(TipoConcurso.Quina, favoritos.Count + 20, favoritos, usar: "3,14,25,36").JogosDaSorte;

        Assert.Equal(favoritos.Count + 20, jogos.Count);
        Assert.Equal(jogos.Count, jogos.Select(j => CombinacaoHelper.ObterChave(ListaNumeros.Ler(j))).Distinct().Count());
    }

    [Fact]
    public void Favoritos_digitados_aceitam_espaco_e_virgula_e_recusam_jogos_na_mesma_linha()
    {
        Assert.Equal(new[] { "1,4,22,34,47,51", "3,5,12,18,25,38" },
            ConcursoService.LerFavoritos(TipoConcurso.MegaSena, "01 04 22 34 47 51\r\n38,25,18,12,5,3"));

        var erro = Assert.Throws<InvalidOperationException>(() => ConcursoService.LerFavoritos(TipoConcurso.TimeMania,
            "01 02 03 04 05 06 07 08 09 10 11 12 13 14 15 16 17 18 19 20"));
        Assert.Contains("um jogo por linha", erro.Message);
    }

    [Fact]
    public void Script_avisa_quando_os_jogos_tem_quantidades_de_dezenas_diferentes()
    {
        Assert.True(ScriptCaixa.QuantidadesDiferentes(new[] { "1,2,3", "1,2,3,4" }));
        Assert.False(ScriptCaixa.QuantidadesDiferentes(new[] { "1,2,3", "4,5,6" }));
        Assert.False(ScriptCaixa.QuantidadesDiferentes(Array.Empty<string>()));
    }
}
