using System;

namespace BolaoVille.Domain.Conferencia
{
    /// <summary>Contagem de combinações (jogos com mais dezenas que o mínimo valem várias apostas).</summary>
    public static class Combinatoria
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
