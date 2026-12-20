using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace BolaoVille.Domain
{
    /// <summary>Tratamento de texto usado em várias partes do sistema.</summary>
    public static class Textos
    {
        /// <summary>Tira os acentos: "Ação" → "Acao".</summary>
        public static string SemAcentos(string texto)
        {
            var decomposto = (texto ?? string.Empty).Normalize(NormalizationForm.FormD);
            return new string(decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        }

        /// <summary>Sem espaços nas pontas e com espaços simples no meio: "  José   Silva " → "José Silva".</summary>
        public static string EspacosSimples(string texto) => Regex.Replace((texto ?? string.Empty).Trim(), @"\s+", " ");

        /// <summary>
        /// Só letras minúsculas sem acento, números e hífens, para URL e nome de
        /// arquivo: "Mega-Sena 24/2026" → "mega-sena-24-2026".
        /// </summary>
        public static string ParaUrl(string texto) =>
            Regex.Replace(SemAcentos((texto ?? string.Empty).ToLowerInvariant()), "[^a-z0-9]+", "-").Trim('-');

        /// <summary>Os primeiros <paramref name="tamanho"/> caracteres (o tamanho da coluna no banco).</summary>
        public static string Cortar(string texto, int tamanho) =>
            texto == null || texto.Length <= tamanho ? texto : texto[..tamanho];

        /// <summary>"1 PIX", "2 lançamentos", "1.200 apostas".</summary>
        public static string Quantos(long quantidade, string singular, string plural = null) =>
            $"{quantidade.ToString("N0", Brasil.Cultura)} {(quantidade == 1 ? singular : plural ?? singular + "s")}";

        /// <summary>"A", "A e B", "A, B e C".</summary>
        public static string Lista(IReadOnlyList<string> itens) =>
            itens.Count <= 1 ? string.Concat(itens) : string.Join(", ", itens.Take(itens.Count - 1)) + " e " + itens[^1];
    }
}
