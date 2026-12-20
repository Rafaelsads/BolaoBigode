using BolaoVille.Domain.Carteiras;
using System;
using System.Linq;

namespace BolaoVille.Data
{
    /// <summary>Consultas usadas por mais de um repositório.</summary>
    internal static class Consultas
    {
        /// <summary>Do sorteio mais recente para o mais antigo; sem data, os cadastrados por último primeiro.</summary>
        public static IOrderedQueryable<ConcursoEntidade> MaisRecentesPrimeiro(this IQueryable<ConcursoEntidade> concursos) =>
            concursos
                .OrderByDescending(c => c.DataSorteio.HasValue)
                .ThenByDescending(c => c.DataSorteio)
                .ThenByDescending(c => c.CriadoEm);

        /// <summary>O concurso pelo identificador da URL.</summary>
        /// <exception cref="InvalidOperationException">Concurso não encontrado.</exception>
        public static ConcursoEntidade ObterConcurso(this BolaoDbContext db, string id) =>
            (ConcursoRepository.IdEhValido(id) ? db.Concursos.FirstOrDefault(c => c.Slug == id) : null)
            ?? throw new InvalidOperationException("Concurso não encontrado.");

        /// <summary>
        /// Se o concurso já tem créditos do <paramref name="tipo"/> nas carteiras:
        /// prêmio pago ou fundo de reserva distribuído.
        /// </summary>
        public static bool JaCreditado(this BolaoDbContext db, int concursoId, TipoLancamento tipo) =>
            db.LancamentosCarteira.Any(l => l.ConcursoId == concursoId && l.Tipo == tipo);

        /// <summary>Saldo da carteira de cada participante: a soma dos lançamentos dele.</summary>
        public static IQueryable<SaldoDaCarteira> SaldosPorParticipante(this IQueryable<LancamentoCarteiraEntidade> lancamentos) =>
            lancamentos
                .GroupBy(l => l.ParticipanteId)
                .Select(g => new SaldoDaCarteira { ParticipanteId = g.Key, Saldo = g.Sum(l => l.Valor) });
    }

    internal sealed class SaldoDaCarteira
    {
        public int ParticipanteId { get; init; }

        public decimal Saldo { get; init; }
    }
}
