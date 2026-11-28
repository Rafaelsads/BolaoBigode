using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Services.Geracao
{
    /// <summary>
    /// Centraliza a normalização das combinações para que a comparação entre
    /// jogos gerados e histórico use sempre o mesmo formato.
    /// </summary>
    public static class CombinacaoHelper
    {
        /// <summary>
        /// Gera a chave canônica de uma combinação: dezenas ordenadas e
        /// separadas por vírgula. A ordem informada não interfere no resultado.
        /// </summary>
        public static string ObterChave(IEnumerable<int> dezenas)
        {
            if (dezenas == null)
            {
                return string.Empty;
            }

            return string.Join(",", dezenas.OrderBy(numero => numero));
        }
    }
}
