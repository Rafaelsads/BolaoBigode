using BolaoBigode.Models;

namespace BolaoBigode.ViewModels
{
    /// <summary>View model da tela de geração de jogos (loterias da Caixa).</summary>
    public class JogoViewModel
    {
        public string Titulo { get; set; }

        public string Subtitulo { get; set; }

        public JogoParametrosViewModel Parametros { get; set; }

        public JogosCaixa Jogo { get; set; }

        public AbaNav[] Abas { get; set; }
    }
}
