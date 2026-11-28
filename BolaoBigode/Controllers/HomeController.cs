using BolaoBigode.Data;
using BolaoBigode.Services.Bolao;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Diagnostics;

namespace BolaoBigode.Controllers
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
            var lista = _concursos.Listar();
            var atual = lista.Count > 0 ? lista[0] : null;

            return View(new InicioViewModel
            {
                Bolao = _bolao,
                Atual = atual == null ? null : ConcursoViewModel.Criar(atual, _servico, _resultados),
                TotalConcursos = lista.Count
            });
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
