using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Domain.Bolao
{
    /// <summary>
    /// Divisão de um valor em centavos, proporcional a pesos (o valor apostado de
    /// cada participante). É o único lugar que reparte dinheiro entre participantes:
    /// o prêmio e o saldo do fundo de reserva usam esta divisão.
    /// </summary>
    public static class Rateio
    {
        /// <summary>
        /// Reparte <paramref name="valor"/> (truncado no centavo) na proporção de
        /// <paramref name="pesos"/>. Cada parte é truncada no centavo e os centavos
        /// que sobram vão, um a um, para as maiores frações (no empate, para quem
        /// vem antes na lista; por isso o concurso monta os participantes sempre na
        /// mesma ordem, pelo nome). A soma das partes é sempre o valor: nenhum centavo
        /// fica sem dono. Pesos zero ou negativos recebem zero.
        /// </summary>
        /// <returns>Uma parte por peso, na mesma ordem.</returns>
        public static decimal[] Dividir(decimal valor, IReadOnlyList<decimal> pesos)
        {
            ArgumentNullException.ThrowIfNull(pesos);

            var partes = new decimal[pesos.Count];
            var totalPesos = pesos.Where(p => p > 0).Sum();
            var centavos = Math.Truncate(Math.Max(0, valor) * 100m);

            if (centavos == 0 || totalPesos <= 0)
            {
                return partes;
            }

            var exatos = pesos.Select(p => p > 0 ? centavos * p / totalPesos : 0m).ToArray();
            var inteiros = exatos.Select(Math.Truncate).ToArray();
            var sobra = (int)(centavos - inteiros.Sum());

            var maioresFracoes = Enumerable.Range(0, pesos.Count)
                .Where(i => pesos[i] > 0)
                .OrderByDescending(i => exatos[i] - inteiros[i])
                .ThenBy(i => i)
                .Take(sobra);

            foreach (var i in maioresFracoes)
            {
                inteiros[i]++;
            }

            for (var i = 0; i < partes.Length; i++)
            {
                partes[i] = inteiros[i] / 100m;
            }

            return partes;
        }
    }
}
