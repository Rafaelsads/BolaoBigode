using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Domain.Bolao;

namespace BolaoVille.Tests;

/// <summary>
/// Divisão em centavos do prêmio e do fundo de reserva: proporcional ao valor
/// apostado, sem passar do valor e sem deixar centavo sem dono.
/// </summary>
public class RateioTests
{
    [Fact]
    public void Divide_na_proporcao_dos_pesos()
    {
        Assert.Equal(new[] { 75m, 25m }, Rateio.Dividir(100m, new[] { 300m, 100m }));
    }

    [Fact]
    public void Centavo_que_sobra_vai_para_a_maior_fracao()
    {
        // 33,333..., 33,333... e 33,333...: empate, o centavo vai para o primeiro da lista.
        Assert.Equal(new[] { 33.34m, 33.33m, 33.33m }, Rateio.Dividir(100m, new[] { 1m, 1m, 1m }));

        // 2/3 de R$ 10 = 6,666... (maior fração) e 1/3 = 3,333...
        Assert.Equal(new[] { 3.33m, 6.67m }, Rateio.Dividir(10m, new[] { 1m, 2m }));
    }

    [Fact]
    public void Valor_com_fracao_de_centavo_e_truncado_antes_de_dividir()
    {
        Assert.Equal(new[] { 0.5m, 0.5m }, Rateio.Dividir(1.009m, new[] { 1m, 1m }));
    }

    [Fact]
    public void Peso_zero_ou_negativo_nao_recebe()
    {
        Assert.Equal(new[] { 0m, 10m, 0m }, Rateio.Dividir(10m, new[] { 0m, 5m, -3m }));
    }

    [Fact]
    public void Sem_valor_ou_sem_pesos_todos_recebem_zero()
    {
        Assert.Equal(new[] { 0m, 0m }, Rateio.Dividir(0m, new[] { 1m, 2m }));
        Assert.Equal(new[] { 0m, 0m }, Rateio.Dividir(-5m, new[] { 1m, 2m }));
        Assert.Equal(new[] { 0m }, Rateio.Dividir(10m, new[] { 0m }));
        Assert.Empty(Rateio.Dividir(10m, Array.Empty<decimal>()));
    }

    [Theory]
    [InlineData(85_000_000.00, 7)]
    [InlineData(1_234.57, 13)]
    [InlineData(0.07, 9)]
    [InlineData(999_999.99, 101)]
    public void Soma_das_partes_e_sempre_o_valor(double valor, int quantos)
    {
        var aleatorio = new Random(quantos);
        var pesos = Enumerable.Range(0, quantos).Select(_ => (decimal)aleatorio.Next(1, 40_000) / 100m).ToList();

        var partes = Rateio.Dividir((decimal)valor, pesos);

        Assert.Equal((decimal)valor, partes.Sum());
        Assert.All(partes, p => Assert.Equal(p, decimal.Round(p, 2)));

        // Ninguém fica mais de um centavo longe da parte exata.
        var total = pesos.Sum();
        for (var i = 0; i < quantos; i++)
        {
            Assert.InRange(Math.Abs(partes[i] - (decimal)valor * pesos[i] / total), 0m, 0.01m);
        }
    }

    [Fact]
    public void Premio_dos_participantes_nao_inclui_a_parte_da_margem()
    {
        // R$ 400 apostados e R$ 500 em jogos: R$ 100 de margem ainda não assumida.
        var concurso = new Concurso
        {
            Premio = 10_000m,
            ValorPorJogo = 5m,
            ApostasEfetivadas = 100,
            Participantes = new List<ParticipanteConcurso>
            {
                new() { Nome = "Ana", ValorApostado = 300m },
                new() { Nome = "Bruno", ValorApostado = 100m }
            }
        };

        // 85% de R$ 10.000 × 400/500 = R$ 6.800; R$ 1.700 são da margem.
        Assert.Equal(6_800m, concurso.PremioDosParticipantes(concurso.Premio));
        Assert.Equal(new[] { 5_100m, 1_700m }, concurso.PartesDoPremio(concurso.Premio).Select(p => p.Valor));
        Assert.Equal(1_700m, concurso.ParteDoPremio(concurso.Participantes[1], concurso.Premio));
        Assert.Equal(1_700m, concurso.PremioMargem);
    }
}
