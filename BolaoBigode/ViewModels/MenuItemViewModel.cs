namespace BolaoBigode.ViewModels
{
    /// <summary>Item de navegação renderizado pelo menu principal.</summary>
    public class MenuItemViewModel
    {
        public string Titulo { get; init; }

        /// <summary>Classe do Bootstrap Icons (ex.: <c>bi-dice-5</c>).</summary>
        public string Icone { get; init; }

        public string Controller { get; init; }

        public string Action { get; init; }

        /// <summary>
        /// Código do <c>TipoConcurso</c> quando o item aponta para a geração de
        /// jogos. Também é usado para decidir qual item fica ativo no menu.
        /// </summary>
        public int? TipoConcurso { get; init; }

        /// <summary>Classes das cores da modalidade (itens de loteria); <c>null</c> nos demais.</summary>
        public string ClasseCss { get; init; }

        /// <summary>Agrupamento exibido como cabeçalho de seção no menu lateral.</summary>
        public string Grupo { get; init; }

        /// <summary>Indica a página corrente; preenchido por <c>MenuPrincipal</c>.</summary>
        public bool Ativo { get; set; }

        /// <summary>Valores de rota adicionais para o Tag Helper <c>asp-route-*</c>.</summary>
        public object Rota => TipoConcurso.HasValue
            ? new { TipoConcurso = TipoConcurso.Value }
            : null;
    }
}

