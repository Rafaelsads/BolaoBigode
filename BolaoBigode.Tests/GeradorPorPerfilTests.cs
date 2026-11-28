using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BolaoBigode.Data;
using BolaoBigode.Domain.Jogos;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Geracao;

namespace BolaoBigode.Tests;

public class GeradorPorPerfilTests
{
    private static readonly string DiretorioJogos = Path.Combine(
        AppContext.BaseDirectory,
        "JogosAnteriores");

    [Fact]
    public void Gera_quantidade_solicitada_com_dezenas_unicas_e_intervalo_valido()
    {
        var configuracao = CriarConfiguracao(30);
        var gerador = CriarGerador(configuracao, seed: 12345);

        var jogos = gerador.Gerar();

        Assert.Equal(30, jogos.Count);

        foreach (var jogo in jogos)
        {
            var dezenas = LerDezenas(jogo);

            Assert.Equal(6, dezenas.Count);
            Assert.Equal(6, dezenas.Distinct().Count());
            Assert.All(dezenas, dezena => Assert.InRange(dezena, 1, 60));
        }
    }

    [Fact]
    public void Nao_gera_combinacao_que_ja_existe_no_historico()
    {
        var combinacoesHistoricas = CarregarCombinacoesHistoricas();
        var configuracao = CriarConfiguracao(100);
        var gerador = CriarGerador(configuracao, seed: 54321);

        var jogos = gerador.Gerar();

        Assert.Equal(100, jogos.Count);

        foreach (var jogo in jogos)
        {
            var chave = CombinacaoHelper.ObterChave(LerDezenas(jogo));
            Assert.DoesNotContain(chave, combinacoesHistoricas);
        }
    }

    [Fact]
    public void Respeita_numeros_fixados_e_excluidos()
    {
        var configuracao = CriarConfiguracao(25);
        configuracao.NumerosUsarNoJogo = new List<int> { 7, 14 };
        configuracao.NumerosIgnorarJogo = new List<int> { 1, 2, 3, 4, 5 };

        var gerador = CriarGerador(configuracao, seed: 98765);

        var jogos = gerador.Gerar();

        Assert.Equal(25, jogos.Count);

        foreach (var jogo in jogos)
        {
            var dezenas = LerDezenas(jogo);

            Assert.Contains(7, dezenas);
            Assert.Contains(14, dezenas);
            Assert.DoesNotContain(1, dezenas);
            Assert.DoesNotContain(2, dezenas);
            Assert.DoesNotContain(3, dezenas);
            Assert.DoesNotContain(4, dezenas);
            Assert.DoesNotContain(5, dezenas);
        }
    }

    [Fact]
    public void Nao_repete_jogos_na_mesma_geracao()
    {
        var configuracao = CriarConfiguracao(200);
        var gerador = CriarGerador(configuracao, seed: 24680);

        var jogos = gerador.Gerar();
        var chaves = jogos
            .Select(jogo => CombinacaoHelper.ObterChave(LerDezenas(jogo)))
            .ToList();

        Assert.Equal(200, jogos.Count);
        Assert.Equal(200, chaves.Distinct().Count());
    }

    [Fact]
    public void Aplica_o_perfil_estatistico_no_nivel_principal()
    {
        var configuracao = CriarConfiguracao(100);
        var gerador = CriarGerador(configuracao, seed: 13579);
        var perfil = gerador.Perfil;

        var jogos = gerador.Gerar();

        foreach (var jogo in jogos)
        {
            var dezenas = LerDezenas(jogo);

            Assert.InRange(dezenas.Sum(), perfil.SomaMinima, perfil.SomaMaxima);
            Assert.InRange(dezenas.Count(dezena => dezena % 2 != 0), 2, 4);
            Assert.True(MaiorSequencia(dezenas) <= 3);
            Assert.True(dezenas.Intersect(perfil.UltimoSorteio).Count() <= 2);

            var porFaixa = dezenas
                .GroupBy(dezena => (dezena - 1) / 10)
                .Select(grupo => grupo.Count());

            Assert.All(porFaixa, quantidade => Assert.True(quantidade <= 2));
        }
    }

    [Fact]
    public void Lanca_excecao_quando_numeros_fixados_excedem_as_dezenas_do_jogo()
    {
        var configuracao = CriarConfiguracao(10);
        configuracao.NumerosUsarNoJogo = new List<int> { 1, 2, 3, 4, 5, 6, 7 };

        var excecao = Assert.Throws<InvalidOperationException>(
            () => CriarGerador(configuracao, seed: 1));

        Assert.Contains("maior que a quantidade de dezenas", excecao.Message);
    }

