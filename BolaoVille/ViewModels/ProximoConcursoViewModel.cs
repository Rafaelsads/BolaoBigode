using BolaoVille.Domain.Loterias;
using System;
using System.Globalization;

namespace BolaoVille.ViewModels
{
    /// <summary>Próximo concurso de uma modalidade ("jogo em aberto" na Caixa), pronto para exibir.</summary>
    public class ProximoConcursoViewModel
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

        public ProximoConcurso Proximo { get; init; }

        /// <summary>Data do sorteio: "hoje", "amanhã" ou "sáb 06/12".</summary>
        public string DataTexto { get; init; }

        /// <summary>
        /// O próximo concurso divulgado, se ainda estiver em aberto: posterior ao
        /// último resultado do histórico e com sorteio de hoje em diante. Evita
        /// exibir um "próximo" vencido quando a atualização está parada.
        /// </summary>
        /// <returns><c>null</c> quando não há próximo concurso válido.</returns>
        public static ProximoConcursoViewModel Criar(ProximoConcurso proximo, int ultimoNoHistorico, DateOnly hoje)
        {
            if (proximo == null || proximo.Numero <= ultimoNoHistorico || proximo.Data < hoje)
            {
                return null;
            }

            return new ProximoConcursoViewModel
            {
                Proximo = proximo,
                DataTexto = proximo.Data switch
                {
                    null => null,
                    var d when d == hoje => "hoje",
                    var d when d == hoje.AddDays(1) => "amanhã",
                    var d => d.Value.ToString("ddd dd/MM", Cultura)
                }
            };
        }

        /// <summary>Hoje no horário de Brasília (sem horário de verão desde 2019).</summary>
        public static DateOnly HojeNoBrasil(TimeProvider relogio = null) =>
            DateOnly.FromDateTime((relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime.AddHours(-3));

        /// <summary>Estimativa resumida, como a Caixa divulga: "R$ 1 bilhão", "R$ 130 milhões", "R$ 1,5 milhão", "R$ 600 mil".</summary>
        public string ValorEstimadoTexto => Resumir(Proximo.ValorEstimado);

        public static string Resumir(decimal valor)
        {
            // 999.999.999 arredonda para "1 bilhão", não "1.000 milhões".
            if (valor >= 999_500_000m)
            {
                var bilhoes = Arredondar(valor / 1_000_000_000m);
                return $"R$ {Numero(bilhoes)} {(bilhoes < 2 ? "bilhão" : "bilhões")}";
            }

            // 999.999 arredonda para "1 milhão", não "1.000 mil".
            if (valor >= 999_500m)
            {
                var milhoes = Arredondar(valor / 1_000_000m);
                return $"R$ {Numero(milhoes)} {(milhoes < 2 ? "milhão" : "milhões")}";
            }

            if (valor >= 1_000m)
            {
                return $"R$ {Numero(Arredondar(valor / 1_000m))} mil";
            }

            return valor.ToString("C", Cultura);
        }

        private static decimal Arredondar(decimal v) => Math.Round(v, v >= 100 ? 0 : 1, MidpointRounding.AwayFromZero);

        private static string Numero(decimal v) => v.ToString(v % 1 == 0 ? "N0" : "N1", Cultura);
    }
}
