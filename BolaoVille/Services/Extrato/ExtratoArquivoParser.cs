using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace BolaoVille.Services.Extrato
{
    /// <summary>Formato do arquivo de extrato enviado.</summary>
    public enum FormatoExtrato
    {
        Desconhecido,
        Pdf,
        Ofx,
        Csv
    }

    /// <summary>
    /// Extrato exportado em OFX (Money/Quicken) ou CSV (planilha): o texto vem
    /// pronto, sem OCR, e o nome do pagador não é cortado. Os lançamentos são os
    /// mesmos do PDF (<see cref="LancamentoExtrato"/>) e passam pela mesma revisão.
    /// </summary>
    public static class ExtratoArquivoParser
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>Pelo conteúdo (o nome do arquivo só desempata o CSV).</summary>
        public static FormatoExtrato Detectar(byte[] inicio, string nomeArquivo)
        {
            ArgumentNullException.ThrowIfNull(inicio);

            if (inicio.Length >= 5 && inicio[0] == '%' && inicio[1] == 'P' && inicio[2] == 'D' && inicio[3] == 'F' && inicio[4] == '-')
            {
                return FormatoExtrato.Pdf;
            }

            var texto = Encoding.Latin1.GetString(inicio);

            if (texto.Contains("OFXHEADER", StringComparison.OrdinalIgnoreCase) || texto.Contains("<OFX>", StringComparison.OrdinalIgnoreCase))
            {
                return FormatoExtrato.Ofx;
            }

            var extensao = Path.GetExtension(nomeArquivo ?? string.Empty);
            var pareceCsv = texto.Contains(';') || texto.Contains(',');

            return pareceCsv && (extensao.Equals(".csv", StringComparison.OrdinalIgnoreCase) || extensao.Equals(".txt", StringComparison.OrdinalIgnoreCase))
                ? FormatoExtrato.Csv
                : FormatoExtrato.Desconhecido;
        }

        /// <summary>UTF-8 quando válido; senão Latin-1 (os bancos ainda exportam em Windows-1252).</summary>
        public static string LerTexto(byte[] conteudo)
        {
            ArgumentNullException.ThrowIfNull(conteudo);

            try
            {
                return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(conteudo).TrimStart('\uFEFF');
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Latin1.GetString(conteudo);
            }
        }

        // ------------------------------------------------------------------
        // OFX
        // ------------------------------------------------------------------

        private static readonly Regex Transacao = new(@"<STMTTRN>(?<corpo>.*?)(?:</STMTTRN>|(?=<STMTTRN>)|(?=</BANKTRANLIST>))",
            RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

        /// <summary>
        /// Lê os &lt;STMTTRN&gt; do OFX 1.x (SGML, sem fechar as marcas) ou 2.x (XML).
        /// Documento: CHECKNUM, REFNUM ou FITID; histórico e nome: MEMO e NAME.
        /// </summary>
        /// <exception cref="InvalidOperationException">Arquivo sem lançamentos.</exception>
        public static ExtratoLido InterpretarOfx(string texto)
        {
            var lancamentos = new List<LancamentoExtrato>();
            var naoReconhecidas = new List<string>();

            foreach (Match m in Transacao.Matches(texto ?? string.Empty))
            {
                var corpo = m.Groups["corpo"].Value;
                var data = LerDataOfx(Campo(corpo, "DTPOSTED"));
                var valor = decimal.TryParse(Campo(corpo, "TRNAMT")?.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : (decimal?)null;

                if (data == null || valor == null)
                {
                    naoReconhecidas.Add(Regex.Replace(corpo, @"\s+", " ").Trim());
                    continue;
                }

                var documento = Primeiro(Campo(corpo, "CHECKNUM"), Campo(corpo, "REFNUM"), Campo(corpo, "FITID")) ?? string.Empty;
                var memo = Campo(corpo, "MEMO") ?? string.Empty;
                var nome = Campo(corpo, "NAME") ?? string.Empty;
                var meio = nome.Length == 0 || memo.Contains(nome, StringComparison.OrdinalIgnoreCase) ? memo : $"{memo} {nome}".Trim();

                lancamentos.Add(Lancamento(data.Value, documento, meio, valor.Value));
            }

            return Resultado(lancamentos, naoReconhecidas);
        }

        private static string Campo(string corpo, string marca)
        {
            var m = Regex.Match(corpo, $@"<{marca}>\s*(?<valor>[^<\r\n]*)", RegexOptions.IgnoreCase);
            var valor = m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups["valor"].Value).Trim() : null;
            return string.IsNullOrEmpty(valor) ? null : valor;
        }

        /// <summary>"20261127130105[-3:BRT]" ou "20261127" (sem hora: meia-noite).</summary>
        private static DateTime? LerDataOfx(string texto)
        {
            var digitos = new string((texto ?? string.Empty).TakeWhile(char.IsDigit).ToArray());

            if (digitos.Length >= 14 && DateTime.TryParseExact(digitos[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var completa))
            {
                return completa;
            }

            return digitos.Length >= 8 && DateTime.TryParseExact(digitos[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)
                ? dia
                : null;
        }

        // ------------------------------------------------------------------
        // CSV
        // ------------------------------------------------------------------

        private static readonly string[] ColunasData = { "data", "data_mov", "datamov", "data mov", "data lancamento", "data do lancamento", "dt" };
        private static readonly string[] ColunasHora = { "hora", "horario" };
        private static readonly string[] ColunasDocumento = { "nr_doc", "nrdoc", "documento", "doc", "nr doc", "numero do documento", "n documento" };
        private static readonly string[] ColunasHistorico = { "historico", "descricao", "lancamento", "memo" };
        private static readonly string[] ColunasNome = { "nome", "favorecido", "pagador", "remetente", "origem" };
        private static readonly string[] ColunasValor = { "valor", "valor (r$)", "valor r$", "quantia" };
        private static readonly string[] ColunasTipo = { "deb_cred", "debcred", "deb/cred", "tipo", "natureza", "c/d", "d/c" };

        /// <summary>
        /// Lê o CSV pela linha de títulos (separador ";" ou ","), como o da CAIXA
        /// ("Conta";"Data_Mov";"Nr_Doc";"Historico";"Valor";"Deb_Cred"). Precisa
        /// das colunas de data, histórico e valor; o débito vem da coluna C/D ou do
        /// sinal do valor.
        /// </summary>
        /// <exception cref="InvalidOperationException">Sem as colunas necessárias ou sem lançamentos.</exception>
        public static ExtratoLido InterpretarCsv(string texto)
        {
            var linhas = (texto ?? string.Empty).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
            var indiceTitulos = linhas.FindIndex(l => Normalizar(l).Contains("valor") && (Normalizar(l).Contains("data") || Normalizar(l).Contains("dt")));

            if (indiceTitulos < 0)
            {
                throw new InvalidOperationException("O CSV não tem a linha de títulos com as colunas de data e valor.");
            }

            var separador = linhas[indiceTitulos].Count(c => c == ';') >= linhas[indiceTitulos].Count(c => c == ',') ? ';' : ',';
            var titulos = Dividir(linhas[indiceTitulos], separador).Select(Normalizar).ToList();
            int Coluna(string[] nomes) => titulos.FindIndex(t => nomes.Contains(t));

            var (cData, cHora, cDoc, cHist, cNome, cValor, cTipo) =
                (Coluna(ColunasData), Coluna(ColunasHora), Coluna(ColunasDocumento), Coluna(ColunasHistorico),
                 Coluna(ColunasNome), Coluna(ColunasValor), Coluna(ColunasTipo));

            if (cData < 0 || cValor < 0 || cHist < 0)
            {
                throw new InvalidOperationException("O CSV precisa das colunas de data, histórico (ou descrição) e valor.");
            }

            var lancamentos = new List<LancamentoExtrato>();
            var naoReconhecidas = new List<string>();

            foreach (var linha in linhas.Skip(indiceTitulos + 1))
            {
                var celulas = Dividir(linha, separador);
                string Celula(int i) => i >= 0 && i < celulas.Count ? celulas[i].Trim() : string.Empty;

                var data = LerDataCsv(Celula(cData), Celula(cHora));
                var valor = LerValorCsv(Celula(cValor));

                if (data == null || valor == null)
                {
                    // Linhas de saldo e totais não têm data ou valor: só as que parecem lançamento vão para a revisão.
                    if (data != null)
                    {
                        naoReconhecidas.Add(linha);
                    }

                    continue;
                }

                var tipo = Celula(cTipo).ToUpperInvariant();
                var debito = tipo.StartsWith('D') || (tipo.Length == 0 && valor < 0);
                var nome = Celula(cNome);
                var historico = Celula(cHist);
                var assinado = debito ? -Math.Abs(valor.Value) : Math.Abs(valor.Value);

                // Com a coluna de nome, histórico e nome já vêm separados.
                lancamentos.Add(nome.Length > 0
                    ? new LancamentoExtrato(data.Value, Limitar(Celula(cDoc), 20), Limitar(historico, 60), Limitar(nome, 120), Math.Abs(assinado), assinado >= 0, 0m)
                    : Lancamento(data.Value, Celula(cDoc), historico, assinado));
            }

            return Resultado(lancamentos, naoReconhecidas);
        }

        private static List<string> Dividir(string linha, char separador)
        {
            var celulas = new List<string>();
            var atual = new StringBuilder();
            var aspas = false;

            for (var i = 0; i < linha.Length; i++)
            {
                var c = linha[i];

                if (c == '"')
                {
                    if (aspas && i + 1 < linha.Length && linha[i + 1] == '"')
                    {
                        atual.Append('"');
                        i++;
                    }
                    else
                    {
                        aspas = !aspas;
                    }
                }
                else if (c == separador && !aspas)
                {
                    celulas.Add(atual.ToString());
                    atual.Clear();
                }
                else
                {
                    atual.Append(c);
                }
            }

            celulas.Add(atual.ToString());
            return celulas;
        }

        /// <summary>"Histórico" → "historico", "Data_Mov" → "data_mov".</summary>
        private static string Normalizar(string texto)
        {
            var decomposto = (texto ?? string.Empty).Trim().Trim('"').Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var semAcento = new string(decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
            return Regex.Replace(semAcento.Replace("º", string.Empty).Replace("°", string.Empty), @"\s+", " ").Trim();
        }

        private static readonly string[] FormatosData =
        {
            "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy - HH:mm:ss", "dd/MM/yyyy",
            "yyyyMMdd", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "dd/MM/yy"
        };

        private static DateTime? LerDataCsv(string data, string hora)
        {
            var texto = string.IsNullOrEmpty(hora) ? data : $"{data} {hora}";
            return DateTime.TryParseExact(texto.Trim(), FormatosData, PtBr, DateTimeStyles.None, out var lida) ? lida : null;
        }

        /// <summary>"1.234,56", "-25,00", "1234.56" ou "R$ 20,00".</summary>
        private static decimal? LerValorCsv(string texto)
        {
            var limpo = texto.Replace("R$", string.Empty).Replace(" ", string.Empty).Replace("\u00A0", string.Empty);

            if (limpo.Length == 0)
            {
                return null;
            }

            // Com vírgula, ela é a decimal (pt-BR); só com ponto, o ponto é a decimal.
            return limpo.Contains(',')
                ? decimal.TryParse(limpo, NumberStyles.Number, PtBr, out var br) ? br : null
                : decimal.TryParse(limpo, NumberStyles.Number, CultureInfo.InvariantCulture, out var inv) ? inv : null;
        }

        // ------------------------------------------------------------------

        private static LancamentoExtrato Lancamento(DateTime data, string documento, string meio, decimal valor)
        {
            var (historico, nome) = ExtratoCaixaParser.SepararHistoricoENome(Regex.Replace(meio ?? string.Empty, @"\s+", " ").Trim(), cortarNome: false);
            return new LancamentoExtrato(data, Limitar(documento, 20), Limitar(historico, 60), Limitar(nome, 120), Math.Abs(valor), valor >= 0, 0m);
        }

        private static ExtratoLido Resultado(List<LancamentoExtrato> lancamentos, List<string> naoReconhecidas)
        {
            if (lancamentos.Count == 0)
            {
                throw new InvalidOperationException("Nenhum lançamento encontrado no arquivo do extrato.");
            }

            lancamentos = ComDocumento(lancamentos);

            var inicio = lancamentos.Min(l => l.DataHora);
            var fim = lancamentos.Max(l => l.DataHora);

            return new ExtratoLido
            {
                Periodo = $"{inicio.ToString("dd/MM/yyyy", PtBr)} a {fim.ToString("dd/MM/yyyy", PtBr)}",
                Lancamentos = lancamentos,
                LinhasNaoReconhecidas = naoReconhecidas
            };
        }

        /// <summary>
        /// O documento identifica o PIX contra a importação repetida. Sem ele no
        /// arquivo, vira um código fixo do dia, valor e texto (mais a ordem entre
        /// lançamentos iguais): o mesmo arquivo lido de novo dá o mesmo código.
        /// </summary>
        private static List<LancamentoExtrato> ComDocumento(List<LancamentoExtrato> lancamentos)
        {
            var repetidos = new Dictionary<string, int>();
            var resultado = new List<LancamentoExtrato>(lancamentos.Count);

            foreach (var l in lancamentos)
            {
                if (!string.IsNullOrWhiteSpace(l.Documento))
                {
                    resultado.Add(l);
                    continue;
                }

                var chave = $"{l.DataHora:yyyyMMddHHmmss}|{l.Valor.ToString(CultureInfo.InvariantCulture)}|{l.Credito}|{l.Historico}|{l.Nome}";
                var ordem = repetidos[chave] = repetidos.GetValueOrDefault(chave) + 1;
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(chave)))[..10];
                resultado.Add(l with { Documento = $"A{hash}{ordem}" });
            }

            return resultado;
        }

        private static string Primeiro(params string[] valores) => valores.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        private static string Limitar(string texto, int tamanho) =>
            string.IsNullOrEmpty(texto) || texto.Length <= tamanho ? texto ?? string.Empty : texto[..tamanho];
    }
}
