using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace BolaoVille.Controllers
{
    public class HomeController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ConcursoService _servico;
        private readonly BolaoOptions _bolao;
        private readonly IResultadosOficiais _resultados;
        private readonly IAceiteRegrasRepository _aceites;

        /// <summary>Limite de envios do formulário de aceite por endereço IP (veja o Program.cs).</summary>
        public const string PoliticaAceite = "aceite-regras";

        public HomeController(IConcursoRepository concursos, ConcursoService servico, IOptions<BolaoOptions> bolao,
            IResultadosOficiais resultados, IAceiteRegrasRepository aceites)
        {
            _concursos = concursos;
            _servico = servico;
            _bolao = bolao.Value;
            _resultados = resultados;
            _aceites = aceites;
        }

        /// <summary>Tela de entrada: PIX para participar e o concurso atual.</summary>
        public IActionResult Index()
        {
            // Só o concurso em destaque é carregado por inteiro (jogos, PIX, fila).
            var atual = _concursos.ObterAtual();
            var proximos = _resultados.ListarProximos().ToDictionary(p => p.Loteria);
            var hoje = Brasil.Hoje();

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

        /// <summary>Regras em linguagem simples, com exemplo numérico e o aceite.</summary>
        [HttpGet]
        public IActionResult Regras()
        {
            AceiteRegras registrado = null;

            // A data vai em ticks (UTC): o TempData converteria um texto de data em DateTime com outro fuso.
            if (TempData["AceiteNome"] is string nome && TempData["AceiteEm"] is string ticks
                && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var valor))
            {
                // O repositório sempre grava a versão em vigor.
                registrado = new AceiteRegras(0, nome, VersaoRegras.Atual, new DateTime(valor, DateTimeKind.Utc));
            }

            return View(new RegrasViewModel { Bolao = _bolao, Registrado = registrado });
        }

        /// <summary>Registra o aceite da versão em vigor das regras (nome, versão e data).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(PoliticaAceite)]
        public IActionResult Regras([Bind(Prefix = nameof(RegrasViewModel.Aceite))] AceiteRegrasForm aceite)
        {
            if (!ModelState.IsValid)
            {
                return View(new RegrasViewModel { Bolao = _bolao, Aceite = aceite ?? new AceiteRegrasForm() });
            }

            AceiteRegras registrado;

            try
            {
                registrado = _aceites.Registrar(aceite.Nome, DateTime.UtcNow);
            }
            catch (ArgumentException ex)
            {
                ModelState.AddModelError($"{nameof(RegrasViewModel.Aceite)}.{nameof(AceiteRegrasForm.Nome)}", ex.Message);
                return View(new RegrasViewModel { Bolao = _bolao, Aceite = aceite });
            }

            TempData["AceiteNome"] = registrado.Nome;
            TempData["AceiteEm"] = registrado.AceitoEm.Ticks.ToString(CultureInfo.InvariantCulture);
            return RedirectToAction(nameof(Regras), null, "aceite");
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

        public IActionResult ConfResultado() =>
            RedirectToActionPermanent(nameof(FerramentasController.ConferirResultado), "Ferramentas");

        public IActionResult TransformarStringCaixa() =>
            RedirectToActionPermanent(nameof(FerramentasController.TransformarString), "Ferramentas");
    }
}
