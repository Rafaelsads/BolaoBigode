using BolaoVille.Domain;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace BolaoVille.Services.Extrato
{
    /// <summary>Um lançamento do extrato bancário.</summary>
    public record LancamentoExtrato(
        DateTime DataHora,
        string Documento,
        string Historico,
        string Nome,
        decimal Valor,
        bool Credito,
        decimal Saldo)
    {
        /// <summary>Crédito recebido por PIX (o que interessa ao bolão).</summary>
        public bool EhPixRecebido => Credito && Valor > 0 && Historico.Contains("PIX", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// <c>true</c> quando o valor bate com a coluna de saldo; <c>false</c>
        /// quando não bate (provável erro de leitura); <c>null</c> quando não
        /// há lançamento vizinho para comparar.
        /// </summary>
        public bool? SaldoConfere { get; init; }
    }

    /// <summary>Resultado da leitura do extrato.</summary>
    public class ExtratoLido
    {
        public string Cliente { get; init; }

        public string Periodo { get; init; }

        public decimal? SaldoAnterior { get; init; }

        public IReadOnlyList<LancamentoExtrato> Lancamentos { get; init; } = new List<LancamentoExtrato>();

        /// <summary>Linhas com data que não puderam ser interpretadas (para o usuário revisar).</summary>
        public IReadOnlyList<string> LinhasNaoReconhecidas { get; init; } = new List<string>();

        public IEnumerable<LancamentoExtrato> PixRecebidos => Lancamentos.Where(l => l.EhPixRecebido);
    }

    /// <summary>
    /// Interpreta o texto do "Extrato por período" da CAIXA (app e internet
    /// banking). Tolera os erros mais comuns de OCR: "C" lido como "€",
    /// vírgula decimal ausente e ruído na coluna de CPF/CNPJ mascarado.
    /// </summary>
    public static class ExtratoCaixaParser
    {
        private static readonly CultureInfo PtBr = Brasil.Cultura;

        /// <summary>
        /// data - hora  documento  (histórico + favorecido + CPF)  valor C/D  saldo C/D
        /// </summary>
        private static readonly Regex Lancamento = new(
            @"^(?<data>\d{2}/\d{2}/\d{4})\s*-\s*(?<hora>\d{2}:\d{2}:\d{2})\s+(?<doc>\d{3,10})\s+(?<meio>.+?)\s+" +
            @"(?<valor>\d{1,3}(?:\.?\d{3})*,?\s?\d{2})\s*(?<tipo>[CD€Cc])\S*\s+" +
            @"(?<saldo>-?\d{1,3}(?:\.?\d{3})*,?\s?\d{2})\s*(?<tiposaldo>[CD€Cc])?\S*\s*$",
            RegexOptions.Compiled);

        private static readonly Regex SaldoAnterior = new(
            @"SALDO\s+ANTERIOR\s+R?\$?\s*(?<valor>-?[\d.]+,\d{2})\s*(?<tipo>[CD€])?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>Tamanho do nome do favorecido no extrato da CAIXA.</summary>
        private const int TamanhoMaximoNome = 18;

        private static readonly HashSet<string> Particulas = new(StringComparer.Ordinal) { "de", "da", "do", "dos", "das", "e" };

        private static bool EhRuido(string palavra) =>
            palavra.Length <= 2 && palavra.All(char.IsLower) && !Particulas.Contains(palavra);

        private static readonly Regex ComecaComData = new(@"^\d{2}/\d{2}/\d{4}", RegexOptions.Compiled);

        /// <summary>
        /// Históricos conhecidos da CAIXA, do mais longo para o mais curto.
        /// Desconhecidos são reconhecidos pelas palavras em maiúsculas iniciais.
        /// </summary>
        private static readonly string[] Historicos =
        {
            "PIX RECEBIDO DADOS CONTA",
            "CRED PIX QR COD EST",
            "CRED PIX QR COD DIN",
            "CRED PIX QR COD",
            "CRED PIX CHAVE",
            "DEB PIX QR COD EST",
            "DEB PIX QR COD DIN",
            "DEB PIX QR COD",
            "DEB PIX CHAVE",
            "SALDO DIA"
        };

        public static ExtratoLido Interpretar(IEnumerable<string> linhas)
        {
            var lancamentos = new List<LancamentoExtrato>();
            var naoReconhecidas = new List<string>();
            string cliente = null, periodo = null;
            decimal? saldoAnterior = null;

            foreach (var bruta in linhas ?? Enumerable.Empty<string>())
            {
                var linha = Regex.Replace(bruta ?? string.Empty, @"\s+", " ").Trim();

                if (linha.Length == 0)
                {
                    continue;
                }

                if (cliente == null && linha.StartsWith("Cliente ", StringComparison.OrdinalIgnoreCase))
                {
                    cliente = linha["Cliente ".Length..].Trim();
                    continue;
                }

                if (periodo == null && linha.StartsWith("Período dos lançamentos", StringComparison.OrdinalIgnoreCase))
                {
                    periodo = linha["Período dos lançamentos".Length..].Trim();
                    continue;
                }

                var saldo = SaldoAnterior.Match(linha);
                if (saldoAnterior == null && saldo.Success)
                {
                    saldoAnterior = LerValor(saldo.Groups["valor"].Value) * (saldo.Groups["tipo"].Value == "D" ? -1 : 1);
                    continue;
                }

                if (!ComecaComData.IsMatch(linha))
                {
                    continue;
                }

                var lido = LerLancamento(linha);

                if (lido == null)
                {
                    naoReconhecidas.Add(linha);
                }
                else
                {
                    lancamentos.Add(lido);
                }
            }

            return new ExtratoLido
            {
                Cliente = cliente,
                Periodo = periodo,
                SaldoAnterior = saldoAnterior,
                Lancamentos = ConferirSaldos(lancamentos, saldoAnterior),
                LinhasNaoReconhecidas = naoReconhecidas
            };
        }

        private static LancamentoExtrato LerLancamento(string linha)
        {
            var m = Lancamento.Match(linha);

            if (!m.Success
                || !DateTime.TryParseExact($"{m.Groups["data"].Value} {m.Groups["hora"].Value}", "dd/MM/yyyy HH:mm:ss", PtBr, DateTimeStyles.None, out var dataHora))
            {
                return null;
            }

            var valor = LerValor(m.Groups["valor"].Value);
            var saldo = LerValor(m.Groups["saldo"].Value);

            if (valor == null || saldo == null)
            {
                return null;
            }

            var (historico, nome) = SepararHistoricoENome(m.Groups["meio"].Value);
            var credito = m.Groups["tipo"].Value != "D";
            var saldoNegativo = m.Groups["tiposaldo"].Value == "D";

            return new LancamentoExtrato(dataHora, m.Groups["doc"].Value, historico, nome, valor.Value, credito, saldoNegativo ? -saldo.Value : saldo.Value);
        }

        /// <summary>"CRED PIX CHAVE Fulano de Tal + 449.989%%%" → ("CRED PIX CHAVE", "Fulano de Tal").</summary>
        /// <param name="cortarNome">
        /// Corta o nome em 18 caracteres, como no PDF (o resto é ruído do OCR). Os
        /// arquivos OFX e CSV trazem o texto exato: o nome fica inteiro.
        /// </param>
        internal static (string Historico, string Nome) SepararHistoricoENome(string meio, bool cortarNome = true)
        {
            var historico = Historicos.FirstOrDefault(h => meio.StartsWith(h + " ", StringComparison.Ordinal) || meio == h);
            string resto;

            if (historico != null)
            {
                resto = meio[historico.Length..].Trim();
            }
            else
            {
                // Desconhecido: palavras iniciais só com maiúsculas formam o histórico.
                var palavras = meio.Split(' ');
                var n = palavras.TakeWhile(p => p.Length > 0 && p.All(c => char.IsUpper(c) || char.IsDigit(c))).Count();
                n = Math.Max(1, Math.Min(n, palavras.Length));
                historico = string.Join(" ", palavras.Take(n));
                resto = string.Join(" ", palavras.Skip(n));
            }

            // O nome termina na primeira palavra com números ou símbolos (início do CPF/CNPJ mascarado).
            var palavrasNome = resto.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .TakeWhile(p => p.All(c => char.IsLetter(c) || c is '\'' or '.' or '-') && p.Any(char.IsLetter))
                .ToList();

            // A CAIXA corta o nome do favorecido em 18 caracteres: o que passar disso é ruído do OCR.
            while (cortarNome && palavrasNome.Count > 1 && string.Join(" ", palavrasNome).Length > TamanhoMaximoNome)
            {
                palavrasNome.RemoveAt(palavrasNome.Count - 1);
            }

            // Asteriscos do CPF lidos como letras ("ek", "k") no fim do nome.
            while (cortarNome && palavrasNome.Count > 1 && EhRuido(palavrasNome[^1]))
            {
                palavrasNome.RemoveAt(palavrasNome.Count - 1);
            }

            return (historico, string.Join(" ", palavrasNome));
        }

        /// <summary>"1.234,56" | "25748" (vírgula perdida no OCR) | "20, 00" → decimal.</summary>
        private static decimal? LerValor(string texto)
        {
            var limpo = texto.Replace(" ", string.Empty).Replace(".", string.Empty);

            if (!limpo.Contains(','))
            {
                if (limpo.TrimStart('-').Length < 3)
                {
                    return null;
                }

                limpo = limpo[..^2] + "," + limpo[^2..];
            }

            return decimal.TryParse(limpo, NumberStyles.Number, PtBr, out var valor) ? valor : null;
        }

        /// <summary>
        /// O extrato lista do mais recente para o mais antigo e cada linha traz o
        /// saldo após o lançamento. Logo, o saldo da linha seguinte deve ser o
        /// saldo desta menos o crédito (ou mais o débito). A última linha é
        /// conferida contra o saldo anterior do cabeçalho.
        /// </summary>
        private static List<LancamentoExtrato> ConferirSaldos(List<LancamentoExtrato> lancamentos, decimal? saldoAnterior)
        {
            var conferidos = new List<LancamentoExtrato>(lancamentos.Count);

            for (var i = 0; i < lancamentos.Count; i++)
            {
                var atual = lancamentos[i];
                decimal? saldoAntesDeste = i + 1 < lancamentos.Count ? lancamentos[i + 1].Saldo : saldoAnterior;
                var esperado = atual.Saldo - (atual.Credito ? atual.Valor : -atual.Valor);

                conferidos.Add(atual with { SaldoConfere = saldoAntesDeste.HasValue ? saldoAntesDeste.Value == esperado : null });
            }

            return conferidos;
        }
    }
}
