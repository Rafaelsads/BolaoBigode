using BolaoBigode.Models.Enuns;
using BolaoBigode.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Models.Navegacao
{
    /// <summary>
    /// Fonte única de navegação da aplicação.
    /// Antes existiam duas listas divergentes (navbar do topo e sidebar) com
    /// URLs e códigos de concurso escritos à mão no HTML; agora tudo é derivado
    /// do enum <see cref="TipoConcurso"/>.
    /// </summary>
    public static class MenuPrincipal
    {
        public const string GrupoPainel = "Painel";
        public const string GrupoLoterias = "Loterias";
        public const string GrupoFerramentas = "Ferramentas";

        /// <summary>
        /// Monta o menu já com o item ativo resolvido a partir da requisição.
        /// </summary>
        public static IReadOnlyList<MenuItemViewModel> Criar(ActionContext contexto)
        {
            var itens = new List<MenuItemViewModel>
            {
                new MenuItemViewModel
                {
                    Grupo = GrupoPainel,
                    Titulo = "Início",
                    Icone = "bi-speedometer2",
                    Controller = "Home",
                    Action = "Index"
                },
                Jogo(TipoConcurso.DuplaSena, "Dupla Sena", "bi-dice-2"),
                Jogo(TipoConcurso.MegaSena, "Mega Sena", "bi-dice-5"),
                Jogo(TipoConcurso.TimeMania, "Time Mania", "bi-people"),
                Jogo(TipoConcurso.LotoFacil, "Loto Fácil", "bi-grid-3x3"),
                Jogo(TipoConcurso.DiaDeSorte, "Dia de Sorte", "bi-calendar-heart"),
                Jogo(TipoConcurso.Quina, "Quina", "bi-dice-3"),
                new MenuItemViewModel
                {
                    Grupo = GrupoLoterias,
                    Titulo = "Dos Animais",
                    Icone = "bi-piggy-bank",
                    Controller = "Home",
                    Action = "JogoDosAnimais"
                },
                new MenuItemViewModel
                {
                    Grupo = GrupoFerramentas,
                    Titulo = "Conferir resultado",
                    Icone = "bi-clipboard-check",
                    Controller = "Home",
                    Action = "ConfResultado"
                },
                new MenuItemViewModel
                {
                    Grupo = GrupoFerramentas,
                    Titulo = "Transformar string",
                    Icone = "bi-arrow-left-right",
                    Controller = "Home",
                    Action = "TransformarStringCaixa"
                }
            };

            MarcarAtivo(itens, contexto);
            return itens;
        }

        private static MenuItemViewModel Jogo(TipoConcurso tipo, string titulo, string icone) => new MenuItemViewModel
        {
            Grupo = GrupoLoterias,
            Titulo = titulo,
            Icone = icone,
            Controller = "Home",
            Action = "JogoBase",
            TipoConcurso = (int)tipo
        };

        private static void MarcarAtivo(IEnumerable<MenuItemViewModel> itens, ActionContext contexto)
        {
            var rota = contexto.RouteData.Values;
            var controllerAtual = rota["controller"]?.ToString() ?? string.Empty;
            var actionAtual = rota["action"]?.ToString() ?? string.Empty;
            var tipoConcursoAtual = contexto.HttpContext.Request.Query["TipoConcurso"].ToString();

            foreach (var item in itens)
            {
                var mesmaTela = string.Equals(item.Controller, controllerAtual, System.StringComparison.OrdinalIgnoreCase)
                    // ConfResultadoConfirm (POST) mantém "Conferir resultado" aceso.
                    && actionAtual.StartsWith(item.Action, System.StringComparison.OrdinalIgnoreCase);

                if (!mesmaTela)
                {
                    continue;
                }

                item.Ativo = !item.TipoConcurso.HasValue
                    || item.TipoConcurso.Value.ToString() == tipoConcursoAtual;
            }
        }
    }
}

