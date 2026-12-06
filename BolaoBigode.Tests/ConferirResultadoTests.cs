using System;
using System.Collections.Generic;
using System.Linq;
using BolaoBigode.Data;
using BolaoBigode.Domain.Bolao;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Bolao;
using BolaoBigode.Services.Conferencia;
using BolaoBigode.ViewModels;
using Microsoft.Extensions.Options;

namespace BolaoBigode.Tests;

/// <summary>Tela "Conferir resultado": quais concursos entram e qual é exibido.</summary>
public class ConferirResultadoTests
{
    private static readonly ConcursoService Servico = new(new ConferenciaService(Options.Create(new PremiacaoOptions())));

    /// <summary>Histórico em memória que conta as consultas feitas.</summary>
    private sealed class ResultadosFalsos : IResultadosOficiais
    {
        private readonly Dictionary<(TipoConcurso, int), ConcursoOficial> _concursos = new();

        public int Consultas { get; private set; }

        public ResultadosFalsos Com(TipoConcurso tipo, int numero, params int[] dezenas)
        {
            _concursos[(tipo, numero)] = new ConcursoOficial(numero, null, new[] { (IReadOnlyList<int>)dezenas });
            return this;
        }

        public PaginaResultados Listar(TipoConcurso tipo, int pagina, int tamanhoPagina) => throw new NotSupportedException();

        public ConcursoOficial ObterConcurso(TipoConcurso tipo, int numero) =>
            throw new NotSupportedException("A tela deve buscar os resultados em lote.");

        public IReadOnlyDictionary<int, ConcursoOficial> ObterConcursos(TipoConcurso tipo, IReadOnlyCollection<int> numeros)
        {
            Consultas++;
            return numeros.Where(n => _concursos.ContainsKey((tipo, n))).ToDictionary(n => n, n => _concursos[(tipo, n)]);
        }
    }

    private static Concurso Quina(string id, int? numero, string resultado, params string[] jogos) => new()
    {
        Id = id,
        Titulo = id,
        Loteria = TipoConcurso.Quina,
        NumeroConcurso = numero,
        Resultado = resultado,
        Jogos = jogos.ToList()
    };

    [Fact]
    public void Lista_so_concursos_com_jogos_e_resultado_e_mostra_o_mais_recente()
    {
        var resultados = new ResultadosFalsos().Com(TipoConcurso.Quina, 100, 1, 2, 3, 4, 5);
        var concursos = new[]
        {
            Quina("digitado", 101, "1,2,3,4,5", "1,2,3,10,11"),
            Quina("sem-jogos", 102, "1,2,3,4,5"),
            Quina("oficial", 100, null, "1,2,3,4,20"),
            Quina("fora-do-historico", 99, null, "1,2,3,4,5")
        };

        var modelo = ConferirResultadoViewModel.Criar(concursos, null, Servico, resultados);

        Assert.Equal(new[] { "digitado", "oficial" }, modelo.Conferidos.Select(c => c.Concurso.Id));
        Assert.Equal("digitado", modelo.Selecionado.Concurso.Id);
        Assert.False(modelo.Selecionado.ResultadoOficial);
        Assert.Equal(3, modelo.Selecionado.Conferencia.MaiorAcerto);

        var oficial = modelo.Conferidos[1];
        Assert.True(oficial.ResultadoOficial);
        Assert.Equal(4, oficial.Conferencia.MaiorAcerto);

        // Uma consulta para todos os concursos da Quina, e não uma por concurso.
        Assert.Equal(1, resultados.Consultas);
    }

    [Fact]
    public void Mostra_o_concurso_pedido_e_recusa_o_que_nao_foi_conferido()
    {
        var concursos = new[]
        {
            Quina("a", 1, "1,2,3,4,5", "1,2,3,4,5"),
            Quina("b", 2, "6,7,8,9,10", "1,2,3,4,5"),
            Quina("sem-resultado", 3, null, "1,2,3,4,5")
        };

        Assert.Equal("b", ConferirResultadoViewModel.Criar(concursos, "b", Servico, new ResultadosFalsos()).Selecionado.Concurso.Id);
        Assert.Null(ConferirResultadoViewModel.Criar(concursos, "sem-resultado", Servico, new ResultadosFalsos()));
        Assert.Null(ConferirResultadoViewModel.Criar(concursos, "nao-existe", Servico, new ResultadosFalsos()));
    }

    [Fact]
    public void Sem_concurso_conferido_a_tela_fica_vazia()
    {
        var modelo = ConferirResultadoViewModel.Criar(new[] { Quina("a", null, null, "1,2,3,4,5") }, null, Servico, new ResultadosFalsos());

        Assert.Empty(modelo.Conferidos);
        Assert.Null(modelo.Selecionado);
    }
}
