using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BolaoBigode.Data;
using BolaoBigode.Domain.Jogos;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Geracao;

namespace BolaoBigode.Tests;

/// <summary>Regras da geração de jogos da Quina.</summary>
public class QuinaTests
{
    private static readonly string DiretorioJogos = Path.Combine(AppContext.BaseDirectory, "JogosAnteriores");

    private static readonly List<int[]> Historico = File.ReadLines(Path.Combine(DiretorioJogos, "Quina.txt"))
        .Where(l => l.Trim().Length > 0)
        .Select(l => l.Split(',').Select(int.Parse).OrderBy(n => n).ToArray())
        .ToList();

    private static List<int[]> Gerar(int quantidade, int seed, string? usar = null, string? excluir = null)
    {
        var resultado = new GeradorJogos(new HistoricoArquivoRepository(DiretorioJogos), new Random(seed)).Gerar(new JogosCaixa
        {
            TipoConcurso = TipoConcurso.Quina,
            TotalJogosEnviar = quantidade,
            ConsiderarAte = Historico.Count - 1,
            NumerosUsarNoJogoView = usar,
            NumerosIgnorarJogoView = excluir
        });

        return resultado.JogosDaSorte.Select(j => j.Split(',').Select(int.Parse).ToArray()).ToList();
    }

    [Fact]
    public void Cada_jogo_tem_5_dezenas_diferentes_de_1_a_80()
    {
        var jogos = Gerar(100, seed: 1);

        Assert.Equal(100, jogos.Count);
        Assert.All(jogos, jogo =>
        {
            Assert.Equal(5, jogo.Length);
            Assert.Equal(5, jogo.Distinct().Count());
            Assert.All(jogo, d => Assert.InRange(d, 1, 80));
        });
    }

    [Fact]
    public void Nenhum_jogo_se_repete_na_mesma_geracao()
    {
        var jogos = Gerar(300, seed: 2);

        Assert.Equal(jogos.Count, jogos.Select(j => string.Join(",", j.OrderBy(n => n))).Distinct().Count());
    }

    [Fact]
    public void Nenhum_jogo_e_igual_a_um_sorteio_anterior()
    {
        var sorteados = Historico.Select(j => string.Join(",", j)).ToHashSet();

        var jogos = Gerar(300, seed: 3);

        Assert.All(jogos, jogo => Assert.DoesNotContain(string.Join(",", jogo.OrderBy(n => n)), sorteados));
    }

    [Fact]
    public void So_o_conjunto_identico_e_bloqueado_variacoes_sao_validas()
    {
        // 24,25,35,44,73 já foi sorteado: com 24,25,35,44 fixos, o quinto número
        // pode ser qualquer outro, menos o 73.
        Assert.Contains(Historico, j => j.SequenceEqual(new[] { 24, 25, 35, 44, 73 }));

        var jogos = Gerar(20, seed: 7, usar: "24,25,35,44");
        var quintos = jogos.Select(j => j.Except(new[] { 24, 25, 35, 44 }).Single()).ToList();

        Assert.Equal(20, jogos.Count);
        Assert.DoesNotContain(73, quintos);
        Assert.Equal(20, quintos.Distinct().Count());
    }

    [Fact]
    public void Jogos_seguem_o_perfil_dos_sorteios_anteriores()
    {
        var somas = Historico.Select(j => j.Sum()).OrderBy(s => s).ToList();
        var somaMinima = somas[(int)(somas.Count * 0.10)];
        var somaMaxima = somas[(int)(somas.Count * 0.90)];

        var jogos = Gerar(200, seed: 4);

        // Soma, paridade e espalhamento parecidos com os sorteios reais.
        var dentroDaFaixaCentral = jogos.Count(j => j.Sum() >= somaMinima && j.Sum() <= somaMaxima);
        Assert.True(dentroDaFaixaCentral >= jogos.Count * 0.9, $"Só {dentroDaFaixaCentral} de {jogos.Count} jogos na faixa central de soma do histórico.");
        Assert.All(jogos, j => Assert.InRange(j.Count(n => n % 2 != 0), 1, 4));
        Assert.All(jogos, j => Assert.True(j.GroupBy(n => (n - 1) / 10).Max(g => g.Count()) <= 3, "Dezenas concentradas demais numa mesma faixa."));
    }

    [Fact]
    public void Respeita_numeros_fixados_e_excluidos()
    {
        var jogos = Gerar(50, seed: 5, usar: "7", excluir: "1,2,3,4,5");

        Assert.Equal(50, jogos.Count);
        Assert.All(jogos, j =>
        {
            Assert.Contains(7, j);
            Assert.DoesNotContain(j, d => d <= 5);
        });
    }
}
