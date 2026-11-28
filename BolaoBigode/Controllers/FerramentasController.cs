using BolaoBigode.Services.Conferencia;
using BolaoBigode.Services.Conversao;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;

namespace BolaoBigode.Controllers
{
    /// <summary>Ferramentas de apoio: conferência de resultados e conversão de texto.</summary>
    public class FerramentasController : Controller
    {
        private readonly ConferenciaService _conferencia;
        private readonly ILogger<FerramentasController> _logger;

        public FerramentasController(ConferenciaService conferencia, ILogger<FerramentasController> logger)
        {
            _conferencia = conferencia;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult ConferirResultado()
        {
            return View(new ConferirResultadoViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ConferirResultado(ConferirResultadoViewModel modelo)
        {
            modelo ??= new ConferirResultadoViewModel();

            if (!ModelState.IsValid)
            {
                return View(modelo);
            }

            try
            {
                modelo.Conferencia = _conferencia.Conferir(modelo.TipoConcurso, modelo.Resultado, modelo.Jogos, modelo.Premio);
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            {
                _logger.LogWarning(ex, "Falha ao conferir os jogos informados");
                ModelState.AddModelError(string.Empty,
                    "Não foi possível interpretar os jogos. Use apenas dezenas separadas por vírgula e um jogo por linha (ou separados por \"|\").");
            }

            return View(modelo);
        }

        [Authorize]
        [HttpGet]
        public IActionResult TransformarString()
        {
            return View(new TransformarStringViewModel());
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult TransformarString(TransformarStringViewModel modelo)
        {
            modelo ??= new TransformarStringViewModel();

            if (!ModelState.IsValid)
            {
                return View(modelo);
            }

            var resultado = ConversorStringCaixa.Converter(modelo.Jogos);

            if (resultado.BlocosInvalidos > 0)
            {
                ModelState.AddModelError(string.Empty,
                    $"Não foi possível converter {resultado.BlocosInvalidos} bloco(s): cada jogo precisa ter uma quantidade par de dígitos numéricos.");
            }

            modelo.JogosConvertidos = resultado.Jogos;
            modelo.Resultado = resultado.Texto;

            return View(modelo);
        }
    }
}
