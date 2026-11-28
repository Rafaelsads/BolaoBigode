using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Services.Geracao
{
    /// <summary>
    /// Perfil estatístico extraído dos sorteios históricos de uma loteria.
    /// As faixas são calculadas a partir da própria janela de histórico
    /// escolhida pelo usuário, em vez de usar valores fixos.
    /// </summary>
    public class PerfilHistorico
    {
        private const int PercentilSomaInferior = 10;
        private const int PercentilSomaSuperior = 90;

        private readonly Dictionary<int, int> _afinidadePares;

        public PerfilHistorico(
            IReadOnlyList<IReadOnlyList<int>> historico,
            int dezenaMinima,
            int dezenaMaxima,
            int dezenasPorSorteio,
            int dezenasPorJogo)
        {
            if (historico == null || historico.Count == 0)
            {
                throw new InvalidOperationException(
                    "Não há sorteios válidos no período informado para montar o perfil estatístico.");
            }

            DezenaMinima = dezenaMinima;
            DezenaMaxima = dezenaMaxima;
            TotalSorteios = historico.Count;
            UltimoSorteio = historico[0].OrderBy(numero => numero).ToList();

            var frequencia = Enumerable.Range(dezenaMinima, dezenaMaxima - dezenaMinima + 1)
                                       .ToDictionary(numero => numero, _ => 0);

            foreach (var jogo in historico)
            {
                foreach (var numero in jogo)
                {
                    if (frequencia.ContainsKey(numero))
                    {
                        frequencia[numero]++;
                    }
                }
            }

            Frequencia = frequencia;
            Atraso = CalcularAtrasos(historico, dezenaMinima, dezenaMaxima);
            MediaFrequencia = Frequencia.Values.Average();
            DesvioFrequencia = CalcularDesvio(Frequencia.Values, MediaFrequencia);
            MediaAtraso = Atraso.Values.Average();
            DesvioAtraso = CalcularDesvio(Atraso.Values, MediaAtraso);

            var fatorSoma = dezenasPorSorteio > 0
                ? (double)dezenasPorJogo / dezenasPorSorteio
                : 1d;

            var somas = historico.Select(jogo => jogo.Sum()).OrderBy(soma => soma).ToList();

            SomaMinima = (int)Math.Floor(Percentil(somas, PercentilSomaInferior) * fatorSoma);
            SomaMaxima = (int)Math.Ceiling(Percentil(somas, PercentilSomaSuperior) * fatorSoma);
            SomaMinimaAbsoluta = (int)Math.Floor(somas[0] * fatorSoma);
            SomaMaximaAbsoluta = (int)Math.Ceiling(somas[somas.Count - 1] * fatorSoma);

            _afinidadePares = CalcularAfinidadePares(historico);
            AfinidadeMaxima = _afinidadePares.Count == 0 ? 0 : _afinidadePares.Values.Max();
        }

        public int DezenaMinima { get; }

        public int DezenaMaxima { get; }

        public int TotalSorteios { get; }

        public IReadOnlyList<int> UltimoSorteio { get; }

        public IReadOnlyDictionary<int, int> Frequencia { get; }

        public IReadOnlyDictionary<int, int> Atraso { get; }

        public double MediaFrequencia { get; }

        public double DesvioFrequencia { get; }

        public double MediaAtraso { get; }

        public double DesvioAtraso { get; }

        /// <summary>
        /// Faixa central (percentis 10 e 90) das somas do histórico, projetada
        /// para a quantidade de dezenas do jogo.
        /// </summary>
        public int SomaMinima { get; }

        public int SomaMaxima { get; }

        /// <summary>
        /// Menor e maior soma observadas no histórico, usadas apenas no
        /// primeiro nível de relaxamento.
        /// </summary>
        public int SomaMinimaAbsoluta { get; }

        public int SomaMaximaAbsoluta { get; }

        public int AfinidadeMaxima { get; }

        /// <summary>
        /// Peso que combina frequência e atraso da dezena no histórico.
        /// Dezenas mais frequentes e mais atrasadas recebem um pequeno bônus.
        /// O peso é uma heurística de diversificação, não uma previsão.
        /// </summary>
        public double PesoHistorico(int dezena)
        {
            var zFrequencia = CalcularZScore(
                Frequencia.TryGetValue(dezena, out var frequencia) ? frequencia : 0,
                MediaFrequencia,
                DesvioFrequencia);

            var zAtraso = CalcularZScore(
                Atraso.TryGetValue(dezena, out var atraso) ? atraso : 0,
                MediaAtraso,
                DesvioAtraso);

            return Math.Max(0.15, 1 + (0.30 * zFrequencia) + (0.15 * zAtraso));
        }

        /// <summary>
        /// Afinidade média entre a dezena e as dezenas já escolhidas, normalizada
        /// entre 0 e 1. Representa quantas vezes esses pares saíram juntos.
        /// </summary>
        public double AfinidadeNormalizada(int dezena, IEnumerable<int> selecionadas)
        {
            if (selecionadas == null || AfinidadeMaxima <= 0)
            {
                return 0;
            }

            var total = 0;
            var quantidade = 0;

            foreach (var outraDezena in selecionadas)
            {
                total += ObterAfinidade(dezena, outraDezena);
                quantidade++;
            }

            if (quantidade == 0)
            {
                return 0;
            }

            return (double)total / quantidade / AfinidadeMaxima;
        }

        public int ObterAfinidade(int primeira, int segunda)
        {
            return _afinidadePares.TryGetValue(ChavePar(primeira, segunda), out var afinidade)
                ? afinidade
                : 0;
        }

        private static Dictionary<int, int> CalcularAtrasos(
            IReadOnlyList<IReadOnlyList<int>> historico,
            int dezenaMinima,
            int dezenaMaxima)
        {
            var atrasos = Enumerable.Range(dezenaMinima, dezenaMaxima - dezenaMinima + 1)
                                    .ToDictionary(numero => numero, _ => historico.Count);

            for (var indice = 0; indice < historico.Count; indice++)
            {
                foreach (var numero in historico[indice])
                {
                    if (atrasos.TryGetValue(numero, out var atraso) && atraso == historico.Count)
                    {
                        atrasos[numero] = indice;
                    }
                }
            }

            return atrasos;
        }

        private static Dictionary<int, int> CalcularAfinidadePares(
            IReadOnlyList<IReadOnlyList<int>> historico)
        {
            var afinidades = new Dictionary<int, int>();

            foreach (var jogo in historico)
            {
                var dezenas = jogo.OrderBy(numero => numero).ToList();

                for (var i = 0; i < dezenas.Count; i++)
                {
                    for (var j = i + 1; j < dezenas.Count; j++)
                    {
                        var chave = ChavePar(dezenas[i], dezenas[j]);
                        afinidades[chave] = afinidades.TryGetValue(chave, out var total)
                            ? total + 1
                            : 1;
                    }
                }
            }

            return afinidades;
        }

        private static int ChavePar(int primeira, int segunda)
        {
            var menor = Math.Min(primeira, segunda);
            var maior = Math.Max(primeira, segunda);
            return (menor * 100) + maior;
        }

        private static double CalcularDesvio(IEnumerable<int> valores, double media)
        {
            var lista = valores.ToList();

            if (lista.Count == 0)
            {
                return 0;
            }

            var variancia = lista.Sum(valor => Math.Pow(valor - media, 2)) / lista.Count;
            return Math.Sqrt(variancia);
        }

        private static double CalcularZScore(int valor, double media, double desvio)
        {
            if (desvio <= 0)
            {
                return 0;
            }

            return Math.Clamp((valor - media) / desvio, -2, 2);
        }

        private static int Percentil(IReadOnlyList<int> valores, int percentual)
        {
            if (valores.Count == 0)
            {
                return 0;
            }

            var indice = (int)Math.Floor((valores.Count - 1) * (percentual / 100d));
            return valores[Math.Clamp(indice, 0, valores.Count - 1)];
        }
    }
}
