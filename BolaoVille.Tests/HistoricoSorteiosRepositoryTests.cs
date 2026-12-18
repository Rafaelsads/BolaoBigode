using System;
using System.IO;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Resultados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace BolaoVille.Tests;

/// <summary>Histórico de sorteios no PostgreSQL e carga inicial a partir dos arquivos.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class HistoricoSorteiosRepositoryTests
{
    private static readonly string DiretorioJogos = Path.Combine(AppContext.BaseDirectory, "JogosAnteriores");

    private readonly PostgresFixture _banco;
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());

    public HistoricoSorteiosRepositoryTests(PostgresFixture banco)
    {
        _banco = banco;
        using var db = _banco.CriarContexto();
        db.Database.ExecuteSqlRaw("TRUNCATE sorteios, rateios RESTART IDENTITY");
    }

    private static HistoricoArquivoRepository Arquivos() => new(DiretorioJogos);

    private void CarregarArquivos()
    {
        using var db = _banco.CriarContexto();
        HistoricoCargaInicial.Executar(db, Arquivos(), NullLogger.Instance);
    }

    private T Executar<T>(Func<HistoricoSorteiosRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new HistoricoSorteiosRepository(db, _cache));
    }

    [Fact]
    public void Carga_inicial_reproduz_exatamente_o_historico_dos_arquivos()
    {
        CarregarArquivos();

        foreach (var loteria in CatalogoLoterias.Todas)
        {
            var esperado = Arquivos().ObterLinhas(loteria.Tipo);
            var doBanco = Executar(r => r.ObterLinhas(loteria.Tipo));

            Assert.True(esperado.Count > 0, $"Sem arquivo de histórico para {loteria.Nome}");
            Assert.Equal(esperado, doBanco);
        }

        Assert.Equal(Arquivos().ObterCombinacoesHistoricas().OrderBy(c => c), Executar(r => r.ObterCombinacoesHistoricas()).OrderBy(c => c));
    }

    [Fact]
    public void Carga_inicial_nao_duplica_ao_rodar_de_novo()
    {
        CarregarArquivos();
        var total = Executar(r => r.Contar(TipoConcurso.MegaSena));

        CarregarArquivos();

        Assert.Equal(total, Executar(r => r.Contar(TipoConcurso.MegaSena)));
        Assert.Equal(File.ReadLines(Path.Combine(DiretorioJogos, "MegaSena.txt")).Count(l => l.Trim().Length > 0), total);
    }

    [Fact]
    public void Sorteio_incluido_vira_o_mais_recente_e_atualiza_o_cache()
    {
        CarregarArquivos();
        var antes = Executar(r => r.ObterLinhas(TipoConcurso.MegaSena));   // popula o cache

        var sequencia = Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 3, 9, 27, 33, 48, 60 } }, 2950, new DateOnly(2026, 12, 5)));

        var depois = Executar(r => r.ObterLinhas(TipoConcurso.MegaSena));
        Assert.Equal(antes.Count + 1, depois.Count);
        Assert.Equal("3,9,27,33,48,60", depois[0]);
        Assert.Equal(antes, depois.Skip(1));
        Assert.Contains("3,9,27,33,48,60", Executar(r => r.ObterCombinacoesHistoricas()));

        var recente = Executar(r => r.ListarRecentes(TipoConcurso.MegaSena, 1)).Single();
        Assert.Equal(sequencia, recente.Sequencia);
        Assert.Equal(2950, recente.NumeroConcurso);

        Assert.True(Executar(r => r.RemoverUltimo(TipoConcurso.MegaSena)));
        Assert.Equal(antes, Executar(r => r.ObterLinhas(TipoConcurso.MegaSena)));
    }

    [Fact]
    public void Dupla_sena_grava_as_duas_extracoes_no_mesmo_concurso()
    {
        Executar(r => r.Adicionar(TipoConcurso.DuplaSena, new[] { new[] { 1, 2, 3, 4, 5, 6 }, new[] { 7, 8, 9, 10, 11, 12 } }, null, null));

        Assert.Equal(new[] { "1,2,3,4,5,6", "7,8,9,10,11,12" }, Executar(r => r.ObterLinhas(TipoConcurso.DuplaSena)));
        Assert.Equal(1, Executar(r => r.Contar(TipoConcurso.DuplaSena)));
    }

    [Fact]
    public void Reconhece_resultado_ja_incluido_pelo_numero_ou_pelas_dezenas()
    {
        Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 3, 9, 27, 33, 48, 60 } }, 2950, null));

        Assert.True(Executar(r => r.Contem(TipoConcurso.MegaSena, 2950, new[] { 1, 2, 3, 4, 5, 6 })));
        Assert.True(Executar(r => r.Contem(TipoConcurso.MegaSena, null, new[] { 3, 9, 27, 33, 48, 60 })));
        Assert.False(Executar(r => r.Contem(TipoConcurso.MegaSena, 2951, new[] { 1, 2, 3, 4, 5, 6 })));
        Assert.False(Executar(r => r.Contem(TipoConcurso.Quina, 2950, new[] { 3, 9, 27, 33, 48 })));
    }

    [Fact]
    public void Remover_o_ultimo_sorteio_remove_tambem_o_rateio_dele()
    {
        Executar(r => r.Importar(TipoConcurso.MegaSena, new[]
        {
            new ResultadoOficial(2949, null, new[] { new[] { 1, 2, 3, 4, 5, 6 } })
            {
                Rateio = new[] { new RateioOficial(3, "4 acertos", 4, 1, 10, 1000m) }
            },
            new ResultadoOficial(2950, null, new[] { new[] { 3, 9, 27, 33, 48, 60 } })
            {
                Rateio = new[] { new RateioOficial(3, "4 acertos", 4, 1, 20, 500m) }
            }
        }));

        Assert.True(Executar(r => r.RemoverUltimo(TipoConcurso.MegaSena)));
        Assert.Equal(1, Executar(r => r.ContarComRateio(TipoConcurso.MegaSena)));

        // Digitado de novo, o concurso não herda os prêmios do resultado removido.
        Executar(r => r.Adicionar(TipoConcurso.MegaSena, new[] { new[] { 4, 10, 28, 34, 49, 59 } }, 2950, null));
        Assert.Empty(Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 2950)).Rateio);
        Assert.Single(Executar(r => r.ObterConcurso(TipoConcurso.MegaSena, 2949)).Rateio);
    }

    [Fact]
    public void Remover_em_historico_vazio_retorna_falso()
    {
        Assert.False(Executar(r => r.RemoverUltimo(TipoConcurso.Quina)));
    }
}

public class SorteioOficialTests
{
    [Fact]
    public void Ordena_as_dezenas_do_resultado()
    {
        Assert.Equal(new[] { 3, 9, 27, 33, 48, 60 }, ConcursoService.LerSorteioOficial(TipoConcurso.MegaSena, "60, 3 9;27-33,48"));
    }

    [Fact]
    public void Jogo_dos_animais_mantem_ordem_e_repeticao()
    {
        Assert.Equal(new[] { 6, 0, 6, 0 }, ConcursoService.LerSorteioOficial(TipoConcurso.JogoDosAnimais, "6,0,6,0"));
    }

    [Theory]
    [InlineData("1,2,3,4,5")]          // dezenas a menos
    [InlineData("1,2,3,4,5,61")]       // fora do intervalo
    [InlineData("1,1,3,4,5,6")]        // repetida
    [InlineData("1,2,3,4,5,x")]        // não numérica
    public void Resultado_invalido_gera_mensagem_de_negocio(string texto)
    {
        Assert.Throws<InvalidOperationException>(() => ConcursoService.LerSorteioOficial(TipoConcurso.MegaSena, texto));
    }
}
