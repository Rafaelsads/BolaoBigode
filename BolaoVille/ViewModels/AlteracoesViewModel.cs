using BolaoVille.Data;
using System;
using System.Collections.Generic;

namespace BolaoVille.ViewModels
{
    /// <summary>Tela do registro de alterações (administração).</summary>
    public class AlteracoesViewModel
    {
        public PaginaAlteracoes Pagina { get; init; }

        /// <summary>Opções do filtro: concursos com alterações registradas.</summary>
        public IReadOnlyList<ConcursoNoRegistro> Concursos { get; init; } = Array.Empty<ConcursoNoRegistro>();

        /// <summary>Concurso do filtro; <c>null</c> mostra todas as alterações.</summary>
        public ConcursoNoRegistro Concurso { get; init; }
    }
}
