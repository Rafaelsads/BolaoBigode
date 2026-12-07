using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Domain.Loterias
{
    /// <summary>Resultado oficial de um concurso da Caixa.</summary>
    /// <param name="Extracoes">Dezenas na ordem do sorteio; a Dupla Sena tem dois sorteios.</param>
    public record ConcursoOficial(int Numero, DateOnly? Data, IReadOnlyList<IReadOnlyList<int>> Extracoes)
    {
        /// <summary>Dezenas do primeiro sorteio em ordem crescente, separadas por vírgula.</summary>
        public string ResultadoOrdenado => string.Join(",", Extracoes[0].OrderBy(d => d));

        /// <summary>Rateio publicado pela Caixa (vazio quando o histórico não tem).</summary>
        public IReadOnlyList<RateioOficial> Rateio { get; init; } = Array.Empty<RateioOficial>();

        /// <summary>
        /// Valor pago a cada aposta premiada no primeiro sorteio, por acertos,
        /// só nas faixas que tiveram ganhadores (nas outras a Caixa publica zero).
        /// </summary>
        public IReadOnlyDictionary<int, decimal> PremiosPorAcertos() =>
            Rateio.Where(r => r.Sorteio == 1 && r.Acertos.HasValue && r.Ganhadores > 0)
                .GroupBy(r => r.Acertos.Value)
                .ToDictionary(g => g.Key, g => g.First().ValorPremio);
    }

    /// <summary>Uma faixa do rateio oficial de um concurso.</summary>
    /// <param name="Faixa">Posição da faixa na publicação da Caixa (1 = principal).</param>
    /// <param name="Acertos">Acertos da faixa; <c>null</c> nas faixas especiais (Time do Coração, Mês da Sorte).</param>
    /// <param name="Sorteio">1 ou 2 (a Dupla Sena publica as faixas dos dois sorteios).</param>
    public record RateioOficial(int Faixa, string Descricao, int? Acertos, int Sorteio, int Ganhadores, decimal ValorPremio);

    /// <summary>Próximo concurso de uma modalidade, como a Caixa divulga após o último sorteio.</summary>
    public record ProximoConcurso(
        TipoConcurso Loteria,
        int Numero,
        DateOnly? Data,
        decimal ValorEstimado,
        bool Acumulado,
        int UltimoConcurso,
        DateTime AtualizadoEm);

    /// <summary>Uma página da lista de resultados oficiais.</summary>
    public record PaginaResultados(IReadOnlyList<ConcursoOficial> Itens, int Total, int Pagina, int TamanhoPagina)
    {
        public int TotalPaginas => Math.Max(1, (int)Math.Ceiling(Total / (double)TamanhoPagina));
    }

    /// <summary>Resumo de uma importação de resultados oficiais.</summary>
    public record ResumoImportacaoResultados(int Inseridos, int Atualizados, int Removidos, int Ultimo, bool Substituiu);
}
