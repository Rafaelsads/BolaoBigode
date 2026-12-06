using System;
using System.Collections.Generic;
using System.Linq;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Conferencia;
using Microsoft.Extensions.Options;

namespace BolaoBigode.Tests;

public class ConferenciaServiceTests
{
    private static ConferenciaService CriarServico() => new(Options.Create(new PremiacaoOptions
    {
        ValoresFixos = new Dictionary<TipoConcurso, Dictionary<int, decimal>>
        {
            [TipoConcurso.LotoFacil] = new() { [11] = 7m, [12] = 14m, [13] = 35m }
        }
    }));

    private const string ResultadoLotoFacil = "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15";

    [Fact]
    public void Valores_informados_por_faixa_tem_prioridade_sobre_fixos_e_premio_principal()
    {
        var jogos = string.Join("\n",
            "1,2,3,4,5,6,7,8,9,10,11,16,17,18,19",   // 11 acertos
            "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15");  // 15 acertos
        var informados = new Dictionary<int, decimal> { [11] = 6.5m, [15] = 2_000_000m };

        var resultado = CriarServico().Conferir(TipoConcurso.LotoFacil, ResultadoLotoFacil, jogos, 1_500_000m, informados);

        Assert.Equal(6.5m, resultado.ResumoFaixas.Single(f => f.Acertos == 11).ValorUnitario);
        Assert.Equal(2_000_000m, resultado.ResumoFaixas.Single(f => f.Acertos == 15).ValorUnitario);
        Assert.Equal(6.5m + 2_000_000m, resultado.TotalPremio);
    }

    [Fact]
    public void Faixa_sem_jogo_premiado_mostra_o_valor_informado()
    {
        // Só o jogo de 2 acertos é premiado; a faixa de 3 tem valor, mas nenhum jogo.
        var informados = new Dictionary<int, decimal> { [2] = 4.34m, [3] = 60m };

        var resultado = CriarServico().Conferir(TipoConcurso.Quina, "1,2,3,4,5", "1,2,70,71,72", 0m, informados);

        var faixa3 = resultado.ResumoFaixas.Single(f => f.Acertos == 3);
        Assert.Equal(0, faixa3.Quantidade);
        Assert.Equal(60m, faixa3.ValorUnitario);
        Assert.Null(resultado.ResumoFaixas.Single(f => f.Acertos == 4).ValorUnitario);
        Assert.Equal(4.34m, resultado.TotalPremio);
        Assert.False(resultado.PossuiValoresIndefinidos);
    }

    [Fact]
    public void Quina_usa_os_valores_informados_de_2_a_5_acertos()
    {
        var jogos = string.Join("\n", "1,2,70,71,72", "1,2,3,70,71", "1,2,3,4,70");
        var informados = new Dictionary<int, decimal> { [2] = 4m, [3] = 60m, [4] = 1_200m };

        var resultado = CriarServico().Conferir(TipoConcurso.Quina, "1,2,3,4,5", jogos, 0, informados);

        Assert.Equal(4m + 60m + 1_200m, resultado.TotalPremio);
        Assert.False(resultado.PossuiValoresIndefinidos);
    }

    [Fact]
    public void Lotofacil_aplica_valores_fixos_por_faixa()
    {
        var jogos = string.Join("\n",
            "1,2,3,4,5,6,7,8,9,10,11,16,17,18,19",   // 11 acertos
            "1,2,3,4,5,6,7,8,9,10,11,12,13,16,17",   // 13 acertos
            "16,17,18,19,20,21,22,23,24,25,1,2,3,4,5"); // 5 acertos

        var resultado = CriarServico().Conferir(TipoConcurso.LotoFacil, ResultadoLotoFacil, jogos, 0);

        Assert.Equal(2, resultado.Premiados.Count());
        Assert.Equal(7m + 35m, resultado.TotalPremio);
        Assert.False(resultado.PossuiValoresIndefinidos);
    }

    [Fact]
    public void Faixa_maxima_usa_o_premio_informado()
    {
        var resultado = CriarServico().Conferir(TipoConcurso.LotoFacil, ResultadoLotoFacil, ResultadoLotoFacil, 1_500_000m);

        var faixa15 = resultado.ResumoFaixas.Single(f => f.Acertos == 15);
        Assert.Equal(1, faixa15.Quantidade);
        Assert.Equal(1_500_000m, resultado.TotalPremio);
    }

    [Fact]
    public void Faixa_variavel_sem_valor_informado_fica_indefinida()
    {
        var resultado = CriarServico().Conferir(TipoConcurso.MegaSena, "1,2,3,4,5,6", "1,2,3,4,50,60", 0);

        Assert.Equal(1, resultado.ResumoFaixas.Single(f => f.Acertos == 4).Quantidade);
        Assert.True(resultado.PossuiValoresIndefinidos);
        Assert.Equal(0m, resultado.TotalPremio);
    }

    [Fact]
    public void Desdobramento_de_aposta_com_mais_dezenas_conta_cada_aposta_simples()
    {
        // Mega-Sena com 7 dezenas e 6 acertos = 1 sena + 6 quinas (7 apostas simples).
        var resultado = CriarServico().Conferir(TipoConcurso.MegaSena, "1,2,3,4,5,6", "1,2,3,4,5,6,7", 0);

        var jogo = resultado.Jogos.Single();
        Assert.Equal(7, jogo.ApostasSimples);
        Assert.Equal(1, jogo.Faixas.Single(f => f.Acertos == 6).Quantidade);
        Assert.Equal(6, jogo.Faixas.Single(f => f.Acertos == 5).Quantidade);
        Assert.DoesNotContain(jogo.Faixas, f => f.Acertos == 4);
    }

    [Fact]
    public void Frequencia_considera_o_desdobramento()
    {
        // Lotofácil com 16 dezenas = 16 apostas; cada dezena aparece em C(15,14) = 15 delas.
        var jogo16 = "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16";

        var resultado = CriarServico().Conferir(TipoConcurso.LotoFacil, ResultadoLotoFacil, jogo16, 0);

        Assert.Equal(16, resultado.TotalApostasSimples);
        Assert.All(resultado.FrequenciaDezenas.Values, v => Assert.Equal(15, v));
    }

    [Fact]
    public void Aceita_jogos_separados_por_linha_ou_pipe_e_espacos()
    {
        var resultado = CriarServico().Conferir(TipoConcurso.MegaSena, " 1, 2,3,4,5,6 ", "1,2,3,4,5,6|\r\n7,8,9,10,11,12|", 0);

        Assert.Equal(2, resultado.Jogos.Count);
    }

    [Theory]
    [InlineData("1,2,3,4,5", "1,2,3,4,5,6")]       // resultado com dezenas a menos
    [InlineData("1,2,3,4,5,61", "1,2,3,4,5,6")]    // dezena fora do intervalo
    [InlineData("1,2,3,4,5,6", "1,2,3,4,5")]       // jogo com dezenas a menos
    [InlineData("1,2,3,4,5,6", "")]                // nenhum jogo
    public void Entrada_fora_das_regras_gera_mensagem_de_negocio(string resultado, string jogos)
    {
        Assert.Throws<InvalidOperationException>(() =>
            CriarServico().Conferir(TipoConcurso.MegaSena, resultado, jogos, 0));
    }

    [Fact]
    public void Texto_nao_numerico_gera_FormatException()
    {
        Assert.Throws<FormatException>(() =>
            CriarServico().Conferir(TipoConcurso.MegaSena, "1,2,3,4,5,x", "1,2,3,4,5,6", 0));
    }
}
