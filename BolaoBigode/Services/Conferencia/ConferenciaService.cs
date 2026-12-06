using BolaoBigode.Domain;
using BolaoBigode.Domain.Conferencia;
using BolaoBigode.Domain.Loterias;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Services.Conferencia
{
    /// <summary>Confere jogos contra o resultado de um sorteio.</summary>
    public class ConferenciaService
    {
        private readonly PremiacaoOptions _premiacao;

        public ConferenciaService(IOptions<PremiacaoOptions> premiacao)
        {
            _premiacao = premiacao?.Value ?? new PremiacaoOptions();
        }

        /// <param name="tipo">Modalidade conferida.</param>
        /// <param name="resultado">Dezenas sorteadas, separadas por vírgula.</param>
        /// <param name="jogos">Um jogo por linha ou separados por "|".</param>
        /// <param name="premioPrincipal">Valor da faixa máxima (0 = não informado).</param>
        /// <param name="valoresInformados">
        /// Valor de cada faixa (acertos → valor por aposta) informado pelo administrador;
        /// tem prioridade sobre os valores fixos e o prêmio principal.
        /// </param>
        /// <exception cref="InvalidOperationException">Entrada fora das regras da modalidade (mensagem para o usuário).</exception>
        /// <exception cref="FormatException">Texto com itens não numéricos.</exception>
        public ConferenciaResultado Conferir(TipoConcurso tipo, string resultado, string jogos, decimal premioPrincipal,
            IReadOnlyDictionary<int, decimal> valoresInformados = null)
        {
            var loteria = CatalogoLoterias.Obter(tipo);

            if (!loteria.PermiteConferencia)
            {
                throw new InvalidOperationException($"A conferência não está disponível para {loteria.Nome}.");
            }

            var sorteadas = ListaNumeros.Ler(resultado);
            sorteadas.Sort();

            if (sorteadas.Count != loteria.DezenasSorteadas)
            {
                throw new InvalidOperationException(
                    $"O resultado da {loteria.Nome} deve ter {loteria.DezenasSorteadas} dezenas diferentes; foram informadas {sorteadas.Count}.");
            }

            ValidarIntervalo(loteria, sorteadas, "O resultado");

            var valores = ValoresPorFaixa(loteria, premioPrincipal, valoresInformados);
            var conferidos = new List<JogoConferido>();
            var frequencia = new SortedDictionary<int, long>();
            var numeroJogo = 0;

            foreach (var texto in ListaNumeros.SepararJogos(jogos))
            {
                numeroJogo++;
                var dezenas = ListaNumeros.Ler(texto);
                dezenas.Sort();

                if (dezenas.Count < loteria.DezenasPorAposta)
                {
                    throw new InvalidOperationException(
                        $"O jogo {numeroJogo} tem {dezenas.Count} dezenas diferentes; a {loteria.Nome} exige no mínimo {loteria.DezenasPorAposta}.");
                }

                ValidarIntervalo(loteria, dezenas, $"O jogo {numeroJogo}");

                conferidos.Add(ConferirJogo(loteria, dezenas, sorteadas, valores));

                // Cada dezena aparece em C(n-1, k-1) das apostas simples do desdobramento.
                var vezes = Combinatoria.Combinacoes(dezenas.Count - 1, loteria.DezenasPorAposta - 1);
                foreach (var dezena in dezenas)
                {
                    frequencia[dezena] = frequencia.TryGetValue(dezena, out var atual) ? atual + vezes : vezes;
                }
            }

            if (conferidos.Count == 0)
            {
                throw new InvalidOperationException("Informe ao menos um jogo para conferir.");
            }

            return new ConferenciaResultado(loteria, sorteadas, conferidos, frequencia, valores);
        }

        /// <summary>
        /// Para uma aposta de n dezenas com h acertos, a quantidade de apostas
        /// simples (k dezenas) com exatamente j acertos é C(h, j) × C(n − h, k − j).
        /// </summary>
        private static JogoConferido ConferirJogo(
            Loteria loteria,
            IReadOnlyList<int> dezenas,
            IReadOnlyCollection<int> sorteadas,
            IReadOnlyDictionary<int, decimal?> valores)
        {
            var acertos = dezenas.Where(sorteadas.Contains).ToList();
            var n = dezenas.Count;
            var h = acertos.Count;
            var k = loteria.DezenasPorAposta;

            var faixas = loteria.FaixasPremiadas
                .OrderByDescending(j => j)
                .Select(j => new FaixaApurada(j, Combinatoria.Combinacoes(h, j) * Combinatoria.Combinacoes(n - h, k - j), valores[j]))
                .Where(f => f.Quantidade > 0)
                .ToList();

            return new JogoConferido(dezenas, acertos, Combinatoria.Combinacoes(n, k), faixas);
        }

        private IReadOnlyDictionary<int, decimal?> ValoresPorFaixa(Loteria loteria, decimal premioPrincipal,
            IReadOnlyDictionary<int, decimal> valoresInformados)
        {
            _premiacao.ValoresFixos.TryGetValue(loteria.Tipo, out var fixos);
            var faixaMaxima = loteria.FaixasPremiadas.Max();

            return loteria.FaixasPremiadas.ToDictionary(
                faixa => faixa,
                faixa =>
                {
                    if (valoresInformados != null && valoresInformados.TryGetValue(faixa, out var informado))
                    {
                        return (decimal?)informado;
                    }

                    if (fixos != null && fixos.TryGetValue(faixa, out var valor))
                    {
                        return (decimal?)valor;
                    }

                    return faixa == faixaMaxima && premioPrincipal > 0 ? premioPrincipal : null;
                });
        }

        private static void ValidarIntervalo(Loteria loteria, IEnumerable<int> dezenas, string origem)
        {
            var fora = dezenas.Where(d => d < loteria.DezenaMinima || d > loteria.DezenaMaxima).ToList();

            if (fora.Count > 0)
            {
                throw new InvalidOperationException(
                    $"{origem} tem dezenas fora do intervalo da {loteria.Nome} ({loteria.DezenaMinima} a {loteria.DezenaMaxima}): {string.Join(", ", fora)}.");
            }
        }
    }

    /// <summary>
    /// Seção <c>Premiacao</c> do appsettings: valores das faixas de prêmio fixo
    /// (ex.: Lotofácil 11, 12 e 13 acertos). Faixas ausentes são tratadas como
    /// rateio variável.
    /// </summary>
    public class PremiacaoOptions
    {
        public const string Secao = "Premiacao";

        public Dictionary<TipoConcurso, Dictionary<int, decimal>> ValoresFixos { get; set; } = new();
    }

    internal static class Combinatoria
    {
        /// <summary>Coeficiente binomial C(n, k); zero quando k &lt; 0 ou k &gt; n.</summary>
        public static long Combinacoes(int n, int k)
        {
            if (k < 0 || n < 0 || k > n)
            {
                return 0;
            }

            k = Math.Min(k, n - k);
            long resultado = 1;

            for (var i = 1; i <= k; i++)
            {
                resultado = checked(resultado * (n - k + i) / i);
            }

            return resultado;
        }
    }
}
