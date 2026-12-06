using BolaoBigode.Domain.Loterias;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace BolaoBigode.Services.Comprovantes
{
    /// <summary>Lê as apostas do comprovante de compra das Loterias Online da Caixa.</summary>
    public interface ILeitorComprovante
    {
        /// <exception cref="InvalidOperationException">PDF ilegível ou sem apostas (mensagem para o usuário).</exception>
        ComprovanteLido Ler(Stream pdf);
    }

    /// <summary>Aposta encontrada no comprovante.</summary>
    /// <param name="Loteria">Modalidade; <c>null</c> quando o nome no PDF não é reconhecido.</param>
    /// <param name="Dezenas">Dezenas em ordem crescente.</param>
    public sealed record ApostaComprovante(TipoConcurso? Loteria, int? Concurso, IReadOnlyList<int> Dezenas, string Situacao)
    {
        private static readonly Regex NaoEfetivada = new(@"n.?o\s*efetiv|cancel|devol", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Só "Não Efetivada", cancelada ou devolvida ficam de fora. A situação
        /// às vezes sai truncada no PDF ("Ef ti d"); "Em Processamento" aparece
        /// em comprovantes salvos antes de a compra terminar.
        /// </summary>
        public bool Efetivada => Situacao == null || !NaoEfetivada.IsMatch(Situacao);

        public string Texto => string.Join(",", Dezenas);
    }

    public sealed class ComprovanteLido
    {
        /// <summary>"Número da Compra" do comprovante (identifica a compra na Caixa).</summary>
        public string NumeroCompra { get; init; }

        public IReadOnlyList<ApostaComprovante> Apostas { get; init; } = new List<ApostaComprovante>();
    }

    /// <summary>Palavra do PDF com a posição (origem no canto inferior esquerdo, como no PDF).</summary>
    internal readonly record struct PalavraPdf(string Texto, double Esquerda, double Base);

    /// <summary>
    /// O comprovante ("Detalhamento da compra", salvo pelo navegador em PDF) é
    /// uma tabela: dezenas à esquerda e, na coluna "Concurso", o número do
    /// concurso, a situação e o valor da aposta. Apostas com muitas dezenas
    /// ocupam mais de uma linha, e a linha do concurso fica centralizada entre
    /// elas; por isso a leitura usa a posição das palavras, não só o texto.
    /// </summary>
    public sealed class LeitorComprovanteCaixa : ILeitorComprovante
    {
        private const int MaximoPaginas = 200;

        /// <summary>Palavras com diferença de altura menor que isto estão na mesma linha.</summary>
        private const double ToleranciaLinha = 2.5;

        /// <summary>Linha de dezenas alinhada com a linha do concurso (aposta de uma linha só).</summary>
        private const double ToleranciaAlinhada = 4;

        /// <summary>
        /// Distância máxima entre uma linha de dezenas e a linha do seu concurso
        /// (que fica centralizada no bloco da aposta). Linhas mais distantes são
        /// pedaços de aposta cortada na quebra de página.
        /// </summary>
        private const double DistanciaMaximaConcurso = 35;

        private static readonly Regex Dezena = new(@"^\d{2}$", RegexOptions.Compiled);
        private static readonly Regex NumeroConcurso = new(@"^\d{3,5}$", RegexOptions.Compiled);
        private static readonly Regex NumeroCompra = new(@"Compra:\s*(\d{5,})", RegexOptions.Compiled);

        private readonly ILogger<LeitorComprovanteCaixa> _logger;

        public LeitorComprovanteCaixa(ILogger<LeitorComprovanteCaixa> logger)
        {
            _logger = logger;
        }

        public ComprovanteLido Ler(Stream pdf)
        {
            ArgumentNullException.ThrowIfNull(pdf);

            using var memoria = new MemoryStream();
            pdf.CopyTo(memoria);

            PdfDocument documento;
            try
            {
                documento = PdfDocument.Open(memoria.ToArray());
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "PDF de comprovante inválido");
                throw new InvalidOperationException("Não foi possível abrir o PDF do comprovante.");
            }

            var paginas = new List<IReadOnlyList<PalavraPdf>>();

            using (documento)
            {
                if (documento.NumberOfPages > MaximoPaginas)
                {
                    throw new InvalidOperationException($"O comprovante tem {documento.NumberOfPages} páginas; o limite é {MaximoPaginas}.");
                }

                foreach (var pagina in documento.GetPages())
                {
                    paginas.Add(pagina.GetWords()
                        .Select(p => new PalavraPdf(p.Text, p.BoundingBox.Left, p.BoundingBox.Bottom))
                        .ToList());
                }
            }

            if (paginas.All(p => p.Count == 0))
            {
                throw new InvalidOperationException(
                    "O PDF não tem texto (é uma imagem ou foto). Envie o PDF salvo pelo navegador na tela " +
                    "\"Detalhamento da compra\" das Loterias Online da Caixa.");
            }

            var lido = Interpretar(paginas);

            if (lido.Apostas.Count == 0)
            {
                throw new InvalidOperationException(
                    "Nenhuma aposta foi encontrada no PDF. Envie o comprovante da tela \"Detalhamento da compra\" das Loterias Online da Caixa.");
            }

            return lido;
        }

        // ------------------------------------------------------------------
        // Interpretação (independente do PdfPig, para os testes)
        // ------------------------------------------------------------------

        private sealed record LinhaDezenas(int Pagina, double Base, List<int> Dezenas, TipoConcurso? Loteria);

        private sealed record LinhaConcurso(int Pagina, double Base, int? Concurso, string Situacao);

        private sealed class Bloco
        {
            public int Pagina;
            public LinhaConcurso Marca;
            public TipoConcurso? Loteria;
            public readonly List<LinhaDezenas> Linhas = new();

            /// <summary>Pedaço de aposta cortada na quebra de página.</summary>
            public bool Parcial => Marca == null || (Linhas.Count == 1 && Math.Abs(Linhas[0].Base - Marca.Base) > ToleranciaAlinhada);

            public List<int> Dezenas => Linhas.SelectMany(l => l.Dezenas).ToList();
        }

        internal static ComprovanteLido Interpretar(IReadOnlyList<IReadOnlyList<PalavraPdf>> paginas)
        {
            string numeroCompra = null;
            TipoConcurso? loteria = null;
            double? colunaConcurso = null;
            var naTabela = false;

            var linhasDezenas = new List<LinhaDezenas>();
            var marcas = new List<LinhaConcurso>();

            for (var p = 0; p < paginas.Count; p++)
            {
                foreach (var linha in AgruparLinhas(paginas[p]))
                {
                    var texto = string.Join(" ", linha.Select(w => w.Texto));

                    if (numeroCompra == null && NumeroCompra.Match(texto) is { Success: true } compra && texto.Contains("mero", StringComparison.Ordinal))
                    {
                        numeroCompra = compra.Groups[1].Value;
                        continue;
                    }

                    // Cabeçalho da tabela: "<Loteria>  Concurso  Situação da Aposta  Valor da Aposta"
                    var cabecalho = linha.FindIndex(w => w.Texto == "Concurso");
                    if (cabecalho > 0 && linha.Skip(cabecalho).Any(w => w.Texto == "Aposta"))
                    {
                        loteria = IdentificarLoteria(string.Join(" ", linha.Take(cabecalho).Select(w => w.Texto)));
                        colunaConcurso = linha[cabecalho].Esquerda;
                        naTabela = true;
                        continue;
                    }

                    if (linha[0].Texto.StartsWith("Total", StringComparison.OrdinalIgnoreCase))
                    {
                        naTabela = false;
                        continue;
                    }

                    if (!naTabela || colunaConcurso == null)
                    {
                        continue;
                    }

                    var limite = colunaConcurso.Value - 5;
                    var esquerda = linha.Where(w => w.Esquerda < limite).ToList();
                    var direita = linha.Where(w => w.Esquerda >= limite).ToList();
                    var baseLinha = linha.Average(w => w.Base);

                    if (esquerda.Count > 0 && esquerda.All(w => Dezena.IsMatch(w.Texto)))
                    {
                        linhasDezenas.Add(new LinhaDezenas(p, baseLinha, esquerda.Select(w => int.Parse(w.Texto, CultureInfo.InvariantCulture)).ToList(), loteria));
                    }

                    if (direita.Count > 0 && NumeroConcurso.IsMatch(direita[0].Texto) && direita[0].Esquerda < colunaConcurso.Value + 40)
                    {
                        var situacao = string.Join(" ", direita.Skip(1).TakeWhile(w => !w.Texto.StartsWith("R$", StringComparison.Ordinal)).Select(w => w.Texto));
                        marcas.Add(new LinhaConcurso(p, baseLinha, int.Parse(direita[0].Texto, CultureInfo.InvariantCulture), situacao));
                    }
                }
            }

            var blocos = MontarBlocos(linhasDezenas, marcas);
            var apostas = JuntarQuebrasDePagina(blocos)
                .Select(b =>
                {
                    var dezenas = b.Dezenas.Distinct().OrderBy(d => d).ToList();
                    return new ApostaComprovante(b.Loteria, b.Marca?.Concurso, dezenas, b.Marca?.Situacao);
                })
                .ToList();

            return new ComprovanteLido { NumeroCompra = numeroCompra, Apostas = apostas };
        }

        /// <summary>Cada linha de dezenas pertence à linha de concurso mais próxima na mesma página.</summary>
        private static List<Bloco> MontarBlocos(List<LinhaDezenas> linhas, List<LinhaConcurso> marcas)
        {
            var blocos = new List<Bloco>();
            var porMarca = new Dictionary<LinhaConcurso, Bloco>(ReferenceEqualityComparer.Instance);

            var associadas = linhas
                .Select(linha =>
                {
                    var marca = marcas
                        .Where(m => m.Pagina == linha.Pagina)
                        .OrderBy(m => Math.Abs(m.Base - linha.Base))
                        .FirstOrDefault();

                    // Uma linha de concurso fica no máximo a algumas linhas de distância das suas dezenas.
                    return (Linha: linha, Marca: marca != null && Math.Abs(marca.Base - linha.Base) <= DistanciaMaximaConcurso ? marca : null);
                })
                .ToList();

            RemoverLinhasRepetidasNaQuebra(associadas);

            foreach (var (linha, marca) in associadas)
            {
                if (marca != null && porMarca.TryGetValue(marca, out var existente))
                {
                    existente.Linhas.Add(linha);
                    continue;
                }

                var bloco = new Bloco { Pagina = linha.Pagina, Marca = marca, Loteria = linha.Loteria };
                bloco.Linhas.Add(linha);
                blocos.Add(bloco);

                if (marca != null)
                {
                    porMarca[marca] = bloco;
                }
            }

            return blocos;
        }

        /// <summary>
        /// A linha cortada pela quebra de página é impressa duas vezes: no fim
        /// de uma página e no começo da seguinte. Fica a cópia que está perto
        /// da linha do seu concurso (a da página seguinte, se as duas estão).
        /// </summary>
        private static void RemoverLinhasRepetidasNaQuebra(List<(LinhaDezenas Linha, LinhaConcurso Marca)> linhas)
        {
            for (var i = linhas.Count - 2; i >= 0; i--)
            {
                var (fim, marcaFim) = linhas[i];
                var (inicio, marcaInicio) = linhas[i + 1];

                if (inicio.Pagina == fim.Pagina + 1 && inicio.Dezenas.SequenceEqual(fim.Dezenas))
                {
                    linhas.RemoveAt(marcaInicio == null && marcaFim != null ? i + 1 : i);
                }
            }
        }

        /// <summary>
        /// Aposta cortada na quebra de página aparece como dois pedaços (cada um
        /// com a sua cópia da linha do concurso): o último bloco de uma página e
        /// o primeiro da seguinte. Junta quando a continuação mantém as dezenas
        /// em ordem crescente e algum dos pedaços está incompleto.
        /// </summary>
        private static List<Bloco> JuntarQuebrasDePagina(List<Bloco> blocos)
        {
            var resultado = new List<Bloco>();

            foreach (var bloco in blocos)
            {
                var anterior = resultado.LastOrDefault();

                if (anterior != null
                    && bloco.Pagina == anterior.Pagina + 1
                    && bloco.Loteria == anterior.Loteria
                    && bloco == blocos.First(b => b.Pagina == bloco.Pagina)
                    && anterior.Dezenas.Last() < bloco.Dezenas.First()
                    && (anterior.Parcial || bloco.Parcial || Incompleta(anterior) || Incompleta(bloco)))
                {
                    anterior.Linhas.AddRange(bloco.Linhas);
                    anterior.Marca ??= bloco.Marca;
                    continue;
                }

                resultado.Add(bloco);
            }

            return resultado;
        }

        private static bool Incompleta(Bloco bloco) =>
            bloco.Loteria is TipoConcurso tipo && bloco.Dezenas.Count < CatalogoLoterias.Obter(tipo).DezenasPorAposta;

        private static List<List<PalavraPdf>> AgruparLinhas(IReadOnlyList<PalavraPdf> palavras)
        {
            var linhas = new List<List<PalavraPdf>>();

            foreach (var palavra in palavras.OrderByDescending(p => p.Base))
            {
                var atual = linhas.LastOrDefault();

                if (atual != null && Math.Abs(atual[0].Base - palavra.Base) <= ToleranciaLinha)
                {
                    atual.Add(palavra);
                }
                else
                {
                    linhas.Add(new List<PalavraPdf> { palavra });
                }
            }

            foreach (var linha in linhas)
            {
                linha.Sort((a, b) => a.Esquerda.CompareTo(b.Esquerda));
            }

            return linhas;
        }

        /// <summary>
        /// "Mega-Sena", "Lotofácil", "Dupla-Sena"... O PDF às vezes perde os
        /// acentos ("Lotof�cil"), então compara só as letras sem acento.
        /// </summary>
        internal static TipoConcurso? IdentificarLoteria(string nome)
        {
            var chave = Letras(nome, manterAcentuadas: false);

            if (chave.Length == 0)
            {
                return null;
            }

            foreach (var loteria in CatalogoLoterias.Todas)
            {

                if (chave == Letras(loteria.Nome, manterAcentuadas: true) || chave == Letras(loteria.Nome, manterAcentuadas: false))
                {
                    return loteria.Tipo;
                }
            }

            return null;
        }

        /// <summary>Somente letras a-z, em minúsculas; letras acentuadas viram a letra base ou são descartadas.</summary>
        private static string Letras(string texto, bool manterAcentuadas)
        {
            var resultado = new StringBuilder();

            foreach (var c in (texto ?? string.Empty).ToLowerInvariant())
            {
                if (c is >= 'a' and <= 'z')
                {
                    resultado.Append(c);
                }
                else if (manterAcentuadas)
                {
                    var basica = c.ToString().Normalize(NormalizationForm.FormD)[0];
                    if (basica is >= 'a' and <= 'z')
                    {
                        resultado.Append(basica);
                    }
                }
            }

            return resultado.ToString();
        }
    }
}
