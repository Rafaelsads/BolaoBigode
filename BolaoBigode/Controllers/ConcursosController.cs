using BolaoBigode.Data;
using BolaoBigode.Services.Bolao;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BolaoBigode.Controllers
{
    /// <summary>Páginas públicas dos concursos do bolão (sem login).</summary>
    public class ConcursosController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ConcursoService _servico;
        private readonly BolaoOptions _bolao;
        private readonly IResultadosOficiais _resultados;

        public ConcursosController(IConcursoRepository concursos, ConcursoService servico, IOptions<BolaoOptions> bolao, IResultadosOficiais resultados)
        {
            _concursos = concursos;
            _servico = servico;
            _bolao = bolao.Value;
            _resultados = resultados;
        }

        public IActionResult Index()
        {
            return View(_concursos.Listar());
        }

        public IActionResult Detalhe(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(ConcursoViewModel.Criar(concurso, _servico, _resultados));
        }

        /// <summary>Planilha do concurso no formato enviado ao grupo (pronta para imprimir/salvar em PDF).</summary>
        public IActionResult Planilha(string id)
        {
            var concurso = _concursos.Obter(id);

            if (concurso == null)
            {
                return NotFound();
            }

            return View(new PlanilhaViewModel { Dados = ConcursoViewModel.Criar(concurso, _servico, _resultados), Bolao = _bolao });
        }

        /// <summary>Abre o PDF do comprovante no navegador.</summary>
        public IActionResult Comprovante(string id, string arquivo)
        {
            var concurso = _concursos.Obter(id);
            var comprovante = concurso?.Comprovantes.Find(c => c.Arquivo == arquivo);
            var conteudo = comprovante == null ? null : _concursos.AbrirComprovante(id, arquivo);

            if (conteudo == null)
            {
                return NotFound();
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Content-Disposition"] = $"inline; filename=\"{arquivo}\"";
            return File(conteudo, "application/pdf");
        }
    }
}
