using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BolaoBigode.Services.Conversao
{
    /// <summary>Resultado da conversão do texto copiado do site da Caixa.</summary>
    public record ResultadoConversao(IReadOnlyList<string> Jogos, int BlocosInvalidos)
    {
        /// <summary>Jogos no formato da tela de conferência: "1,2,3|" um por linha.</summary>
        public string Texto
        {
            get
            {
                var saida = new StringBuilder();
                foreach (var jogo in Jogos)
                {
                    saida.Append(jogo).Append('|').AppendLine();
                }

                return saida.ToString();
            }
        }
    }

    /// <summary>
    /// Converte a sequência contínua de dezenas da Caixa ("010203|0405...")
    /// para dezenas separadas por vírgula ("1,2,3").
    /// </summary>
    public static class ConversorStringCaixa
    {
        public static ResultadoConversao Converter(string texto)
        {
            var convertidos = new List<string>();
            var invalidos = 0;

            foreach (var bloco in (texto ?? string.Empty).Split(
                         new[] { '|', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var limpo = new string(bloco.Where(c => !char.IsWhiteSpace(c)).ToArray());

                if (limpo.Length == 0)
                {
                    continue;
                }

                // Cada dezena ocupa dois dígitos.
                if (limpo.Length % 2 != 0 || !limpo.All(char.IsAsciiDigit))
                {
                    invalidos++;
                    continue;
                }

                var dezenas = Enumerable.Range(0, limpo.Length / 2)
                                        .Select(i => int.Parse(limpo.AsSpan(i * 2, 2)).ToString());

                convertidos.Add(string.Join(",", dezenas));
            }

            return new ResultadoConversao(convertidos, invalidos);
        }
    }
}
