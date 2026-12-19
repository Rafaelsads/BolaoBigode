using BolaoVille.Data;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Registro de alterações: o que foi mudado em concursos, PIX, participantes,
    /// saldos, prêmios e carteiras, com data, hora e IP (cláusulas 13 e 14 do contrato).
    /// </summary>
    [Authorize]
    public class AlteracoesController : Controller
    {
        public const int PorPagina = 50;

        private readonly IAlteracaoRepository _alteracoes;

        public AlteracoesController(IAlteracaoRepository alteracoes)
        {
            _alteracoes = alteracoes;
        }

        /// <param name="concurso">Só as alterações deste concurso (identificador da URL).</param>
        [HttpGet]
        public IActionResult Index(string concurso, int pagina = 1)
        {
            var filtro = string.IsNullOrWhiteSpace(concurso) ? null : concurso.Trim();
            var concursos = _alteracoes.Concursos(filtro);

            if (filtro != null && concursos.All(c => c.Id != filtro))
            {
                return NotFound();
            }

            return View(new AlteracoesViewModel
            {
                Pagina = _alteracoes.Listar(filtro, pagina, PorPagina),
                Concursos = concursos,
                Concurso = filtro == null ? null : concursos.First(c => c.Id == filtro)
            });
        }
    }
}
