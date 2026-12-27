using System;

namespace BolaoVille.Domain.Auditoria
{
    /// <summary>
    /// Operação do administrador guardada no registro de alterações: as que
    /// mexem com dinheiro, com a divisão do prêmio ou com os cadastros.
    /// Gravada como texto no banco: os nomes não podem mudar.
    /// </summary>
    public enum AcaoAdmin
    {
        CriarConcurso = 0,
        AlterarConcurso = 1,
        ExcluirConcurso = 2,
        ImportarPix = 3,
        ExcluirPix = 4,
        SalvarParticipante = 5,
        RemoverParticipante = 6,
        DefinirSaldosEmConta = 7,
        DefinirPremiosFaixa = 8,
        EnviarComprovante = 9,
        ExcluirComprovante = 10,
        LancarPremio = 11,
        DesfazerPremio = 12,
        LancarManual = 13,
        ExcluirLancamento = 14,
        RenomearParticipante = 15,
        UnificarParticipantes = 16,
        DefinirAdministrador = 17,
        DistribuirReserva = 18,
        DesfazerReserva = 19,
        EntradaAdmin = 20,
        SenhaIncorreta = 21,
        VincularParticipantes = 22,
        ExcluirAceite = 23
    }

    public static class AcoesAdmin
    {
        public static string Nome(AcaoAdmin acao) => acao switch
        {
            AcaoAdmin.CriarConcurso => "Concurso criado",
            AcaoAdmin.AlterarConcurso => "Concurso alterado",
            AcaoAdmin.ExcluirConcurso => "Concurso excluído",
            AcaoAdmin.ImportarPix => "PIX importados",
            AcaoAdmin.ExcluirPix => "PIX excluído",
            AcaoAdmin.SalvarParticipante => "Participante salvo",
            AcaoAdmin.RemoverParticipante => "Participante removido",
            AcaoAdmin.DefinirSaldosEmConta => "Saldos em conta",
            AcaoAdmin.VincularParticipantes => "Participantes vinculados",
            AcaoAdmin.DefinirPremiosFaixa => "Prêmios por faixa",
            AcaoAdmin.EnviarComprovante => "Comprovante enviado",
            AcaoAdmin.ExcluirComprovante => "Comprovante excluído",
            AcaoAdmin.LancarPremio => "Prêmio lançado nas carteiras",
            AcaoAdmin.DesfazerPremio => "Pagamento do prêmio desfeito",
            AcaoAdmin.LancarManual => "Lançamento manual",
            AcaoAdmin.ExcluirLancamento => "Lançamento manual excluído",
            AcaoAdmin.RenomearParticipante => "Participante renomeado",
            AcaoAdmin.UnificarParticipantes => "Cadastros unificados",
            AcaoAdmin.DefinirAdministrador => "Isenção do limite por concurso",
            AcaoAdmin.DistribuirReserva => "Fundo de reserva distribuído",
            AcaoAdmin.DesfazerReserva => "Distribuição do fundo de reserva desfeita",
            AcaoAdmin.EntradaAdmin => "Entrada na administração",
            AcaoAdmin.SenhaIncorreta => "Senha incorreta no login",
            AcaoAdmin.ExcluirAceite => "Aceite das regras excluído",
            _ => acao.ToString()
        };

        /// <summary>Ícone (Bootstrap Icons) da operação na lista.</summary>
        public static string Icone(AcaoAdmin acao) => acao switch
        {
            AcaoAdmin.CriarConcurso or AcaoAdmin.AlterarConcurso or AcaoAdmin.ExcluirConcurso => "bi-trophy",
            AcaoAdmin.ImportarPix or AcaoAdmin.ExcluirPix => "bi-cash-coin",
            AcaoAdmin.SalvarParticipante or AcaoAdmin.RemoverParticipante or AcaoAdmin.VincularParticipantes
                or AcaoAdmin.RenomearParticipante or AcaoAdmin.UnificarParticipantes => "bi-people",
            AcaoAdmin.DefinirAdministrador => "bi-person-badge",
            AcaoAdmin.DefinirSaldosEmConta or AcaoAdmin.LancarManual or AcaoAdmin.ExcluirLancamento => "bi-wallet2",
            AcaoAdmin.DefinirPremiosFaixa or AcaoAdmin.LancarPremio or AcaoAdmin.DesfazerPremio => "bi-award",
            AcaoAdmin.DistribuirReserva or AcaoAdmin.DesfazerReserva => "bi-shield-check",
            AcaoAdmin.EnviarComprovante or AcaoAdmin.ExcluirComprovante => "bi-file-earmark-pdf",
            AcaoAdmin.EntradaAdmin => "bi-box-arrow-in-right",
            AcaoAdmin.SenhaIncorreta => "bi-shield-exclamation",
            AcaoAdmin.ExcluirAceite => "bi-file-earmark-check",
            _ => "bi-pencil"
        };

        /// <summary>Exclusões, desfazer e senha incorreta no login, destacadas na lista.</summary>
        public static bool Remove(AcaoAdmin acao) =>
            acao is AcaoAdmin.ExcluirConcurso or AcaoAdmin.ExcluirPix or AcaoAdmin.RemoverParticipante
                or AcaoAdmin.ExcluirComprovante or AcaoAdmin.DesfazerPremio or AcaoAdmin.ExcluirLancamento
                or AcaoAdmin.DesfazerReserva or AcaoAdmin.SenhaIncorreta or AcaoAdmin.ExcluirAceite;
    }

    /// <summary>
    /// Uma alteração feita pelo administrador. Concurso e participante são
    /// guardados por nome, como eram na hora: o registro continua depois de o
    /// concurso ser excluído ou o participante renomeado ou unificado.
    /// </summary>
    public class RegistroAlteracao
    {
        public long Id { get; set; }

        /// <summary>Momento da alteração (UTC).</summary>
        public DateTime RegistradoEm { get; set; }

        public AcaoAdmin Acao { get; set; }

        /// <summary>Identificador (da URL) do concurso; <c>null</c> nas alterações da carteira e dos cadastros.</summary>
        public string ConcursoId { get; set; }

        public string ConcursoTitulo { get; set; }

        /// <summary>O concurso ainda existe (para o link).</summary>
        public bool ConcursoExiste { get; set; }

        public string Participante { get; set; }

        /// <summary>Valor principal da operação (total importado, valor do PIX, prêmio lançado...).</summary>
        public decimal? Valor { get; set; }

        /// <summary>O que mudou, em texto (valores antes → depois, nomes, arquivos).</summary>
        public string Detalhe { get; set; }

        /// <summary>IP de quem fez a alteração.</summary>
        public string Ip { get; set; }

        /// <summary>Data e hora no horário de Brasília.</summary>
        public DateTime NoBrasil => Brasil.DeUtc(RegistradoEm);
    }
}
