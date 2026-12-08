using BolaoVille.Domain.Loterias;
using System.Collections.Generic;

namespace BolaoVille.Data
{
    /// <summary>Acesso ao histórico de sorteios de cada modalidade.</summary>
    public interface IHistoricoSorteiosRepository
    {
        /// <summary>
        /// Linhas do histórico ("1,5,12,..."), do sorteio mais recente para o
        /// mais antigo. Na Dupla Sena os dois sorteios do concurso são intercalados.
        /// </summary>
        IReadOnlyList<string> ObterLinhas(TipoConcurso tipo);

        /// <summary>
        /// Todas as combinações já sorteadas, de todos os arquivos, no formato
        /// canônico (dezenas ordenadas, separadas por vírgula).
        /// </summary>
        IReadOnlySet<string> ObterCombinacoesHistoricas();
    }
}
