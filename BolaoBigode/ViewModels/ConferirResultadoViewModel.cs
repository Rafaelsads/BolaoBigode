using BolaoBigode.Domain.Conferencia;
using BolaoBigode.Domain.Loterias;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace BolaoBigode.ViewModels
{
    /// <summary>View model do formulário de conferência de resultado.</summary>
    public class ConferirResultadoViewModel
    {
        [Display(Name = "Loteria")]
        public TipoConcurso TipoConcurso { get; set; } = TipoConcurso.LotoFacil;

        [Display(Name = "Prêmio da faixa principal (R$)")]
        [Range(0, 999999999999.99, ErrorMessage = "Informe um valor de prêmio maior ou igual a zero.")]
        public decimal Premio { get; set; }

        [Display(Name = "Resultado do sorteio")]
        [Required(ErrorMessage = "Informe as dezenas sorteadas.")]
        public string Resultado { get; set; }

        [Display(Name = "Jogos realizados")]
        [Required(ErrorMessage = "Informe os jogos realizados.")]
        public string Jogos { get; set; }

        /// <summary>Resultado do processamento; <c>null</c> antes do primeiro envio.</summary>
        public ConferenciaResultado Conferencia { get; set; }

        public bool Processado => Conferencia != null;

        /// <summary>Modalidades disponíveis no seletor.</summary>
        public IReadOnlyList<Loteria> Loterias { get; } =
            CatalogoLoterias.Todas.Where(l => l.PermiteConferencia).ToList();
    }

    /// <summary>View model da tela de conversão da string colada do site da Caixa.</summary>
    public class TransformarStringViewModel
    {
        [Display(Name = "Jogos no formato da Caixa")]
        [Required(ErrorMessage = "Cole os jogos copiados do site da Caixa.")]
        public string Jogos { get; set; }

        /// <summary>Saída da conversão; <c>null</c> antes do primeiro envio.</summary>
        public string Resultado { get; set; }

        public IReadOnlyList<string> JogosConvertidos { get; set; } = new List<string>();

        public bool Processado => Resultado != null;
    }
}
