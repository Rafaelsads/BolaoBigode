using System.Collections.Generic;
using System.Linq;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Comprovantes;

namespace BolaoBigode.Tests;

/// <summary>
/// Páginas montadas com as posições observadas nos PDFs do "Detalhamento da
/// compra" das Loterias Online (dezenas à esquerda, coluna "Concurso" em x≈295,
/// linha do concurso centralizada no bloco da aposta). Jogos fictícios.
/// </summary>
public class LeitorComprovanteCaixaTests
{
    private const double ColunaDezenas = 56;
    private const double PassoDezena = 26.3;

    private sealed class Pagina
    {
        public List<PalavraPdf> Palavras { get; } = new();

        public Pagina Texto(double y, double x, string texto)
        {
            foreach (var parte in texto.Split(' '))
            {
                Palavras.Add(new PalavraPdf(parte, x, y));
                x += parte.Length * 5 + 5;
            }
            return this;
        }

        public Pagina Cabecalho(double y, string loteria) => Texto(y, 135, loteria)
            .Texto(y, 289, "Concurso").Texto(y, 361, "Situação da Aposta").Texto(y, 471, "Valor da Aposta");

        public Pagina Dezenas(double y, string dezenas)
        {
            var x = ColunaDezenas;
            foreach (var d in dezenas.Split(' '))
            {
                Palavras.Add(new PalavraPdf(d, x, y));
                x += PassoDezena;
            }
            return this;
        }

        public Pagina Concurso(double y, string concurso, string situacao = "Efetivada") =>
            Texto(y, 295, concurso).Texto(y, 380, situacao).Texto(y, 483, "R$ 6,00");
    }

    private static ComprovanteLido Ler(params Pagina[] paginas) =>
        LeitorComprovanteCaixa.Interpretar(paginas.Select(p => (IReadOnlyList<PalavraPdf>)p.Palavras).ToList());

    [Fact]
    public void Le_apostas_de_uma_linha_e_o_numero_da_compra()
    {
        var pagina = new Pagina()
            .Texto(341, 60, "N�mero da Compra: 466178977")
            .Cabecalho(210, "Mega-Sena")
            .Dezenas(176, "03 12 34 36 45 51").Concurso(176, "2978")
            .Dezenas(134, "05 21 23 46 48 53").Concurso(134, "2978")
            .Texto(90, 48, "Total da Compra: R$ 12,00");

        var lido = Ler(pagina);

        Assert.Equal("466178977", lido.NumeroCompra);
        Assert.Equal(new[] { "3,12,34,36,45,51", "5,21,23,46,48,53" }, lido.Apostas.Select(a => a.Texto));
        Assert.All(lido.Apostas, a =>
        {
            Assert.Equal(TipoConcurso.MegaSena, a.Loteria);
            Assert.Equal(2978, a.Concurso);
            Assert.True(a.Efetivada);
        });
    }

    [Fact]
    public void Junta_as_linhas_de_uma_aposta_com_muitas_dezenas()
    {
        // Lotofácil de 16 dezenas: 8 por linha, concurso no meio do bloco.
        // Duas apostas seguidas de 8 + 8 não podem virar uma só.
        var pagina = new Pagina()
            .Cabecalho(210, "Lotof�cil")
            .Dezenas(176, "01 02 05 06 08 09 11 12").Concurso(163, "3780")
            .Dezenas(150, "16 17 18 19 21 22 23 24")
            .Dezenas(108, "01 03 04 05 06 09 10 11").Concurso(95, "3780")
            .Dezenas(81, "13 15 16 19 20 22 24 25");

        var lido = Ler(pagina);

        Assert.Equal(2, lido.Apostas.Count);
        Assert.All(lido.Apostas, a => Assert.Equal(TipoConcurso.LotoFacil, a.Loteria));
        Assert.Equal("1,2,5,6,8,9,11,12,16,17,18,19,21,22,23,24", lido.Apostas[0].Texto);
        Assert.Equal("1,3,4,5,6,9,10,11,13,15,16,19,20,22,24,25", lido.Apostas[1].Texto);
    }

