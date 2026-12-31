using BolaoVille.Domain.Jogos;
using BolaoVille.Domain.Loterias;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;

namespace BolaoVille.ViewModels
{
    /// <summary>Parâmetros informados na tela de geração de jogos (com validação).</summary>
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
        public int? TimeManiaTimeInicio { get; set; }

        /// <summary>Apenas a Timemania usa a posição do time do coração.</summary>
        public bool ExigeTimeDoCoracao => TipoConcurso == TipoConcurso.TimeMania;

        /// <summary>Envia os jogos favoritos da modalidade junto com os gerados.</summary>
        public bool IncluirFavoritos { get; set; }

        /// <summary>Quantos favoritos a modalidade tem (para a opção na tela).</summary>
        [BindNever]
        public int TotalFavoritos { get; set; }

        /// <summary>
        /// Enviado pelo botão "Processar números". Ao abrir a tela pelo menu o
        /// valor é falso e apenas o formulário é exibido, sem gerar jogos.
        /// </summary>
        public bool Processar { get; set; }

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
            TimeManiaTimeInicio = TimeManiaTimeInicio ?? 0
        };
    }
}
