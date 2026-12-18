using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BolaoVille.Domain
{
    /// <summary>
    /// Leitura de valores em reais digitados pelo usuário. Aceita o formato
    /// brasileiro ("1.234,56", "1234,5", "R$ 10,00") e o ponto como separador
    /// decimal quando não pode ser milhar ("10.50" = 10,50). Recusa o que é
    /// ambíguo, para nunca gravar um valor diferente do pretendido: a leitura
    /// padrão do .NET em pt-BR transforma "10.50" em 1.050,00.
    /// </summary>
    /// <remarks>As mesmas regras estão em wwwroot/js/validacao-ptbr.js (validação no navegador).</remarks>
    public static class ValorDigitado
    {
        /// <summary>Casas decimais aceitas (centavos e percentuais com duas casas).</summary>
        public const int CasasDecimais = 2;

        /// <summary>Maior valor das colunas de dinheiro de PIX, apostas e carteira (numeric(12,2) no banco).</summary>
        public const decimal ValorMaximo = 9_999_999_999.99m;

        /// <summary>
        /// Padrão do atributo <c>pattern</c> dos campos de valor (o navegador já
        /// avisa antes de enviar). Sem sinal: os campos de valor não aceitam negativos.
        /// </summary>
        public const string PadraoHtml = @"\s*(R\$\s*)?((\d+|\d{1,3}(\.\d{3})+)(,\d{1,2})?|\d+\.\d{1,2})\s*";

        public const string DicaFormato = "Valor em reais, ex.: 1.234,56";

        // "1234", "1234,5", "1.234", "1.234,56"
        private static readonly Regex ComVirgula = new(@"^(?<inteiro>\d+|\d{1,3}(?:\.\d{3})+)(?:,(?<decimais>\d+))?$", RegexOptions.Compiled);

        // "10.5", "10.50": ponto como separador decimal (milhar sempre tem três dígitos depois do ponto)
        private static readonly Regex ComPonto = new(@"^(?<inteiro>\d+)\.(?<decimais>\d{1,2})$", RegexOptions.Compiled);

        /// <summary>Lê o valor; <c>false</c> quando o texto está vazio, é ambíguo ou tem mais de duas casas decimais.</summary>
        public static bool TryLer(string texto, out decimal valor)
        {
            valor = 0;

            if (string.IsNullOrWhiteSpace(texto))
            {
                return false;
            }

            var limpo = Regex.Replace(texto, @"\s", string.Empty);

            if (limpo.StartsWith("R$", StringComparison.OrdinalIgnoreCase))
            {
                limpo = limpo[2..];
            }

            var negativo = limpo.StartsWith('-');
            if (negativo)
            {
                limpo = limpo[1..];
            }

            var m = ComVirgula.Match(limpo);
            if (!m.Success)
            {
                m = ComPonto.Match(limpo);
            }

            if (!m.Success)
            {
                return false;
            }

            var decimais = m.Groups["decimais"].Value;
            if (decimais.Length > CasasDecimais)
            {
                return false;
            }

            var invariante = m.Groups["inteiro"].Value.Replace(".", string.Empty)
                + (decimais.Length > 0 ? "." + decimais : string.Empty);

            if (!decimal.TryParse(invariante, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valor))
            {
                return false;
            }

            valor = negativo ? -valor : valor;
            return true;
        }
    }
}
