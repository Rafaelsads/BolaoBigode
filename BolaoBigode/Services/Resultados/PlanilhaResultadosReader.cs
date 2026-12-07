using BolaoBigode.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace BolaoBigode.Services.Resultados
{
    /// <summary>Resultado oficial de um concurso, na ordem do sorteio.</summary>
    /// <param name="Extracoes">Uma lista de dezenas por sorteio (a Dupla Sena tem dois).</param>
    public record ResultadoOficial(int Concurso, DateOnly? Data, IReadOnlyList<int[]> Extracoes)
    {
        /// <summary>
        /// Rateio por faixa, quando a fonte o publica (API da Caixa). Vazio na
        /// planilha: a importação mantém o rateio já gravado.
        /// </summary>
        public IReadOnlyList<RateioOficial> Rateio { get; init; } = Array.Empty<RateioOficial>();
    }

    /// <summary>
    /// Lê a planilha de resultados do site asloterias.com.br ("Todos os resultados
    /// ... por ordem de sorteio"): colunas Concurso, Data, bola 1 ... bola N.
    /// O .xlsx é lido direto (zip + XML), sem dependências.
    /// </summary>
    public static class PlanilhaResultadosReader
    {
        private static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";

        /// <exception cref="InvalidOperationException">Arquivo fora do formato esperado (mensagem para o usuário).</exception>
        public static IReadOnlyList<ResultadoOficial> Ler(Stream xlsx, TipoConcurso tipo)
        {
            var loteria = CatalogoLoterias.Obter(tipo);
            var linhas = LerPrimeiraAba(xlsx);

            var iCabecalho = linhas.FindIndex(l => l.TryGetValue(0, out var v) && v.Trim().Equals("Concurso", StringComparison.OrdinalIgnoreCase));
            if (iCabecalho < 0)
            {
                throw new InvalidOperationException("Não encontrei a coluna \"Concurso\". Use o arquivo \"todos os resultados\" do site asloterias.com.br.");
            }

            var colunasBolas = linhas[iCabecalho]
                .Where(c => c.Value.Trim().StartsWith("bola", StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Key)
                .OrderBy(c => c)
                .ToList();

            var porSorteio = loteria.DezenasSorteadas;
            var extracoes = colunasBolas.Count == porSorteio * 2 ? 2 : 1;

            if (colunasBolas.Count != porSorteio * extracoes)
            {
                throw new InvalidOperationException(
                    $"O arquivo tem {colunasBolas.Count} bolas por concurso; a {loteria.Nome} sorteia {porSorteio}. Confira se escolheu a loteria certa.");
            }

            var resultados = new List<ResultadoOficial>();

            foreach (var linha in linhas.Skip(iCabecalho + 1))
            {
                if (!linha.TryGetValue(0, out var textoConcurso) || !int.TryParse(textoConcurso.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var concurso))
                {
                    continue;
                }

                var dezenas = new List<int>();
                foreach (var coluna in colunasBolas)
                {
                    if (linha.TryGetValue(coluna, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                    {
                        dezenas.Add((int)d);
                    }
                }

                if (dezenas.Count != porSorteio * extracoes)
                {
                    throw new InvalidOperationException($"O concurso {concurso} está incompleto na planilha.");
                }

                if (dezenas.Any(d => d < loteria.DezenaMinima || d > loteria.DezenaMaxima))
                {
                    throw new InvalidOperationException($"O concurso {concurso} tem dezenas fora do intervalo da {loteria.Nome}.");
                }

                resultados.Add(new ResultadoOficial(
                    concurso,
                    LerData(linha.GetValueOrDefault(1)),
                    Enumerable.Range(0, extracoes).Select(e => dezenas.Skip(e * porSorteio).Take(porSorteio).ToArray()).ToList()));
            }

            if (resultados.Count == 0)
            {
                throw new InvalidOperationException("Nenhum concurso foi encontrado na planilha.");
            }

            return resultados;
        }

        /// <summary>"26/11/2026" ou número de série do Excel.</summary>
        private static DateOnly? LerData(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return null;
            }

            if (DateOnly.TryParseExact(texto.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
            {
                return data;
            }

            return double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial > 1
                ? DateOnly.FromDateTime(DateTime.FromOADate(serial))
                : null;
        }

        /// <summary>Linhas da primeira aba: índice da coluna (0 = A) → texto da célula.</summary>
        private static List<Dictionary<int, string>> LerPrimeiraAba(Stream xlsx)
        {
            ZipArchive zip;
            try
            {
                zip = new ZipArchive(xlsx, ZipArchiveMode.Read, leaveOpen: true);
            }
            catch (InvalidDataException)
            {
                throw new InvalidOperationException("O arquivo não é uma planilha .xlsx válida.");
            }

            using (zip)
            {
                var compartilhadas = new List<string>();
                var entradaStrings = zip.GetEntry("xl/sharedStrings.xml");
                if (entradaStrings != null)
                {
                    using var s = entradaStrings.Open();
                    compartilhadas = XDocument.Load(s).Root!.Elements(M + "si")
                        .Select(si => string.Concat(si.Descendants(M + "t").Select(t => t.Value)))
                        .ToList();
                }

                var caminhoAba = CaminhoPrimeiraAba(zip);
                var entradaAba = zip.GetEntry(caminhoAba) ?? throw new InvalidOperationException("Planilha sem abas.");
                using var fluxo = entradaAba.Open();
                var linhas = new List<Dictionary<int, string>>();

                foreach (var row in XDocument.Load(fluxo).Descendants(M + "row"))
                {
                    var celulas = new Dictionary<int, string>();
                    foreach (var c in row.Elements(M + "c"))
                    {
                        var referencia = (string)c.Attribute("r") ?? string.Empty;
                        var tipo = (string)c.Attribute("t");
                        var valor = tipo == "inlineStr"
                            ? string.Concat(c.Descendants(M + "t").Select(t => t.Value))
                            : (string)c.Element(M + "v");

                        if (valor == null)
                        {
                            continue;
                        }

                        if (tipo == "s" && int.TryParse(valor, out var i) && i < compartilhadas.Count)
                        {
                            valor = compartilhadas[i];
                        }

                        celulas[Coluna(referencia)] = valor;
                    }

                    linhas.Add(celulas);
                }

                return linhas;
            }
        }

        private static string CaminhoPrimeiraAba(ZipArchive zip)
        {
            using var w = zip.GetEntry("xl/workbook.xml")?.Open() ?? throw new InvalidOperationException("O arquivo não é uma planilha .xlsx válida.");
            var id = (string)XDocument.Load(w).Descendants(M + "sheet").First().Attribute(R + "id");
            using var r = zip.GetEntry("xl/_rels/workbook.xml.rels")!.Open();
            var alvo = (string)XDocument.Load(r).Descendants(Rel + "Relationship").First(x => (string)x.Attribute("Id") == id).Attribute("Target");
            alvo = alvo.TrimStart('/');
            return alvo.StartsWith("xl/", StringComparison.Ordinal) ? alvo : "xl/" + alvo;
        }

        private static int Coluna(string referencia)
        {
            var n = 0;
            foreach (var ch in referencia.TakeWhile(char.IsLetter))
            {
                n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            }

            return n - 1;
        }
    }
}
