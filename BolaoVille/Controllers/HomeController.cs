using BolaoVille.Data;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Linq;

namespace BolaoVille.Controllers
{
    public class HomeController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ConcursoService _servico;
        private readonly BolaoOptions _bolao;
        private readonly IResultadosOficiais _resultados;

        public HomeController(IConcursoRepository concursos, ConcursoService servico, IOptions<BolaoOptions> bolao, IResultadosOficiais resultados)
        {
            _concursos = concursos;
            _servico = servico;
            _bolao = bolao.Value;
            _resultados = resultados;
        }

        /// <summary>Tela de entrada: PIX para participar e o concurso atual.</summary>
        public IActionResult Index()
        {
            // Só o concurso em destaque é carregado por inteiro (jogos, PIX, fila).
            var atual = _concursos.ObterAtual();
            var proximos = _resultados.ListarProximos().ToDictionary(p => p.Loteria);
            var hoje = ProximoConcursoViewModel.HojeNoBrasil();

            return View(new InicioViewModel
            {
                Bolao = _bolao,
                Atual = atual == null ? null : ConcursoViewModel.Criar(atual, _servico, _resultados),
                TotalConcursos = atual == null ? 0 : _concursos.Contar(),
                UltimosResultados = CatalogoLoterias.Todas
                    .Select(l => (Loteria: l, Pagina: _resultados.Listar(l.Tipo, 1, 1)))
                    .Where(r => r.Pagina.Itens.Count > 0)
                    .Select(r => new UltimoResultado(r.Loteria, r.Pagina.Itens[0],
                        ProximoConcursoViewModel.Criar(proximos.GetValueOrDefault(r.Loteria.Tipo), r.Pagina.Itens[0].Numero, hoje)))
                    .ToList()
            });
        }

        /// <summary>Contrato de participação: as regras do bolão.</summary>
        public IActionResult Contrato()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            var codigo = HttpContext.Response.StatusCode;
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
                StatusCode = codigo >= 400 ? codigo : null
            });
        }

        // ------------------------------------------------------------------
        // Endereços antigos: mantidos para não quebrar favoritos.
        // ------------------------------------------------------------------

        public IActionResult JogoBase(int tipoConcurso) =>
            RedirectToActionPermanent(nameof(JogosController.Gerar), "Jogos", new { TipoConcurso = tipoConcurso });

        public IActionResult JogoDosAnimais() =>
            RedirectToActionPermanent(nameof(JogosController.Animais), "Jogos");

        public IActionResult ConfResultado() =>
            RedirectToActionPermanent(nameof(FerramentasController.ConferirResultado), "Ferramentas");

        public IActionResult TransformarStringCaixa() =>
            RedirectToActionPermanent(nameof(FerramentasController.TransformarString), "Ferramentas");
    }
}
