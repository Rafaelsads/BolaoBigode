using BolaoVille.Domain.Jogos;
using BolaoVille.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace BolaoVille.ViewModels
{
    /// <summary>Tela dos jogos favoritos: cadastro e lista de uma modalidade.</summary>
    public class FavoritosViewModel
    {
        public Loteria Loteria { get; init; }

        public IReadOnlyList<JogoFavorito> Favoritos { get; init; } = Array.Empty<JogoFavorito>();

        /// <summary>Quantos favoritos cada modalidade tem (para o seletor).</summary>
        public IReadOnlyDictionary<TipoConcurso, int> Totais { get; init; } = new Dictionary<TipoConcurso, int>();

        /// <summary>Texto digitado; volta ao campo quando algum jogo tem problema.</summary>
        [Display(Name = "Jogos, um por linha")]
        public string Jogos { get; init; }
    }
}
