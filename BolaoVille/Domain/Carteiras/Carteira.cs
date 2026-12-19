using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Domain.Carteiras
{
    /// <summary>
    /// Origem de um lançamento na carteira do participante. Crédito e débito
    /// são lançados à mão pelo administrador; os demais acompanham os concursos.
    /// Gravado como texto no banco: os nomes não podem mudar.
    /// </summary>
    public enum TipoLancamento
    {
        /// <summary>PIX importado do extrato (entrada).</summary>
        PixRecebido = 0,

        /// <summary>Valor recebido fora do PIX, informado no concurso (entrada).</summary>
        DepositoAvulso = 1,

        /// <summary>Valor do participante aplicado em um concurso (saída).</summary>
        ApostaConcurso = 2,

        /// <summary>Entrada lançada pelo administrador.</summary>
        Credito = 3,

        /// <summary>Saída lançada pelo administrador.</summary>
        Debito = 4,

        /// <summary>Parte do participante no prêmio de um concurso encerrado (entrada).</summary>
        PremioConcurso = 5,

        /// <summary>
        /// Parte do participante no saldo do fundo de reserva, distribuído depois
        /// do prazo para reclamações (cláusulas 7 e 14 do contrato) (entrada).
        /// </summary>
        ReservaConcurso = 6
    }

    public static class TiposLancamento
    {
        /// <summary>Tipos que aumentam o saldo (valor positivo).</summary>
        public static bool EhEntrada(TipoLancamento tipo) =>
            tipo is TipoLancamento.PixRecebido or TipoLancamento.DepositoAvulso or TipoLancamento.Credito
                or TipoLancamento.PremioConcurso or TipoLancamento.ReservaConcurso;

        /// <summary>Tipos lançados pelo administrador (os demais acompanham os concursos).</summary>
        public static bool EhManual(TipoLancamento tipo) =>
            tipo is TipoLancamento.Credito or TipoLancamento.Debito;

        public static string Nome(TipoLancamento tipo) => tipo switch
        {
            TipoLancamento.PixRecebido => "PIX recebido",
            TipoLancamento.DepositoAvulso => "Depósito avulso",
            TipoLancamento.ApostaConcurso => "Aposta em concurso",
            TipoLancamento.Credito => "Crédito manual",
            TipoLancamento.Debito => "Débito manual",
            TipoLancamento.PremioConcurso => "Prêmio de concurso",
            TipoLancamento.ReservaConcurso => "Fundo de reserva",
            _ => tipo.ToString()
        };
    }

    /// <summary>Um movimento da carteira: positivo é entrada, negativo é saída.</summary>
    public class LancamentoCarteira
    {
        public long Id { get; set; }

        /// <summary>Data e hora no horário de Brasília (o PIX usa a do extrato).</summary>
        public DateTime Data { get; set; }

        public TipoLancamento Tipo { get; set; }

        public string Descricao { get; set; }

        /// <summary>Com sinal: positivo = entrada, negativo = saída.</summary>
        public decimal Valor { get; set; }

        /// <summary>Concurso de origem (identificador da URL); <c>null</c> nos lançamentos avulsos.</summary>
        public string ConcursoId { get; set; }

        public string ConcursoTitulo { get; set; }

        /// <summary>Saldo da carteira logo depois deste lançamento.</summary>
        public decimal SaldoApos { get; set; }

        public bool Manual => TiposLancamento.EhManual(Tipo);

        /// <summary>Pagamento de prêmio: desfeito de uma vez para o concurso inteiro.</summary>
        public bool Premio => Tipo == TipoLancamento.PremioConcurso;

        /// <summary>Distribuição do fundo de reserva: desfeita de uma vez para o concurso inteiro.</summary>
        public bool Reserva => Tipo == TipoLancamento.ReservaConcurso;
    }

    /// <summary>Saldo da carteira de um participante para usar em um concurso.</summary>
    /// <param name="SaldoCarteira">Saldo atual da carteira (já descontado o que foi carregado no concurso).</param>
    /// <param name="JaCarregado">Saldo em conta já usado neste concurso.</param>
    /// <param name="Administrador">Cadastro do administrador: isento do limite de aporte por concurso.</param>
    public record SaldoParaConcurso(int ParticipanteId, string Nome, decimal SaldoCarteira, decimal JaCarregado, bool Administrador = false)
    {
        /// <summary>Quanto o participante pode usar no concurso: o saldo atual mais o já carregado.</summary>
        public decimal Disponivel => Math.Max(0, SaldoCarteira + JaCarregado);
    }

    /// <summary>Pagamento do prêmio de um concurso lançado nas carteiras.</summary>
    /// <param name="Participantes">Quantos participantes receberam.</param>
    /// <param name="Total">Soma creditada.</param>
    /// <param name="Data">Quando o pagamento foi lançado (horário de Brasília).</param>
    public record PagamentoPremio(int Participantes, decimal Total, DateTime Data);

    /// <summary>Saldo do fundo de reserva de um concurso distribuído nas carteiras.</summary>
    /// <param name="Participantes">Quantos participantes receberam.</param>
    /// <param name="Total">Soma creditada.</param>
    /// <param name="Data">Quando a distribuição foi lançada (horário de Brasília).</param>
    public record DistribuicaoReserva(int Participantes, decimal Total, DateTime Data);

    /// <summary>Concursos com prêmio e fundo de reserva já lançados nas carteiras (painel da administração).</summary>
    /// <param name="PremioPago">Concursos (identificador) com o prêmio lançado.</param>
    /// <param name="ReservaDistribuida">Concursos (identificador) com o fundo de reserva distribuído.</param>
    public record CreditosDosConcursos(IReadOnlySet<string> PremioPago, IReadOnlySet<string> ReservaDistribuida);

    /// <summary>O que um concurso creditou na carteira de um participante (página pública do participante).</summary>
    /// <param name="Premio">Parte do participante no prêmio (lançamento "Prêmio de concurso").</param>
    /// <param name="Reserva">Parte do participante no saldo do fundo de reserva (lançamento "Fundo de reserva").</param>
    public record CreditoDoParticipante(decimal Premio, decimal Reserva);

    /// <summary>Resumo da carteira de um participante.</summary>
    public class SaldoCarteira
    {
        public int ParticipanteId { get; set; }

        public string Nome { get; set; }

        /// <summary>Soma das entradas (positiva).</summary>
        public decimal Entradas { get; set; }

        /// <summary>Soma das saídas (positiva).</summary>
        public decimal Saidas { get; set; }

        public decimal Saldo => Entradas - Saidas;

        public int QuantidadeLancamentos { get; set; }

        public DateTime? UltimoLancamento { get; set; }
    }

    /// <summary>Extrato da carteira: lançamentos do mais antigo para o mais recente, com o saldo acumulado.</summary>
    public class ExtratoCarteira
    {
        public ExtratoCarteira(int participanteId, string nome, IEnumerable<LancamentoCarteira> lancamentos)
        {
            ParticipanteId = participanteId;
            Nome = nome;
            Lancamentos = Ordenar(lancamentos);
        }

        public int ParticipanteId { get; }

        public string Nome { get; }

        public IReadOnlyList<LancamentoCarteira> Lancamentos { get; }

        public decimal Entradas => Lancamentos.Where(l => l.Valor > 0).Sum(l => l.Valor);

        public decimal Saidas => -Lancamentos.Where(l => l.Valor < 0).Sum(l => l.Valor);

        public decimal Saldo => Entradas - Saidas;

        /// <summary>
        /// Ordem cronológica; no mesmo instante, as entradas antes das saídas
        /// (o PIX chega antes de virar aposta). Preenche o saldo acumulado.
        /// </summary>
        public static IReadOnlyList<LancamentoCarteira> Ordenar(IEnumerable<LancamentoCarteira> lancamentos)
        {
            var ordenados = (lancamentos ?? Enumerable.Empty<LancamentoCarteira>())
                .OrderBy(l => l.Data)
                .ThenBy(l => l.Valor < 0)
                .ThenBy(l => l.Id)
                .ToList();

            var saldo = 0m;
            foreach (var lancamento in ordenados)
            {
                saldo += lancamento.Valor;
                lancamento.SaldoApos = saldo;
            }

            return ordenados;
        }
    }
}
