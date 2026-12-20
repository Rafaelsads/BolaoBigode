using System.Text.RegularExpressions;

namespace BolaoVille.Domain.Bolao
{
    /// <summary>Regras do nome do participante: como reconhecer a mesma pessoa e os tamanhos.</summary>
    public static class NomeParticipante
    {
        /// <summary>Tamanho máximo do nome (o da coluna no banco).</summary>
        public const int TamanhoMaximo = 120;

        /// <summary>
        /// A Caixa corta o nome do pagador em 18 caracteres. A partir deste
        /// tamanho, o nome do extrato pode ser o começo de um nome maior.
        /// </summary>
        public const int TamanhoCortadoNoExtrato = 15;

        /// <summary>
        /// Forma usada para reconhecer a mesma pessoa: minúsculas, sem acentos e
        /// com espaços simples ("  José  Silva" → "jose silva").
        /// </summary>
        public static string Normalizar(string nome) =>
            Regex.Replace(Textos.SemAcentos((nome ?? string.Empty).Trim().ToLowerInvariant()), @"\s+", " ");
    }
}
