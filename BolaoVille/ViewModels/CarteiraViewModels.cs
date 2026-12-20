using BolaoVille.Domain.Carteiras;
using System;
using System.ComponentModel.DataAnnotations;

namespace BolaoVille.ViewModels
{
    public class CarteiraParticipanteViewModel
    {
        public ExtratoCarteira Extrato { get; set; }

        public LancamentoManualViewModel Novo { get; set; }
    }

    /// <summary>Crédito ou débito lançado à mão na carteira.</summary>
    public class LancamentoManualViewModel
    {
        public int ParticipanteId { get; set; }

        /// <summary><c>true</c> = crédito (entrada); <c>false</c> = débito (saída).</summary>
        public bool Entrada { get; set; } = true;

        [Display(Name = "Valor (R$)")]
        public decimal? Valor { get; set; }

        [Display(Name = "Data")]
        public DateTime? Data { get; set; }

        [Display(Name = "Descrição")]
        [StringLength(LancamentoCarteira.TamanhoDescricao)]
        public string Descricao { get; set; }
    }
}
