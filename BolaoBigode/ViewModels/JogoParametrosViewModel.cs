using BolaoBigode.Models;
using BolaoBigode.Models.Enuns;
using System.ComponentModel.DataAnnotations;

namespace BolaoBigode.ViewModels
{
    /// <summary>
    /// Parâmetros informados na tela de geração de jogos.
    /// Substitui o binding direto em <see cref="JogosCaixa"/>, que não tinha
    /// nenhuma validação e permitia valores que causavam erro 500.
    /// </summary>
    public class JogoParametrosViewModel
    {
        /// <summary>
        /// Expressão aceita lista de inteiros separados por vírgula ou vazio.
        /// Ex.: "" | "5" | "5,12,33" | "5, 12 , 33"
        /// </summary>
        private const string ListaNumerosRegex = @"^\s*$|^\s*\d+(\s*,\s*\d+)*\s*$";

        public TipoConcurso TipoConcurso { get; set; }

        [Display(Name = "Excluir números")]
        [RegularExpression(ListaNumerosRegex, ErrorMessage = "Informe números inteiros separados por vírgula. Ex.: 5,12,33")]
        public string NumerosIgnorarJogoView { get; set; }

        [Display(Name = "Utilizar números")]
        [RegularExpression(ListaNumerosRegex, ErrorMessage = "Informe números inteiros separados por vírgula. Ex.: 5,12,33")]
        public string NumerosUsarNoJogoView { get; set; }

        [Display(Name = "Considerar de")]
        [Range(0, int.MaxValue, ErrorMessage = "Informe um número inteiro maior ou igual a 0.")]
        public int? ConsiderarDe { get; set; }

        [Display(Name = "Considerar até")]
        [Range(0, int.MaxValue, ErrorMessage = "Informe um número inteiro maior ou igual a 0.")]
        public int? ConsiderarAte { get; set; }

        [Display(Name = "Utilizar X jogos")]
        [Range(0, 5000, ErrorMessage = "Informe uma quantidade entre 0 e 5000.")]
        public int? TotalJogosEnviar { get; set; }

        [Display(Name = "Time (Timemania) a partir de")]
        [Range(0, 80, ErrorMessage = "Informe a posição do time entre 0 e 80.")]
        public int? TimeManiaTimeInio { get; set; }

        /// <summary>
        /// Apenas Timemania usa a posição do time do coração.
        /// </summary>
        public bool ExigeTimeDoCoracao => TipoConcurso == TipoConcurso.TimeMania;

        /// <summary>
        /// Projeta os parâmetros validados no objeto de domínio, aplicando os
        /// mesmos valores padrão usados pela aplicação quando o campo vem vazio.
        /// </summary>
        public JogosCaixa ParaJogosCaixa() => new JogosCaixa
        {
            TipoConcurso = TipoConcurso,
            NumerosIgnorarJogoView = NumerosIgnorarJogoView,
            NumerosUsarNoJogoView = NumerosUsarNoJogoView,
            ConsiderarDe = ConsiderarDe ?? 0,
            ConsiderarAte = ConsiderarAte ?? 100,
            TotalJogosEnviar = TotalJogosEnviar ?? 100,
            TimeManiaTimeInio = TimeManiaTimeInio ?? 0
        };

        /// <summary>
        /// Recria os parâmetros a partir do objeto de domínio já processado,
        /// para que o formulário reapareça preenchido após o envio.
        /// </summary>
        public static JogoParametrosViewModel DeJogosCaixa(IJogosCaixa jogo) => new JogoParametrosViewModel
        {
            TipoConcurso = jogo.TipoConcurso,
            NumerosIgnorarJogoView = jogo.NumerosIgnorarJogoView,
            NumerosUsarNoJogoView = jogo.NumerosUsarNoJogoView,
            ConsiderarDe = jogo.ConsiderarDe,
            ConsiderarAte = jogo.ConsiderarAte,
            TotalJogosEnviar = jogo.TotalJogosEnviar,
            TimeManiaTimeInio = jogo.TimeManiaTimeInio
        };
    }
}