    [Fact]
    public void Aposta_cortada_na_quebra_de_pagina_vira_uma_so()
    {
        var pagina1 = new Pagina()
            .Cabecalho(210, "Lotof�cil")
            .Dezenas(176, "01 02 05 06 08 09 11 12").Concurso(163, "3780")
            .Dezenas(150, "16 17 18 19 21 22 23 24")
            .Dezenas(39, "01 02 03 04 06 07 08 09").Concurso(27, "3780");
        var pagina2 = new Pagina()
            .Concurso(812, "3780")
            .Dezenas(798, "11 13 14 16 17 18 19 25")
            .Texto(568, 48, "Total da Compra: R$ 112,00");

        var lido = Ler(pagina1, pagina2);

        Assert.Equal(2, lido.Apostas.Count);
        Assert.Equal("1,2,3,4,6,7,8,9,11,13,14,16,17,18,19,25", lido.Apostas[1].Texto);
    }

    [Fact]
    public void Linha_repetida_nas_duas_paginas_conta_uma_vez()
    {
        // O navegador imprime a linha cortada no fim de uma página e de novo no começo da outra.
        var pagina1 = new Pagina()
            .Cabecalho(210, "Lotof�cil")
            .Dezenas(92, "01 02 03 05 06 09 10 12").Concurso(79, "3780")
            .Dezenas(66, "13 16 18 20 21 22 23 25")
            .Dezenas(24, "03 05 06 07 08 12 13 14");
        var pagina2 = new Pagina()
            .Dezenas(809, "03 05 06 07 08 12 13 14").Concurso(796, "3780")
            .Dezenas(783, "15 16 17 18 19 20 21 25");

        var lido = Ler(pagina1, pagina2);

        Assert.Equal(2, lido.Apostas.Count);
        Assert.All(lido.Apostas, a => Assert.Equal(16, a.Dezenas.Count));
        Assert.Equal("3,5,6,7,8,12,13,14,15,16,17,18,19,20,21,25", lido.Apostas[1].Texto);
    }

    [Fact]
    public void Separa_as_modalidades_de_uma_compra_mista()
    {
        var pagina = new Pagina()
            .Cabecalho(500, "Quina")
            .Dezenas(466, "05 18 28 39 42").Concurso(466, "6172")
            .Cabecalho(400, "Mega-Sena")
            .Dezenas(366, "01 04 22 34 47 51").Concurso(366, "2575");

        var lido = Ler(pagina);

        Assert.Equal(new TipoConcurso?[] { TipoConcurso.Quina, TipoConcurso.MegaSena }, lido.Apostas.Select(a => a.Loteria));
        Assert.Equal(new int?[] { 6172, 2575 }, lido.Apostas.Select(a => a.Concurso));
    }

    [Theory]
    [InlineData("Efetivada", true)]
    [InlineData("Ef ti d", true)]
    [InlineData("Em Processamento", true)]
    [InlineData("N�o Efetivada", false)]
    [InlineData("Não Efetivada", false)]
    [InlineData("Cancelada", false)]
    public void Situacao_da_aposta(string situacao, bool efetivada)
    {
        var pagina = new Pagina()
            .Cabecalho(210, "Mega-Sena")
            .Dezenas(176, "03 12 34 36 45 51").Concurso(176, "2978", situacao);

        Assert.Equal(efetivada, Ler(pagina).Apostas.Single().Efetivada);
    }

    [Fact]
    public void Ignora_numeros_fora_da_tabela()
    {
        var pagina = new Pagina()
            .Texto(700, 40, "4004 0104")
            .Texto(680, 40, "0800 104 0104")
            .Cabecalho(210, "Mega-Sena")
            .Dezenas(176, "03 12 34 36 45 51").Concurso(176, "2978")
            .Texto(120, 48, "Total da Compra: R$ 6,00")
            .Texto(80, 466, "R$ 0,00");

        Assert.Single(Ler(pagina).Apostas);
    }

    [Theory]
    [InlineData("Mega-Sena", TipoConcurso.MegaSena)]
    [InlineData("Lotofácil", TipoConcurso.LotoFacil)]
    [InlineData("Lotof�cil", TipoConcurso.LotoFacil)]
    [InlineData("Dupla-Sena", TipoConcurso.DuplaSena)]
    [InlineData("Quina", TipoConcurso.Quina)]
    [InlineData("Timemania", TipoConcurso.TimeMania)]
    public void Reconhece_a_modalidade(string nome, TipoConcurso esperado)
    {
        Assert.Equal(esperado, LeitorComprovanteCaixa.IdentificarLoteria(nome));
    }
}
