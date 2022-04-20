using BolaoBigode.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace BolaoBigode.Controllers
{
    /*
     $( ".margemVolante" ).each(function( index ) {
  //console.log( $( this ).text() );
    if("08,33,40,42,48,51".indexOf($( this ).text()) != -1){
        $( this ).css("color", "red");
    }
});
     */
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult MegaSena()
        {
            ViewBag.JogoTitulo = "Mega Sena";
            var obj = new BolaoBigode.Models.BolaoBigodeBusinnesObject();
            obj.CarregarMega("01", 1, 100);
            return View(obj);
        }
        public IActionResult LotoFacil()
        {
            ViewBag.JogoTitulo = "Loto Fácil";
            var obj = new BolaoBigode.Models.BolaoBigodeBusinnesObject();
            obj.CarregarLotoFacil("01", 1, 100);
            return View(obj);
        }

        public IActionResult DuplaSena(string numerosExcluir, int jogosDe, int jogosAte, int totalJogosEnviar)
        {
            ViewBag.JogoTitulo = "Dupla Sena";
            var obj = new BolaoBigode.Models.BolaoBigodeBusinnesObject();
            obj.CarregarDuplaSena(numerosExcluir, jogosDe, jogosAte, totalJogosEnviar);
            return View(obj);
        }
        public IActionResult TimeMania(string numerosExcluir, int jogosDe, int jogosAte, int totalJogosEnviar)
        {
            ViewBag.JogoTitulo = "Time Mania";
            var obj = new BolaoBigode.Models.BolaoBigodeBusinnesObject();
            obj.CarregarTimeMania(numerosExcluir, jogosDe, jogosAte, totalJogosEnviar);
            return View(obj);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
