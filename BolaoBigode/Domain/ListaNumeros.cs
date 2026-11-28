using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BolaoBigode.Domain
{
    /// <summary>
    /// Leitura das listas de números digitadas pelo usuário ("5, 12,33,").
    /// Centraliza o parsing que antes era repetido (e tratado de formas
    /// diferentes) em cada classe.
    /// </summary>
    public static class ListaNumeros
    {
        private static readonly char[] Separadores = { ',', ';', ' ', '-', '\t' };

        /// <summary>
        /// Converte o texto em números, ignorando espaços, separadores repetidos
        /// e valores duplicados. Texto vazio resulta em lista vazia.
        /// </summary>
        /// <exception cref="FormatException">Quando algum item não é um inteiro.</exception>
        public static List<int> Ler(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return new List<int>();
            }

            var numeros = new List<int>();

            foreach (var parte in texto.Split(Separadores, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(parte, NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
                {
                    throw new FormatException($"\"{parte}\" não é um número inteiro válido.");
                }

                if (!numeros.Contains(numero))
                {
                    numeros.Add(numero);
                }
            }

            return numeros;
        }

        /// <summary>
        /// Separa um bloco de texto em jogos: um por linha ou separados por "|".
        /// </summary>
        public static IEnumerable<string> SepararJogos(string texto) =>
            (texto ?? string.Empty)
                .Split(new[] { '|', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(j => j.Length > 0);
    }
}
