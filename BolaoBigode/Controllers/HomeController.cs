using BolaoBigode.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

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
        public IActionResult JogoBase(JogosCaixa jogoCaixa = null)
        {            
            var obj = new BolaoBigode.Models.BolaoBigodeBusinnesObject(jogoCaixa);
            ViewBag.JogoTitulo = obj.TituloPagina;
            return View(obj.JogosCaixa);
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
