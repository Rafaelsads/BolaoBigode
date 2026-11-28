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
    }

    /// <summary>Uma página da lista de resultados oficiais.</summary>
    public record PaginaResultados(IReadOnlyList<ConcursoOficial> Itens, int Total, int Pagina, int TamanhoPagina)
    {
        public int TotalPaginas => Math.Max(1, (int)Math.Ceiling(Total / (double)TamanhoPagina));
    }

    /// <summary>Resumo de uma importação de resultados oficiais.</summary>
    public record ResumoImportacaoResultados(int Inseridos, int Atualizados, int Removidos, int Ultimo, bool Substituiu);
}