    [Fact]
    public void Lanca_excecao_quando_exclusoes_tornam_o_jogo_impossivel()
    {
        var configuracao = CriarConfiguracao(1);
        configuracao.NumerosIgnorarJogo = Enumerable.Range(1, 56).ToList();

        var excecao = Assert.Throws<InvalidOperationException>(
            () => CriarGerador(configuracao, seed: 1));

        Assert.Contains("impossível", excecao.Message);
    }

    [Fact]
    public void Lanca_excecao_quando_numero_fixado_tambem_esta_excluido()
    {
        var configuracao = CriarConfiguracao(1);
        configuracao.NumerosUsarNoJogo = new List<int> { 7 };
        configuracao.NumerosIgnorarJogo = new List<int> { 7 };

        var excecao = Assert.Throws<InvalidOperationException>(
            () => CriarGerador(configuracao, seed: 1));

        Assert.Contains("utilizado e excluído ao mesmo tempo", excecao.Message);
    }

    [Fact]
    public void CombinacaoHelper_normaliza_a_ordem_das_dezenas()
    {
        var chave1 = CombinacaoHelper.ObterChave(new[] { 60, 1, 30 });
        var chave2 = CombinacaoHelper.ObterChave(new[] { 1, 30, 60 });

        Assert.Equal("1,30,60", chave1);
        Assert.Equal(chave1, chave2);
    }

    [Fact]
    public void GeradorJogos_gera_jogos_da_mega_sena_com_a_estrategia_nova()
    {
        var configuracao = CriarConfiguracao(20);
        configuracao.ConsiderarAte = CarregarHistorico().Count - 1;

        var gerador = new GeradorJogos(new HistoricoArquivoRepository(DiretorioJogos), new Random(2024));
        var jogos = gerador.Gerar(configuracao).JogosDaSorte;
        var combinacoesHistoricas = CarregarCombinacoesHistoricas();

        Assert.Equal(20, jogos.Count);

        foreach (var jogo in jogos)
        {
            var chave = CombinacaoHelper.ObterChave(LerDezenas(jogo));
            Assert.DoesNotContain(chave, combinacoesHistoricas);
        }
    }

    private static GeradorPorPerfil CriarGerador(JogoMegaSena configuracao, int seed)
    {
        return new GeradorPorPerfil(
            configuracao,
            CarregarHistorico(),
            CarregarCombinacoesHistoricas(),
            new Random(seed));
    }

    private static JogoMegaSena CriarConfiguracao(int totalJogos)
    {
        var configuracaoBase = new JogosCaixa
        {
            TipoConcurso = TipoConcurso.MegaSena,
            ConsiderarDe = 0,
            ConsiderarAte = 100,
            QuantidadeDezenasSorteadasEmConcurso = 6,
            DezenaMinimaPossivel = 1,
            DezenaMaximaPossivel = 60,
            NumerosIgnorarJogo = new List<int>(),
            NumerosUsarNoJogo = new List<int>(),
            NumerosIgnorarJogoView = string.Empty,
            NumerosUsarNoJogoView = string.Empty
        };

        return new JogoMegaSena(configuracaoBase)
        {
            TotalJogosEnviar = totalJogos
        };
    }

    private static List<List<int>> CarregarHistorico()
    {
        var caminho = Path.Combine(DiretorioJogos, "MegaSena.txt");

        return File.ReadAllLines(caminho)
                   .Where(linha => !string.IsNullOrWhiteSpace(linha))
                   .Select(linha => linha.Split(',')
                                        .Select(int.Parse)
                                        .OrderBy(numero => numero)
                                        .ToList())
                   .ToList();
    }

    private static HashSet<string> CarregarCombinacoesHistoricas()
    {
        var combinacoes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var arquivo in Directory.EnumerateFiles(DiretorioJogos, "*.txt"))
        {
            foreach (var linha in File.ReadLines(arquivo))
            {
                var partes = linha.Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (partes.Length == 0)
                {
                    continue;
                }

                var dezenas = new List<int>();
                var valido = true;

                foreach (var parte in partes)
                {
                    if (int.TryParse(parte, out var numero))
                    {
                        dezenas.Add(numero);
                    }
                    else
                    {
                        valido = false;
                        break;
                    }
                }

                if (valido)
                {
                    combinacoes.Add(CombinacaoHelper.ObterChave(dezenas));
                }
            }
        }

        return combinacoes;
    }

    private static List<int> LerDezenas(string jogo)
    {
        return jogo.Split(',')
                   .Select(int.Parse)
                   .ToList();
    }

    private static int MaiorSequencia(IReadOnlyList<int> dezenas)
    {
        var maior = 1;
        var atual = 1;

        for (var indice = 1; indice < dezenas.Count; indice++)
        {
            if (dezenas[indice] == dezenas[indice - 1] + 1)
            {
                atual++;

                if (atual > maior)
                {
                    maior = atual;
                }
            }
            else
            {
                atual = 1;
            }
        }

        return maior;
    }
}
