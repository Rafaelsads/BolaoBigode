using BolaoVille.Domain.Bolao;
using BolaoVille.Services.Bolao;
using System;
using System.Collections.Generic;

namespace BolaoVille.ViewModels
{
    /// <summary>Lista de concursos da administração, com o painel "O que falta fazer".</summary>
    public class AdminIndexViewModel
    {
        public IReadOnlyList<Concurso> Concursos { get; init; } = Array.Empty<Concurso>();

        /// <summary>Avisos de cada concurso com algo pendente, na ordem da lista.</summary>
        public IReadOnlyList<PendenciasConcurso> Pendencias { get; init; } = Array.Empty<PendenciasConcurso>();
    }
}
