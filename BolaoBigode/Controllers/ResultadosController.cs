using BolaoBigode.Data;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Linq;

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

            var ultimo = modelo.Pagina.Pagina == 1 && !concurso.HasValue && modelo.Pagina.Itens.Count > 0
                ? modelo.Pagina.Itens[0].Numero
                : _resultados.Listar(loteria, 1, 1).Itens.FirstOrDefault()?.Numero ?? 0;
            modelo.Proximo = ProximoConcursoViewModel.Criar(
                _resultados.ListarProximos().FirstOrDefault(p => p.Loteria == loteria), ultimo, ProximoConcursoViewModel.HojeNoBrasil());

            return View(modelo);
        }
    }
}
