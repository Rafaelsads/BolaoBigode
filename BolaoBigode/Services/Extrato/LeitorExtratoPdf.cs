using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;
using Tesseract;
using UglyToad.PdfPig;
using PaginaPdf = UglyToad.PdfPig.Content.Page;

namespace BolaoBigode.Services.Extrato
{
    /// <summary>Lê o extrato bancário em PDF.</summary>
    public interface ILeitorExtrato
    {
        /// <exception cref="InvalidOperationException">PDF ilegível ou sem lançamentos (mensagem para o usuário).</exception>
        ExtratoLido Ler(Stream pdf);
    }

    /// <summary>
    /// O PDF do extrato da CAIXA é uma imagem por página, sem texto: as
    /// imagens são extraídas (PdfPig) e lidas por OCR (Tesseract, modelo em
    /// português) localmente, sem enviar o extrato a serviços externos. PDFs
    /// que já têm texto são lidos diretamente.
    /// </summary>
    /// <remarks>
    /// O motor do Tesseract não é thread-safe e custa para carregar: há uma
    /// única instância (singleton) e as leituras são feitas uma de cada vez.
    /// </remarks>
    public sealed class LeitorExtratoPdf : ILeitorExtrato, IDisposable
    {
        private const int MaximoPaginas = 30;

        private readonly string _diretorioModelos;
        private readonly ILogger<LeitorExtratoPdf> _logger;
        private readonly SemaphoreSlim _trava = new(1, 1);
        private TesseractEngine _motor;

        public LeitorExtratoPdf(string diretorioModelos, ILogger<LeitorExtratoPdf> logger)
        {
            _diretorioModelos = diretorioModelos;
            _logger = logger;
        }

        public ExtratoLido Ler(Stream pdf)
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
                _logger.LogWarning(ex, "PDF de extrato inválido");
                throw new InvalidOperationException("Não foi possível abrir o PDF. Confira se é o extrato exportado pelo banco.");
            }

            var linhas = new List<string>();

            using (documento)
            {
                if (documento.NumberOfPages > MaximoPaginas)
                {
                    throw new InvalidOperationException($"O extrato tem {documento.NumberOfPages} páginas; o limite é {MaximoPaginas}. Exporte um período menor.");
                }

                foreach (var pagina in documento.GetPages())
                {
                    var texto = LinhasDoTexto(pagina);
                    linhas.AddRange(texto.Count > 0 ? texto : LinhasPorOcr(pagina));
                }
            }

            var extrato = ExtratoCaixaParser.Interpretar(linhas);

            if (extrato.Lancamentos.Count == 0)
            {
                throw new InvalidOperationException(
                    "Nenhum lançamento foi encontrado no PDF. Use o \"Extrato por período\" exportado pelo app ou internet banking da CAIXA.");
            }

            return extrato;
        }

        /// <summary>PDF com texto: agrupa as palavras por linha (mesma altura na página).</summary>
        private static List<string> LinhasDoTexto(PaginaPdf pagina)
        {
            var palavras = pagina.GetWords().ToList();

            if (palavras.Count == 0)
            {
                return new List<string>();
            }

            return palavras
                .GroupBy(p => Math.Round(p.BoundingBox.Bottom / 3))
                .OrderByDescending(g => g.Key)
                .Select(g => string.Join(" ", g.OrderBy(p => p.BoundingBox.Left).Select(p => p.Text)))
                .ToList();
        }

        /// <summary>PDF de imagem: OCR de cada imagem da página.</summary>
        private List<string> LinhasPorOcr(PaginaPdf pagina)
        {
            var linhas = new List<string>();

            foreach (var imagem in pagina.GetImages())
            {
                var bytes = imagem.TryGetPng(out var png) ? png : imagem.RawBytes.ToArray();

                _trava.Wait();
                try
                {
                    _motor ??= new TesseractEngine(_diretorioModelos, "por", EngineMode.Default);

                    using var pix = Pix.LoadFromMemory(bytes);
                    using var resultado = _motor.Process(pix, PageSegMode.SingleBlock);

                    _logger.LogInformation("OCR da página {Pagina}: confiança média {Confianca:P0}", pagina.Number, resultado.GetMeanConfidence());
                    linhas.AddRange(resultado.GetText().Split('\n'));
                }
                catch (Exception ex) when (ex is not InvalidOperationException)
                {
                    _logger.LogError(ex, "Falha no OCR da página {Pagina}", pagina.Number);
                    throw new InvalidOperationException("Não foi possível ler as imagens do extrato.", ex);
                }
                finally
                {
                    _trava.Release();
                }
            }

            return linhas;
        }

        public void Dispose()
        {
            _motor?.Dispose();
            _trava.Dispose();
        }
    }
}
