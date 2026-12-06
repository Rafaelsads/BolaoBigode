using BolaoBigode.Data;
using BolaoBigode.Services.Bolao;
using BolaoBigode.Services.Conversao;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BolaoBigode.Controllers
{
    /// <summary>Ferramentas de apoio: conferência dos concursos e conversão de texto.</summary>
    public class FerramentasController : Controller
    {
        private readonly IConcursoRepository _concursos;
        private readonly ConcursoService _servico;
        private readonly IResultadosOficiais _resultados;

        public FerramentasController(IConcursoRepository concursos, ConcursoService servico, IResultadosOficiais resultados)
        {
            _concursos = concursos;
            _servico = servico;
            _resultados = resultados;
        }

        /// <summary>
        /// Jogos dos concursos já sorteados, conferidos com o resultado, e os
        /// prêmios ganhos. Sem <paramref name="id"/>, mostra o mais recente.
        /// </summary>
        [HttpGet]
        public IActionResult ConferirResultado(string id)
        {
            var modelo = ConferirResultadoViewModel.Criar(_concursos.Listar(), id, _servico, _resultados);
            return modelo == null ? NotFound() : View(modelo);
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
