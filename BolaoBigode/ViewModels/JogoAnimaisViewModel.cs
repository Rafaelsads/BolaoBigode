using BolaoBigode.Services.Geracao;
using System.Collections.Generic;

namespace BolaoBigode.ViewModels
{
    /// <summary>View model da tela do Jogo dos Animais.</summary>
    public class JogoAnimaisViewModel
    {
        public string Titulo { get; init; }

        public JogoParametrosViewModel Parametros { get; init; }

        public ResultadoJogoDosAnimais Resultado { get; set; } = new ResultadoJogoDosAnimais();

        public IReadOnlyList<AbaNav> Abas { get; set; }

        public IReadOnlyList<string> Milhares => Resultado?.Jogo?.JogosDaSorte ?? new List<string>();
    }
}
