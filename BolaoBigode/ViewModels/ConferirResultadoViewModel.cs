using BolaoBigode.Models;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace BolaoBigode.ViewModels
{
    /// <summary>View model do formulário de conferência de resultado.</summary>
    public class ConferirResultadoViewModel
    {
        [Display(Name = "Valor do prêmio máximo (R$)")]
        [Range(0, 999999999999.99, ErrorMessage = "Informe um valor de prêmio maior ou igual a zero.")]
        public decimal Premio { get; set; }

        [Display(Name = "Resultado do sorteio")]
        [Required(ErrorMessage = "Informe as dezenas sorteadas.")]
        public string Resultado { get; set; }

        [Display(Name = "Jogos realizados")]
        [Required(ErrorMessage = "Informe os jogos realizados.")]
        public string Jogos { get; set; }

        /// <summary>Resultado do processamento; <c>null</c> antes do primeiro envio.</summary>
        public ConfResultado Conferencia { get; set; }

        public bool Processado => Conferencia != null;

        /// <summary>Quantidade de dezenas que o sorteio deve ter, conforme o formato informado.</summary>
        public int TotalDezenasSorteadas => string.IsNullOrWhiteSpace(Resultado)
            ? 0
            : Resultado.Split(',').Length;
    }

    /// <summary>View model da tela de conversão da string colada do site da Caixa.</summary>
    public class TransformarStringViewModel
    {
        [Display(Name = "Jogos no formato da Caixa")]
        public string Jogos { get; set; }

        /// <summary>Saída da conversão; <c>null</c> antes do primeiro envio.</summary>
        public string Resultado { get; set; }

        public IReadOnlyList<string> JogosConvertidos { get; set; } = new List<string>();

        public bool Processado => Resultado != null;
    }
}
