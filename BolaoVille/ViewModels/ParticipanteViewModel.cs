using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.ViewModels
{
    /// <summary>De onde vem o valor da coluna "Prêmio" na página do participante.</summary>
    public enum OrigemPremio
    {
        /// <summary>Concurso em andamento: a parte do participante no prêmio estimado (se o bolão ganhar a faixa principal).</summary>
        Estimado,

        /// <summary>Prêmio lançado nas carteiras: o valor creditado ao participante.</summary>
        Creditado,

        /// <summary>Encerrado sem o lançamento nas carteiras: a parte do participante no que os jogos ganharam.</summary>
        Ganho,

        /// <summary>Como <see cref="Ganho"/>, mas há jogos premiados em faixa ainda sem valor.</summary>
        AConfirmar,

        /// <summary>Encerrado sem resultado ou sem jogos para conferir.</summary>
        SemConferencia
    }

    /// <summary>Uma linha da página do participante: o que pôs e o que recebeu em um concurso.</summary>
    /// <param name="Percentual">Participação no prêmio (%), como na página do concurso.</param>
    /// <param name="Premio">Valor da coluna "Prêmio", conforme a <paramref name="Origem"/>.</param>
    /// <param name="Reserva">Parte no saldo do fundo de reserva (cláusula 7.2); zero enquanto não foi distribuído.</param>
    public record ParticipacaoNoConcurso(
        Concurso Concurso,
        decimal Apostado,
        decimal SaldoEmConta,
        decimal Percentual,
        decimal Premio,
        OrigemPremio Origem,
        decimal Reserva)
    {
        /// <summary>O prêmio é valor creditado ou ganho, e não uma estimativa.</summary>
        public bool PremioRealizado => Origem is OrigemPremio.Creditado or OrigemPremio.Ganho or OrigemPremio.AConfirmar;
    }

    /// <summary>
    /// Página pública do participante: os concursos de que fez parte, com o valor
    /// apostado e o prêmio. Não mostra o saldo da carteira.
    /// </summary>
    public class ParticipanteViewModel
    {
        /// <summary>Nome como está no cadastro.</summary>
        public string Nome { get; init; }

        /// <summary>Do sorteio mais recente para o mais antigo.</summary>
        public IReadOnlyList<ParticipacaoNoConcurso> Concursos { get; init; } = Array.Empty<ParticipacaoNoConcurso>();

        /// <summary>Dinheiro novo (PIX e avulso) em todos os concursos.</summary>
        public decimal TotalApostado => Concursos.Sum(c => c.Apostado);

        /// <summary>Saldo da carteira usado nos concursos (não é o saldo atual).</summary>
        public decimal TotalSaldoEmConta => Concursos.Sum(c => c.SaldoEmConta);

        /// <summary>Prêmios creditados ou ganhos mais o fundo de reserva distribuído; os prêmios estimados ficam de fora.</summary>
        public decimal TotalPremios => Concursos.Where(c => c.PremioRealizado).Sum(c => c.Premio) + Concursos.Sum(c => c.Reserva);

        /// <param name="nome">Nome procurado; o exibido é o do cadastro.</param>
        /// <param name="concursos">Concursos com aposta do participante, na ordem de exibição.</param>
        /// <param name="oficiais">Resultados oficiais pelo identificador do concurso, para conferir os encerrados.</param>
        /// <param name="premiosPagos">Concursos com o prêmio já lançado nas carteiras.</param>
        /// <param name="creditos">Prêmio e fundo de reserva creditados ao participante, pelo identificador do concurso.</param>
        public static ParticipanteViewModel Criar(
            string nome,
            IReadOnlyList<Concurso> concursos,
            ConcursoService servico,
            IReadOnlyDictionary<string, ConcursoOficial> oficiais,
            IReadOnlySet<string> premiosPagos,
            IReadOnlyDictionary<string, CreditoDoParticipante> creditos)
        {
            ArgumentNullException.ThrowIfNull(concursos);
            ArgumentNullException.ThrowIfNull(servico);

            var normalizado = ConcursoRepository.NormalizarNome(nome);
            var linhas = new List<ParticipacaoNoConcurso>();
            string nomeCadastro = null;

            foreach (var concurso in concursos)
            {
                var participante = concurso.Participantes.FirstOrDefault(p => ConcursoRepository.NormalizarNome(p.Nome) == normalizado);

                if (participante == null)
                {
                    continue;
                }

                nomeCadastro ??= participante.Nome;
                var credito = creditos?.GetValueOrDefault(concurso.Id);
                var pago = premiosPagos?.Contains(concurso.Id) == true;
                var (premio, origem) = Premio(concurso, participante, servico, oficiais?.GetValueOrDefault(concurso.Id), pago, credito);

                linhas.Add(new ParticipacaoNoConcurso(
                    concurso,
                    participante.Apostado,
                    participante.SaldoEmConta,
                    concurso.PercentualRelativo(participante),
                    premio,
                    origem,
                    credito?.Reserva ?? 0));
            }

            return new ParticipanteViewModel { Nome = nomeCadastro ?? nome?.Trim(), Concursos = linhas };
        }

        /// <summary>
        /// Em andamento, a parte no prêmio estimado (a mesma da página do concurso).
        /// Encerrado, o valor creditado na carteira ou, antes do lançamento, a parte
        /// no total ganho pelos jogos, truncada no centavo como no lançamento
        /// (<see cref="ConcursoService.CalcularPremios"/>).
        /// </summary>
        private static (decimal Valor, OrigemPremio Origem) Premio(Concurso concurso, ParticipanteConcurso participante,
            ConcursoService servico, ConcursoOficial oficial, bool pago, CreditoDoParticipante credito)
        {
            if (concurso.Situacao != SituacaoConcurso.Encerrado)
            {
                return (concurso.PremioEstimado(participante), OrigemPremio.Estimado);
            }

            if (pago)
            {
                return (credito?.Premio ?? 0, OrigemPremio.Creditado);
            }

            // Sem resultado digitado, confere com o oficial, como a página do concurso.
            var conferencia = ConcursoViewModel.CriarComOficial(concurso, servico, oficial).Conferencia;

            if (conferencia == null)
            {
                return (0, OrigemPremio.SemConferencia);
            }

            var parte = Math.Round(conferencia.TotalPremio * concurso.PercentualRelativo(participante) / 100m, 2, MidpointRounding.ToZero);
            return (parte, conferencia.PossuiValoresIndefinidos ? OrigemPremio.AConfirmar : OrigemPremio.Ganho);
        }
    }

    /// <summary>Busca pública de participante pelo nome.</summary>
    public class BuscaParticipanteViewModel
    {
        /// <summary>Letras mínimas (sem contar espaços) para procurar.</summary>
        public const int MinimoLetras = 3;

        /// <summary>Quantos nomes a busca mostra.</summary>
        public const int MaximoNomes = 20;

        /// <summary>O que foi digitado.</summary>
        public string Termo { get; init; } = string.Empty;

        /// <summary>Digitou menos de <see cref="MinimoLetras"/> letras: a busca não foi feita.</summary>
        public bool CurtoDemais { get; init; }

        /// <summary>Nomes encontrados, em ordem alfabética (no máximo <see cref="MaximoNomes"/>).</summary>
        public IReadOnlyList<string> Nomes { get; init; } = Array.Empty<string>();

        /// <summary>Há mais nomes que os mostrados.</summary>
        public bool HaMais { get; init; }

        /// <summary>Veio de um endereço com nome de participante que não existe.</summary>
        public bool NomeInexistente { get; init; }

        public bool Procurou => Termo.Length > 0 && !CurtoDemais;

        /// <summary>O termo tem pelo menos <see cref="MinimoLetras"/> letras ou números (espaços não contam).</summary>
        public static bool PodeProcurar(string termo) =>
            ConcursoRepository.NormalizarNome(termo).Count(c => c != ' ') >= MinimoLetras;
    }
}
