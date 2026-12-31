using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;

namespace BolaoVille.Controllers
{
    /// <summary>
    /// Jogos favoritos de cada modalidade (somente administrador): cadastro e
    /// exclusão. O envio é uma opção da tela de geração de jogos.
    /// </summary>
    [Authorize]
    public class FavoritosController : Controller
    {
        private readonly IJogoFavoritoRepository _favoritos;

        public FavoritosController(IJogoFavoritoRepository favoritos)
        {
            _favoritos = favoritos;
        }

        [HttpGet]
        public IActionResult Index(TipoConcurso loteria = TipoConcurso.MegaSena) =>
            Aceita(loteria) ? View(Modelo(loteria)) : NotFound();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Adicionar(TipoConcurso loteria, string jogos)
        {
            if (!Aceita(loteria))
            {
                return NotFound();
            }

            ResultadoFavoritos resultado;
            try
            {
                var lidos = ConcursoService.LerFavoritos(loteria, jogos);

                if (lidos.Count == 0)
                {
                    throw new InvalidOperationException("Digite pelo menos um jogo.");
                }

                resultado = _favoritos.Adicionar(loteria, lidos);
            }
            catch (InvalidOperationException ex)
            {
                // Mostra a tela de novo com o que foi digitado, para corrigir.
                ModelState.AddModelError(nameof(FavoritosViewModel.Jogos), ex.Message);
                return View(nameof(Index), Modelo(loteria, jogos));
            }

            var nome = CatalogoLoterias.NomeDe(loteria);
            var mensagem = resultado.Adicionados > 0
                ? $"{Textos.Quantos(resultado.Adicionados, "jogo cadastrado", "jogos cadastrados")} nos favoritos da {nome}."
                : $"Nenhum jogo novo nos favoritos da {nome}.";
            if (resultado.JaCadastrados > 0)
            {
                mensagem += $" {Textos.Quantos(resultado.JaCadastrados, "jogo repetido foi ignorado", "jogos repetidos foram ignorados")}.";
            }

            TempData["Mensagem"] = mensagem;
            return RedirectToAction(nameof(Index), new { loteria });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Excluir(TipoConcurso loteria, long id)
        {
            if (!Aceita(loteria))
            {
                return NotFound();
            }

            var excluido = _favoritos.Excluir(id);

            if (excluido == null)
            {
                TempData["Erro"] = "Esse jogo não está mais nos favoritos.";
            }
            else
            {
                TempData["Mensagem"] = $"Jogo {string.Join(" ", excluido.Dezenas.Select(d => d.ToString("00")))} excluído dos favoritos.";
            }

            return RedirectToAction(nameof(Index), new { loteria });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExcluirTodos(TipoConcurso loteria)
        {
            if (!Aceita(loteria))
            {
                return NotFound();
            }

            var excluidos = _favoritos.ExcluirTodos(loteria);
            TempData["Mensagem"] = $"{Textos.Quantos(excluidos, "jogo excluído", "jogos excluídos")} dos favoritos da {CatalogoLoterias.NomeDe(loteria)}.";
            return RedirectToAction(nameof(Index), new { loteria });
        }

        /// <summary>Uma modalidade que não se lê viraria a primeira do enum: o ModelState acusa.</summary>
        private bool Aceita(TipoConcurso loteria) => ModelState.IsValid && CatalogoLoterias.Existe(loteria);

        private FavoritosViewModel Modelo(TipoConcurso loteria, string jogos = null) => new()
        {
            Loteria = CatalogoLoterias.Obter(loteria),
            Favoritos = _favoritos.Listar(loteria),
            Totais = _favoritos.ContarPorLoteria(),
            Jogos = jogos
        };
    }
}
