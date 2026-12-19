using BolaoVille.Domain.Bolao;
using System;
using System.Collections.Generic;

namespace BolaoVille.ViewModels
{
    /// <summary>Tela de cadastro dos participantes (administração).</summary>
    public class ParticipantesViewModel
    {
        public IReadOnlyList<ResumoParticipante> Participantes { get; init; } = Array.Empty<ResumoParticipante>();

        public IReadOnlyList<GrupoDeCadastros> Duplicados { get; init; } = Array.Empty<GrupoDeCadastros>();
    }

    /// <summary>Um participante: concursos de que fez parte e troca de nome.</summary>
    public class ParticipanteEditarViewModel
    {
        public ResumoParticipante Participante { get; init; }

        /// <summary>Unificação proposta depois de renomear para um nome que já é de outro participante.</summary>
        public GrupoDeCadastros Sugestao { get; init; }
    }
}
