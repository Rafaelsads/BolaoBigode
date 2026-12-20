using BolaoVille.Domain.Loterias;
using BolaoVille.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Navegacao
{
    /// <summary>
    /// Fonte única da navegação. A parte pública aparece para todos; a de
    /// administração só depois de entrar com a senha.
    /// </summary>
    public static class MenuPrincipal
    {
        public const string GrupoBolao = "Bolão";
        public const string GrupoAdmin = "Administração";
        public const string GrupoLoterias = "Gerar jogos";

        public static IReadOnlyList<MenuItemViewModel> Criar(ActionContext contexto)
        {
            var itens = new List<MenuItemViewModel>
            {
                Item(GrupoBolao, "Início", "bi-house-door", "Home", "Index"),
                Item(GrupoBolao, "Concursos", "bi-collection", "Concursos", "Index"),
                Item(GrupoBolao, "Resultados da Caixa", "bi-trophy", "Resultados", "Index"),
                Item(GrupoBolao, "Conferir resultado", "bi-clipboard-check", "Ferramentas", "ConferirResultado")
            };

            if (contexto.HttpContext.User.Identity?.IsAuthenticated == true)
            {
                itens.Add(Item(GrupoAdmin, "Gerenciar concursos", "bi-gear", "Admin", "Index"));
                itens.Add(Item(GrupoAdmin, "Carteiras", "bi-wallet2", "Carteiras", "Index"));
                itens.Add(Item(GrupoAdmin, "Participantes", "bi-people", "Participantes", "Index"));
                itens.Add(Item(GrupoAdmin, "Registro de alterações", "bi-journal-text", "Alteracoes", "Index"));
                itens.Add(Item(GrupoAdmin, "Histórico de sorteios", "bi-clock-history", "HistoricoSorteios", "Historico"));
                itens.Add(Item(GrupoAdmin, "Transformar string", "bi-arrow-left-right", "Ferramentas", "TransformarString"));
                itens.AddRange(CatalogoLoterias.Todas.Select(ItemLoteria));
            }

            MarcarAtivo(itens, contexto);
            return itens;
        }

        private static MenuItemViewModel ItemLoteria(Loteria loteria) =>
            loteria.Tipo == TipoConcurso.JogoDosAnimais
                ? new MenuItemViewModel
                {
                    Grupo = GrupoLoterias,
                    Titulo = loteria.Nome,
                    Icone = loteria.Icone,
                    ClasseCss = loteria.ClasseCss,
                    Controller = "Jogos",
                    Action = "Animais"
                }
                : new MenuItemViewModel
                {
                    Grupo = GrupoLoterias,
                    Titulo = loteria.Nome,
                    Icone = loteria.Icone,
                    ClasseCss = loteria.ClasseCss,
                    Controller = "Jogos",
                    Action = "Gerar",
                    TipoConcurso = (int)loteria.Tipo
                };

        private static MenuItemViewModel Item(string grupo, string titulo, string icone, string controller, string action) => new()
        {
            Grupo = grupo,
            Titulo = titulo,
            Icone = icone,
            Controller = controller,
            Action = action
        };

        private static void MarcarAtivo(IReadOnlyList<MenuItemViewModel> itens, ActionContext contexto)
        {
            var rota = contexto.RouteData.Values;
            var controllerAtual = rota["controller"]?.ToString() ?? string.Empty;

            // As partes da tela do concurso (participantes, jogos) acendem "Gerenciar concursos".
            if (controllerAtual is "ParticipantesDoConcurso" or "JogosDoConcurso")
            {
                controllerAtual = "Admin";
            }
            var actionAtual = rota["action"]?.ToString() ?? string.Empty;
            var tipoAtual = contexto.HttpContext.Request.Query["TipoConcurso"].ToString();

            bool Mesmo(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

            var doController = itens.Where(i => Mesmo(i.Controller, controllerAtual)).ToList();
            var exatos = doController.Where(i => Mesmo(i.Action, actionAtual)).ToList();

            // Telas internas (Detalhe, Editar...) acendem a lista (Index) do mesmo controller.
            var candidatos = exatos.Count > 0 ? exatos : doController.Where(i => i.Action == "Index").ToList();

            foreach (var item in candidatos)
            {
                item.Ativo = !item.TipoConcurso.HasValue
                    || item.TipoConcurso.Value.ToString() == tipoAtual
                    || (Enum.TryParse<TipoConcurso>(tipoAtual, true, out var tipo) && (int)tipo == item.TipoConcurso.Value);
            }
        }
    }
}
