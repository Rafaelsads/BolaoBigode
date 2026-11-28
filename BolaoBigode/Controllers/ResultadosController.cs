using BolaoBigode.Data;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace BolaoBigode.Controllers
{
    /// <summary>Resultados oficiais dos concursos da Caixa (página pública).</summary>
    public class ResultadosController : Controller
    {
        private const int TamanhoPagina = 50;

        private readonly IResultadosOficiais _resultados;

        public ResultadosController(IResultadosOficiais resultados)
        {
            _resultados = resultados;
        }

        public IActionResult Index(TipoConcurso loteria = TipoConcurso.MegaSena, int pagina = 1, int? concurso = null)
        {
            if (!CatalogoLoterias.Existe(loteria))
            {
                return NotFound();
            }

            var modelo = new ResultadosViewModel
            {
                Loteria = CatalogoLoterias.Obter(loteria),
                Busca = concurso
            };

            if (concurso.HasValue)
            {
                var encontrado = _resultados.ObterConcurso(loteria, concurso.Value);
                modelo.Pagina = new PaginaResultados(encontrado == null ? new ConcursoOficial[0] : new[] { encontrado }, encontrado == null ? 0 : 1, 1, 1);
            }
            else
            {
                modelo.Pagina = _resultados.Listar(loteria, pagina, TamanhoPagina);
            }

            return View(modelo);
        }
    }
}
