using BolaoBigode.Domain.Bolao;
using BolaoBigode.Domain.Jogos;
using BolaoBigode.Domain.Loterias;
using System.Collections.Generic;

namespace BolaoBigode.ViewModels
{
    /// <summary>View model da tela de geração de jogos (loterias da Caixa).</summary>
    public class JogoViewModel
    {
        public Loteria Loteria { get; init; }

        public JogoParametrosViewModel Parametros { get; init; }

        public JogosCaixa Jogo { get; set; } = new JogosCaixa();

        public IReadOnlyList<AbaNav> Abas { get; set; }

        /// <summary>Concursos abertos desta loteria, para salvar os jogos gerados.</summary>
        public IReadOnlyList<Concurso> Concursos { get; init; } = new List<Concurso>();

        /// <summary>Indica que o formulário foi enviado (há resultado ou erro para mostrar).</summary>
        public bool Processado { get; set; }

        public string Subtitulo => Loteria == null
            ? null
            : $"{Loteria.DezenasPorAposta} dezenas por jogo · {Loteria.DezenasSorteadas} sorteadas por concurso · dezenas de {Loteria.DezenaMinima:00} a {Loteria.DezenaMaxima:00}";
    }
}
