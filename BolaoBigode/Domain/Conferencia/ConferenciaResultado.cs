using BolaoBigode.Domain.Loterias;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Domain.Conferencia
{
    /// <summary>Resultado da conferência de um conjunto de jogos contra um sorteio.</summary>
    public class ConferenciaResultado
    {
        /// <param name="valoresPorFaixa">
        /// Valor de cada prêmio por faixa de acertos (<c>null</c> quando depende
        /// de rateio não informado). Vale também para as faixas sem jogos premiados.
        /// </param>
        public ConferenciaResultado(
            Loteria loteria,
            IReadOnlyList<int> dezenasSorteadas,
            IReadOnlyList<JogoConferido> jogos,
            IReadOnlyDictionary<int, long> frequenciaDezenas,
            IReadOnlyDictionary<int, decimal?> valoresPorFaixa)
        {
            Loteria = loteria;
            DezenasSorteadas = dezenasSorteadas;
            Jogos = jogos;
            FrequenciaDezenas = frequenciaDezenas;

            ResumoFaixas = loteria.FaixasPremiadas
                .OrderByDescending(acertos => acertos)
                .Select(acertos => new FaixaApurada(
                    acertos,
                    jogos.SelectMany(j => j.Faixas).Where(f => f.Acertos == acertos).Sum(f => f.Quantidade),
                    valoresPorFaixa.GetValueOrDefault(acertos)))
                .ToList();
        }

        public Loteria Loteria { get; }

        public IReadOnlyList<int> DezenasSorteadas { get; }

        public IReadOnlyList<JogoConferido> Jogos { get; }

        public IEnumerable<JogoConferido> Premiados => Jogos.Where(j => j.Premiado);

        /// <summary>Total de prêmios de cada faixa, somando todos os jogos.</summary>
        public IReadOnlyList<FaixaApurada> ResumoFaixas { get; }

        /// <summary>
        /// Quantas vezes cada dezena foi jogada, considerando o desdobramento
        /// (uma aposta de 16 dezenas na Lotofácil conta como 16 apostas simples).
        /// </summary>
        public IReadOnlyDictionary<int, long> FrequenciaDezenas { get; }

        public long TotalApostasSimples => Jogos.Sum(j => j.ApostasSimples);

        /// <summary>Maior quantidade de dezenas sorteadas acertadas por um mesmo jogo.</summary>
        public int MaiorAcerto => Jogos.Count == 0 ? 0 : Jogos.Max(j => j.Acertos.Count);

        /// <summary>Soma dos prêmios com valor conhecido.</summary>
        public decimal TotalPremio => ResumoFaixas.Sum(f => f.ValorTotal ?? 0);

        /// <summary>Indica que há prêmios de faixas com valor variável (rateio) não informado.</summary>
        public bool PossuiValoresIndefinidos => ResumoFaixas.Any(f => f.Quantidade > 0 && f.ValorUnitario == null);
    }

    /// <summary>Um jogo informado e o seu resultado.</summary>
    public class JogoConferido
    {
        public JogoConferido(IReadOnlyList<int> dezenas, IReadOnlyList<int> acertos, long apostasSimples, IReadOnlyList<FaixaApurada> faixas)
        {
            Dezenas = dezenas;
            Acertos = acertos;
            ApostasSimples = apostasSimples;
            Faixas = faixas;
        }

        public IReadOnlyList<int> Dezenas { get; }

        public IReadOnlyList<int> Acertos { get; }

        /// <summary>Quantidade de apostas simples equivalentes (desdobramento).</summary>
        public long ApostasSimples { get; }

        /// <summary>Faixas premiadas obtidas por este jogo (somente as com quantidade &gt; 0).</summary>
        public IReadOnlyList<FaixaApurada> Faixas { get; }

        public bool Premiado => Faixas.Count > 0;

        public int MaiorFaixa => Faixas.Count == 0 ? 0 : Faixas.Max(f => f.Acertos);

        public decimal ValorConhecido => Faixas.Sum(f => f.ValorTotal ?? 0);

        public bool PossuiValorIndefinido => Faixas.Any(f => f.ValorUnitario == null);

        public bool Acertou(int dezena) => Acertos.Contains(dezena);
    }

    /// <summary>Quantidade de prêmios em uma faixa de acertos.</summary>
    public class FaixaApurada
    {
        public FaixaApurada(int acertos, long quantidade, decimal? valorUnitario)
        {
            Acertos = acertos;
            Quantidade = quantidade;
            ValorUnitario = valorUnitario;
        }

        public int Acertos { get; }

        public long Quantidade { get; }

        /// <summary><c>null</c> quando o valor depende de rateio e não foi informado.</summary>
        public decimal? ValorUnitario { get; }

        public decimal? ValorTotal => ValorUnitario * Quantidade;
    }
}
