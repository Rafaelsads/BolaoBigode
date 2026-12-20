using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Resultados;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace BolaoVille.Controllers
{
    /// <summary>Histórico de sorteios: a base das estatísticas da geração de jogos.</summary>
    [Authorize]
    [Route("Admin/[action]")]
    public class HistoricoSorteiosController : Controller
    {
        private const long TamanhoMaximoPlanilha = 15 * 1024 * 1024;

        private readonly IHistoricoSorteiosAdmin _historico;
        private readonly IResultadosOficiais _resultadosOficiais;

        public HistoricoSorteiosController(IHistoricoSorteiosAdmin historico, IResultadosOficiais resultadosOficiais)
        {
            _historico = historico;
            _resultadosOficiais = resultadosOficiais;
        }

        [HttpGet]
        public IActionResult Historico([FromServices] SituacaoSincronizacao sincronizacao, TipoConcurso loteria = TipoConcurso.MegaSena)
        {
            if (!CatalogoLoterias.Existe(loteria))
            {
                return NotFound();
            }

            var modalidade = CatalogoLoterias.Obter(loteria);
            var ultima = sincronizacao.Ultima;

            return View(new HistoricoAdminViewModel
            {
                Loteria = modalidade,
                TotalConcursos = _historico.Contar(loteria),
                Recentes = _historico.ListarRecentes(loteria, 15),
                Situacao = modalidade.TemApi ? _historico.Situacao(loteria) : null,
                Proximo = modalidade.TemApi ? _resultadosOficiais.ListarProximos().FirstOrDefault(p => p.Loteria == loteria) : null,
                UltimaAtualizacao = ultima?.Quando,
                ResultadoAtualizacao = ultima?.Resultados.FirstOrDefault(r => r.Loteria.Tipo == loteria)
            });
        }

        /// <summary>Busca agora os resultados de todas as modalidades nas APIs (a mesma atualização automática).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AtualizarResultados([FromServices] SincronizadorResultados sincronizador, TipoConcurso loteria = TipoConcurso.MegaSena)
        {
            var resultados = await sincronizador.SincronizarAsync(HttpContext.RequestAborted);

            if (resultados == null)
            {
                TempData["Erro"] = "Uma atualização já está em andamento. Aguarde um instante e recarregue a página.";
                return RedirectToAction(nameof(Historico), new { loteria });
            }

            var cultura = Brasil.Cultura;
            var novidades = resultados
                .Where(r => r.Sucesso && (r.Novos > 0 || r.CargaCompleta))
                .Select(r => r.CargaCompleta
                    ? $"{r.Loteria.Nome}: histórico oficial carregado ({r.Ultimo.ToString("N0", cultura)} concursos)"
                    : $"{r.Loteria.Nome}: {r.Novos} concurso(s) novo(s), até o {r.Ultimo}")
                .ToList();

            TempData["Mensagem"] = novidades.Count > 0
                ? "Resultados atualizados. " + string.Join("; ", novidades) + "."
                : "Resultados conferidos: nenhum concurso novo.";

            var falhas = resultados.Where(r => !r.Sucesso).Select(r => $"{r.Loteria.Nome}: {r.Erro}").ToList();
            if (falhas.Count > 0)
            {
                TempData["Erro"] = "Não foi possível atualizar " + string.Join("; ", falhas) + ".";
            }

            return RedirectToAction(nameof(Historico), new { loteria });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AdicionarSorteio(HistoricoAdminViewModel modelo)
        {
            if (!CatalogoLoterias.Existe(modelo.TipoLoteria))
            {
                return NotFound();
            }

            var loteria = CatalogoLoterias.Obter(modelo.TipoLoteria);

            try
            {
                var extracoes = new List<int[]> { ConcursoService.LerSorteioOficial(loteria.Tipo, modelo.Dezenas) };

                if (loteria.ArquivosHistorico.Count > 1)
                {
                    extracoes.Add(ConcursoService.LerSorteioOficial(loteria.Tipo, modelo.DezenasSegundoSorteio));
                }

                var sequencia = _historico.Adicionar(loteria.Tipo, extracoes, modelo.NumeroConcurso, modelo.Data);
                TempData["Mensagem"] = $"Sorteio incluído no histórico da {loteria.Nome} (posição {sequencia}).";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Historico), new { loteria = loteria.Tipo });
        }

        /// <summary>Importa a planilha "todos os resultados" do site asloterias.com.br.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanhoMaximoPlanilha + 64 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanhoMaximoPlanilha + 64 * 1024)]
        public IActionResult ImportarResultados(TipoConcurso loteria, IFormFile arquivo)
        {
            if (!CatalogoLoterias.Existe(loteria))
            {
                return NotFound();
            }

            if (arquivo == null || arquivo.Length == 0 || arquivo.Length > TamanhoMaximoPlanilha)
            {
                TempData["Erro"] = "Selecione a planilha .xlsx de resultados (até 15 MB).";
                return RedirectToAction(nameof(Historico), new { loteria });
            }

            try
            {
                using var conteudo = arquivo.OpenReadStream();
                var resultados = PlanilhaResultadosReader.Ler(conteudo, loteria);
                var resumo = _historico.Importar(loteria, resultados);
                var nome = CatalogoLoterias.Obter(loteria).Nome;

                TempData["Mensagem"] = resumo.Substituiu
                    ? $"Histórico da {nome} substituído pelos resultados oficiais: {resultados.Count:N0} concursos (1 a {resumo.Ultimo})."
                    : $"Resultados da {nome} importados: {resumo.Inseridos:N0} novo(s), {resumo.Atualizados:N0} atualizado(s), até o concurso {resumo.Ultimo}.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erro"] = ex.Message;
            }

            return RedirectToAction(nameof(Historico), new { loteria });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoverUltimoSorteio(TipoConcurso loteria)
        {
            if (_historico.RemoverUltimo(loteria))
            {
                TempData["Mensagem"] = "Último sorteio removido do histórico.";
            }
            else
            {
                TempData["Erro"] = "O histórico desta loteria já está vazio.";
            }

            return RedirectToAction(nameof(Historico), new { loteria });
        }
    }
}
