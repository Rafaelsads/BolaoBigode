using BolaoBigode.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace BolaoBigode.Controllers
{
    /*
     * 
      $( "span" ).each(function( index ) {
  //console.log( $( this ).text() );
    if("02,03,04,05,09,10,11,12,13,14,19,21,22,23,25".indexOf($( this ).text()) != -1){
        $( this ).css("color", "red");
    }
 })
     */
    /*
     * 
     * 
     * 
     $( ".margemVolante" ).each(function( index ) {
  //console.log( $( this ).text() );
    if("02,03,04,05,09,10,11,12,13,14,19,21,22,23,25".indexOf($( this ).text()) != -1){
        $( this ).css("color", "red");
    }
    
    
    //lotomania não tem como fazer lógica
let tempoEspera = 1000;
        for(let i = 0; i < 30; i = i + 1 ) {
            tempoEspera += 7500;
            setTimeout(function() { $("#completeojogo").click(); }, tempoEspera);
            setTimeout(function() { $("#apostaEspelho").click(); }, tempoEspera+300);
            setTimeout(function() { $("#colocarnocarrinho").click(); }, tempoEspera+600);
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

        [HttpGet]
        public IActionResult ConfResultado()
        {
            return View(new ConfResultado());
        }

        [HttpPost]
        public IActionResult ConfResultadoConfirm(string jogos, string resultado, decimal premio)
        {
            var ret = new ConfResultado(resultado, jogos, premio);
            return View("ConfResultado", ret);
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
