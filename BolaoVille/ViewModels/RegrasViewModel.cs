using BolaoVille.Domain.Bolao;
using BolaoVille.Services.Bolao;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace BolaoVille.ViewModels
{
    /// <summary>Página de regras em linguagem simples, com o formulário de aceite.</summary>
    public class RegrasViewModel
    {
        public BolaoOptions Bolao { get; init; }

        public AceiteRegrasForm Aceite { get; init; } = new();

        /// <summary>Aceite que acabou de ser registrado (mostra a confirmação e o link do WhatsApp).</summary>
        public AceiteRegras Registrado { get; init; }

        public ExemploRegras Exemplo { get; } = ExemploRegras.Criar();
    }

    /// <summary>Formulário de aceite das regras.</summary>
    public class AceiteRegrasForm
    {
        [Required(ErrorMessage = "Informe o seu nome.")]
        [StringLength(NomeParticipante.TamanhoMaximo, MinimumLength = 3, ErrorMessage = "Informe o nome com {2} a {1} caracteres.")]
        [Display(Name = "Nome completo (o mesmo da conta que vai fazer o PIX)")]
        public string Nome { get; set; }

        [Range(typeof(bool), "true", "true", ErrorMessage = "Só pessoas com 18 anos ou mais podem participar.")]
        [Display(Name = "Tenho 18 anos ou mais")]
        public bool MaiorDeIdade { get; set; }

        [Range(typeof(bool), "true", "true", ErrorMessage = "Marque que leu e aceita as regras.")]
        [Display(Name = "Li e aceito as regras e o contrato de participação")]
        public bool LiEAceito { get; set; }
    }

    /// <summary>
    /// Exemplo numérico da página de regras. Calculado com as mesmas classes do
    /// pagamento (<see cref="Concurso"/> e <see cref="ConcursoService"/>), para o
    /// texto nunca divergir do que o sistema faz.
    /// </summary>
    public class ExemploRegras
    {
        public decimal ValorApostado { get; private init; }

        public decimal TotalArrecadado { get; private init; }

        public decimal Premio { get; private init; }

        public decimal PercentualParticipantes { get; private init; }

        public decimal PercentualReserva { get; private init; }

        public decimal PercentualAdministrador { get; private init; }

        public decimal PremioDosParticipantes { get; private init; }

        public decimal ParteNoPremio { get; private init; }

        public decimal FundoReserva { get; private init; }

        public decimal DespesasDoFundo { get; private init; }

        public decimal ParteNoFundo { get; private init; }

        public decimal ParteDoAdministrador { get; private init; }

        public static ExemploRegras Criar()
        {
            var voce = new ParticipanteConcurso { Nome = "Você", ValorApostado = 100m };
            var concurso = new Concurso
            {
                Situacao = SituacaoConcurso.Encerrado,
                Premio = 1_000_000m,
                Participantes = new List<ParticipanteConcurso>
                {
                    voce,
                    new() { Nome = "Demais participantes", ValorApostado = 1_900m }
                }
            };

            var fundo = ConcursoService.FundoReserva(concurso);
            const decimal despesas = 20_000m;

            return new ExemploRegras
            {
                ValorApostado = voce.ValorApostado,
                TotalArrecadado = concurso.TotalArrecadado,
                Premio = concurso.Premio,
                PercentualParticipantes = concurso.PercentualParticipantes,
                PercentualReserva = concurso.PercentualReserva,
                PercentualAdministrador = concurso.PercentualAdministrador,
                PremioDosParticipantes = concurso.PremioDosParticipantes(concurso.Premio),
                ParteNoPremio = concurso.ParteDoPremio(voce, concurso.Premio),
                FundoReserva = fundo,
                DespesasDoFundo = despesas,
                ParteNoFundo = ConcursoService.CalcularReserva(concurso, fundo - despesas).Single(p => p.Nome == voce.Nome).Valor,
                ParteDoAdministrador = concurso.PremioAdministrador
            };
        }
    }
}
