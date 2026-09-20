using System.Collections.Generic;

namespace BolaoBigode.ViewModels
{
    /// <summary>
    /// Descreve uma aba de navegação (<c>nav-tabs</c> do Bootstrap) sem
    /// acoplar a view ao conjunto fixo de abas de cada tela.
    /// </summary>
    public class AbaNav
    {
        public AbaNav(string id, string titulo, string icone = null, bool ativa = false, string contador = null)
        {
            Id = id;
            Titulo = titulo;
            Icone = icone;
            Ativa = ativa;
            Contador = contador;
        }

        /// <summary>Identificador do painel alvo (id do elemento <c>tab-pane</c>).</summary>
        public string Id { get; }

        public string Titulo { get; }

        /// <summary>Classe de ícone do Bootstrap Icons (ex.: <c>bi-sliders</c>).</summary>
        public string Icone { get; }

        public bool Ativa { get; }

        /// <summary>Valor opcional exibido como <c>badge</c>.</summary>
        public string Contador { get; }
    }
}
