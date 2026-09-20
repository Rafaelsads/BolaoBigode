using BolaoBigode.Models;

namespace BolaoBigode.ViewModels
{
    /// <summary>View model da tela do Jogo dos Animais.</summary>
    public class JogoAnimaisViewModel
    {
        public string Titulo { get; set; }

        public string Subtitulo { get; set; }

        public JogoParametrosViewModel Parametros { get; set; }

        public JogoAnimaisBigodeBusinessObject Animais { get; set; }

        public AbaNav[] Abas { get; set; }
    }
}
