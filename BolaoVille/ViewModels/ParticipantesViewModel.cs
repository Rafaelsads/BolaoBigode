using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace BolaoVille.ViewModels
{
    /// <summary>Tela de cadastro dos participantes (administração).</summary>
    public class ParticipantesViewModel
    {
        public IReadOnlyList<ResumoParticipante> Participantes { get; init; } = Array.Empty<ResumoParticipante>();

        public IReadOnlyList<GrupoDeCadastros> Duplicados { get; init; } = Array.Empty<GrupoDeCadastros>();

        /// <summary>Último aceite das regras de cada nome (em <see cref="NomeParticipante.Normalizar"/>).</summary>
        public IReadOnlyDictionary<string, AceiteRegras> Aceites { get; init; } = new Dictionary<string, AceiteRegras>();

        /// <summary>Último aceite das regras com o mesmo nome do participante; <c>null</c> se não há.</summary>
        public AceiteRegras AceiteDe(ResumoParticipante participante) =>
            participante == null ? null : Aceites.GetValueOrDefault(NomeParticipante.Normalizar(participante.Nome));

        private static readonly CultureInfo Cultura = Brasil.Cultura;

        /// <summary>
        /// Concursos, último concurso, valor apostado e carteira de um cadastro: o
        /// que ajuda a reconhecer a mesma pessoa antes de unificar.
        /// </summary>
        public static string Resumo(ResumoParticipante participante)
        {
            ArgumentNullException.ThrowIfNull(participante);

            var partes = new List<string>
            {
                participante.Concursos.Count == 1 ? "1 concurso" : $"{participante.Concursos.Count} concursos"
            };

            if (participante.Concursos.Count > 0)
            {
                partes.Add("último: " + participante.Concursos[0].Titulo);
            }

            partes.Add("apostou " + participante.Apostado.ToString("C", Cultura));

            if (participante.TemCarteira)
            {
                partes.Add("carteira " + participante.SaldoCarteira.ToString("C", Cultura));
            }

            return string.Join(" · ", partes);
        }
    }

    /// <summary>Um participante: concursos de que fez parte e troca de nome.</summary>
    public class ParticipanteEditarViewModel
    {
        public ResumoParticipante Participante { get; init; }

        /// <summary>Unificação proposta depois de renomear para um nome que já é de outro participante.</summary>
        public GrupoDeCadastros Sugestao { get; init; }
    }
}
