using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Comprovantes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Jogos de um concurso: os comprovantes da Caixa (os jogos são lidos deles)
    /// e a fila de jogos para pagamento enviados pela geração de números.
    /// </summary>
    [Authorize]
    [Route("Admin/[action]/{id?}")]
    public class JogosDoConcursoController : Controller
    {
        private const long TamanhoMaximoPdf = 20 * 1024 * 1024;

        private readonly IConcursoRepository _concursos;
        private readonly ILeitorComprovante _leitorComprovante;
        private readonly ILogger<JogosDoConcursoController> _logger;

        public JogosDoConcursoController(IConcursoRepository concursos, ILeitorComprovante leitorComprovante,
            ILogger<JogosDoConcursoController> logger)
        {
            _concursos = concursos;
            _leitorComprovante = leitorComprovante;
            _logger = logger;
        }

        // ------------------------------------------------------------------
        // Comprovantes
        // ------------------------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoPdf + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanhoMaximoPdf + 64 * 1024)]
        public IActionResult EnviarComprovante(string id, IFormFile arquivo)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            if (arquivo == null || arquivo.Length == 0 || arquivo.Length > TamanhoMaximoPdf)
            {
                TempData["Erro"] = "Selecione um PDF de até 20 MB.";
                return this.VoltarAoConcurso(id);
            }

            using var conteudo = new MemoryStream();
            arquivo.CopyTo(conteudo);
            conteudo.Position = 0;

            if (!EhPdf(conteudo))
            {
                TempData["Erro"] = "O arquivo enviado não é um PDF.";
                return this.VoltarAoConcurso(id);
            }

            conteudo.Position = 0;
            ComprovanteLido lido;

            try
            {
                lido = _leitorComprovante.Ler(conteudo);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return this.VoltarAoConcurso(id);
            }

            var loteria = CatalogoLoterias.Obter(concurso.Loteria);
            var daLoteria = lido.Apostas.Where(a => a.Loteria == concurso.Loteria).ToList();
            var efetivadas = daLoteria.Where(a => a.Efetivada).ToList();

            if (efetivadas.Count == 0)
            {
                TempData["Erro"] = daLoteria.Count > 0
                    ? $"Nenhuma aposta efetivada da {loteria.Nome} no PDF."
                    : $"O PDF não tem apostas da {loteria.Nome}.";
                return this.VoltarAoConcurso(id);
            }

            List<string> jogos;
            try
            {
                jogos = ConcursoService.LerJogos(concurso.Loteria, string.Join(Environment.NewLine, efetivadas.Select(a => a.Texto)));
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning("Comprovante com jogo inválido: {Mensagem}", ex.Message);
                TempData["Erro"] = "O PDF foi lido, mas tem jogo fora das regras da modalidade: " + ex.Message;
                return this.VoltarAoConcurso(id);
            }

            conteudo.Position = 0;
            Comprovante comprovante;

            try
            {
                // Recusa a mesma compra (ou o mesmo arquivo) de novo: os jogos contariam em dobro.
                comprovante = _concursos.AdicionarComprovante(id, arquivo.FileName, conteudo, lido.NumeroCompra, jogos);
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
                return this.VoltarAoConcurso(id);
            }

            var mensagem = new StringBuilder($"Comprovante enviado: {jogos.Count} jogo(s) da {loteria.Nome} lido(s)");
            var concursosNoPdf = efetivadas.Where(a => a.Concurso.HasValue).Select(a => a.Concurso.Value).Distinct().ToList();
            mensagem.Append(concursosNoPdf.Count == 1 ? $", concurso {concursosNoPdf[0]}." : ".");

            if (concurso.NumeroConcurso.HasValue && concursosNoPdf.Count > 0 && !concursosNoPdf.Contains(concurso.NumeroConcurso.Value))
            {
                mensagem.Append($" Atenção: o PDF é do concurso {string.Join(", ", concursosNoPdf)}, e este bolão está com o nº {concurso.NumeroConcurso}.");
            }

            var naoEfetivadas = daLoteria.Count - efetivadas.Count;
            if (naoEfetivadas > 0)
            {
                mensagem.Append($" {naoEfetivadas} aposta(s) não efetivada(s) ficaram de fora.");
            }

            var outras = lido.Apostas.Count - daLoteria.Count;
            if (outras > 0)
            {
                mensagem.Append($" {outras} aposta(s) de outra modalidade ignorada(s).");
            }

            if (comprovante.JogosDaFilaPagos > 0)
            {
                mensagem.Append($" {comprovante.JogosDaFilaPagos} jogo(s) da fila marcado(s) como pago(s).");
            }

            TempData["Mensagem"] = mensagem.ToString();
            return this.VoltarAoConcurso(id);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirComprovante(string id, string arquivo)
        {
            _concursos.ExcluirComprovante(id, arquivo);

            TempData["Mensagem"] = "Comprovante e jogos lidos dele removidos.";
            return this.VoltarAoConcurso(id);
        }

        /// <summary>Remove os jogos digitados antes de os jogos virem dos comprovantes.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverJogosSemComprovante(string id)
        {
            var removidos = _concursos.RemoverJogosSemComprovante(id);

            TempData["Mensagem"] = $"{removidos} jogo(s) sem comprovante removido(s).";
            return this.VoltarAoConcurso(id);
        }

        // ------------------------------------------------------------------
        // Fila de jogos para pagamento (enviados pela geração de números)
        // ------------------------------------------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverDaFila(string id, long jogoFilaId)
        {
            if (_concursos.RemoverDaFila(id, jogoFilaId))
            {
                TempData["Mensagem"] = "Jogo tirado da fila.";
            }
            else
            {
                TempData["Erro"] = "Jogo não encontrado na fila (jogos pagos não saem da fila).";
            }

            return this.VoltarAoConcurso(id, "jogos-fila");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverNaoPagosDaFila(string id)
        {
            var removidos = _concursos.RemoverNaoPagosDaFila(id);

            TempData["Mensagem"] = $"{removidos} jogo(s) não pago(s) tirado(s) da fila.";
            return this.VoltarAoConcurso(id, "jogos-fila");
        }

        private static bool EhPdf(Stream conteudo)
        {
            var cabecalho = new byte[5];
            var lidos = conteudo.Read(cabecalho, 0, cabecalho.Length);
            conteudo.Position = 0;
            return lidos == 5 && Encoding.ASCII.GetString(cabecalho) == "%PDF-";
        }
    }
}
