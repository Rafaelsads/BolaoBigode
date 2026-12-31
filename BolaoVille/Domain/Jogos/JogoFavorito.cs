using BolaoVille.Domain.Loterias;
using System.Collections.Generic;

namespace BolaoVille.Domain.Jogos
{
    /// <summary>Jogo que o administrador guarda para apostar de novo, em qualquer modalidade.</summary>
    /// <param name="Dezenas">Em ordem crescente.</param>
    public sealed record JogoFavorito(long Id, TipoConcurso Loteria, IReadOnlyList<int> Dezenas)
    {
        /// <summary>No formato das listas de jogos: "1,5,12,...".</summary>
        public string Texto => CombinacaoHelper.ObterChave(Dezenas);
    }
}
