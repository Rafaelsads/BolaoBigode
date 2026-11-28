using System.Collections.Generic;

namespace BolaoBigode.Domain.Loterias
{
    /// <summary>
    /// Regras fixas de uma modalidade: nome, faixa de dezenas, tamanho da
    /// aposta e faixas de premiação. É a fonte única dessas informações para
    /// telas, menu, geração e conferência.
    /// </summary>
    public sealed class Loteria
    {
        public Loteria(
            TipoConcurso tipo,
            string nome,
            string icone,
            int dezenaMinima,
            int dezenaMaxima,
            int dezenasSorteadas,
            int dezenasPorAposta,
            IReadOnlyList<int> faixasPremiadas,
            IReadOnlyList<string> arquivosHistorico)
        {
            Tipo = tipo;
            Nome = nome;
            Icone = icone;
            DezenaMinima = dezenaMinima;
            DezenaMaxima = dezenaMaxima;
            DezenasSorteadas = dezenasSorteadas;
            DezenasPorAposta = dezenasPorAposta;
            FaixasPremiadas = faixasPremiadas;
            ArquivosHistorico = arquivosHistorico;
        }

        public TipoConcurso Tipo { get; }

        /// <summary>Nome oficial exibido nas telas (ex.: "Mega-Sena").</summary>
        public string Nome { get; }

        /// <summary>Classe do Bootstrap Icons usada no menu e nos atalhos.</summary>
        public string Icone { get; }

        public int DezenaMinima { get; }

        public int DezenaMaxima { get; }

        /// <summary>Quantidade de dezenas sorteadas em cada concurso.</summary>
        public int DezenasSorteadas { get; }

        /// <summary>
        /// Quantidade mínima de dezenas de uma aposta simples. Apostas com mais
        /// dezenas equivalem a várias apostas simples (desdobramento).
        /// </summary>
        public int DezenasPorAposta { get; }

        /// <summary>Quantidades de acertos que geram prêmio, em ordem crescente.</summary>
        public IReadOnlyList<int> FaixasPremiadas { get; }

        /// <summary>
        /// Arquivos com o histórico de sorteios (mais recente primeiro). A
        /// Dupla Sena tem dois sorteios por concurso, logo dois arquivos.
        /// </summary>
        public IReadOnlyList<string> ArquivosHistorico { get; }

        /// <summary>Indica se a modalidade aparece na conferência de resultados.</summary>
        public bool PermiteConferencia => FaixasPremiadas.Count > 0;
    }
}
