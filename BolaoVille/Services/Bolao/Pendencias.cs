using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Conferencia;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Conferencia;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BolaoVille.Services.Bolao
{
    /// <summary>Um aviso do painel "O que falta fazer" da administração.</summary>
    /// <param name="Icone">Classe do ícone (Bootstrap Icons).</param>
    /// <param name="Texto">O que falta, em uma frase.</param>
    /// <param name="Cartao">Cartão da tela do concurso em que se resolve (fragmento do endereço).</param>
    public record Pendencia(string Icone, string Texto, string Cartao);

    /// <summary>Os avisos de um concurso.</summary>
    public record PendenciasConcurso(Concurso Concurso, IReadOnlyList<Pendencia> Itens);

    /// <summary>O que o painel precisa saber de um concurso além dos dados dele.</summary>
    /// <param name="Oficial">Resultado da Caixa pelo nº do concurso; <c>null</c> enquanto não sai.</param>
    /// <param name="Conferencia">Conferência dos jogos com o resultado; <c>null</c> sem resultado ou sem jogos.</param>
    /// <param name="PremioPago">O prêmio já foi lançado nas carteiras.</param>
    /// <param name="ReservaDistribuida">O fundo de reserva já foi distribuído nas carteiras.</param>
    /// <param name="Hoje">Data de hoje no horário de Brasília.</param>
    /// <param name="LimiteAporte">Limite de aporte por participante em cada concurso (cláusula 3); zero desliga o aviso.</param>
    public record ContextoPendencias(ConcursoOficial Oficial, ConferenciaResultado Conferencia, bool PremioPago,
        bool ReservaDistribuida, DateOnly Hoje, decimal LimiteAporte);

    /// <summary>
    /// Painel "O que falta fazer" da administração. Nos concursos em andamento:
    /// sorteio já realizado, valor que ainda não virou jogo (ou jogos além do
    /// arrecadado), jogos da fila não pagos, comprovantes faltando e participante
    /// acima do limite de aporte. Nos encerrados que usam a carteira: resultado
    /// não informado, prêmio ganho e não lançado, fundo de reserva liberado e
    /// comprovantes faltando.
    /// </summary>
    public static class Pendencias
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>
        /// Concursos que o painel olha: os em andamento e os encerrados que usam a
        /// carteira. Os encerrados de antes da carteira ficam de fora: prêmio,
        /// fundo de reserva e comprovantes deles foram acertados fora do sistema.
        /// </summary>
        public static bool Avalia(Concurso concurso) =>
            concurso != null && (concurso.Situacao != SituacaoConcurso.Encerrado || concurso.LancaNaCarteira);

        /// <summary>O que falta fazer no concurso, na ordem do trabalho; vazio quando está em dia.</summary>
        public static IReadOnlyList<Pendencia> Listar(Concurso concurso, ContextoPendencias contexto)
        {
            ArgumentNullException.ThrowIfNull(concurso);
            ArgumentNullException.ThrowIfNull(contexto);

            var itens = new List<Pendencia>();

            if (!Avalia(concurso))
            {
                return itens;
            }

            if (concurso.Situacao == SituacaoConcurso.Encerrado)
            {
                Resultado(concurso, contexto, itens);
                Premio(concurso, contexto, itens);
                Reserva(concurso, contexto, itens);
                Comprovantes(concurso, itens);
            }
            else
            {
                Sorteio(concurso, contexto, itens);
                Dinheiro(concurso, itens);
                Fila(concurso, itens);
                Comprovantes(concurso, itens);
                Limite(concurso, contexto, itens);
            }

            return itens;
        }

        /// <summary>
        /// Apostas simples dos jogos lidos dos comprovantes: um jogo de 7 dezenas
        /// na Mega-Sena vale 7, como em "Apostas efetivadas". <c>null</c> quando a
        /// modalidade não tem conferência ou algum jogo não pôde ser lido.
        /// </summary>
        public static long? ApostasNosJogos(Concurso concurso)
        {
            ArgumentNullException.ThrowIfNull(concurso);

            if (!CatalogoLoterias.Existe(concurso.Loteria) || !CatalogoLoterias.Obter(concurso.Loteria).PermiteConferencia)
            {
                return null;
            }

            var porAposta = CatalogoLoterias.Obter(concurso.Loteria).DezenasPorAposta;

            try
            {
                return concurso.Jogos.Sum(j => Combinatoria.Combinacoes(ListaNumeros.Ler(j).Count, porAposta));
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------
        // Concursos em andamento
        // ------------------------------------------------------------------

        private static void Sorteio(Concurso concurso, ContextoPendencias contexto, List<Pendencia> itens)
        {
            if (contexto.Oficial != null)
            {
                var data = contexto.Oficial.Data is DateOnly sorteio ? $" (sorteio de {Data(sorteio)})" : string.Empty;
                itens.Add(new Pendencia("bi-flag", $"O resultado da Caixa já saiu{data}: confira o resultado e encerre o concurso.", "dados"));
            }
            else if (concurso.DataSorteio is DateOnly sorteio && sorteio < contexto.Hoje)
            {
                itens.Add(new Pendencia("bi-flag", $"O sorteio foi em {Data(sorteio)}: informe o resultado e encerre o concurso.", "dados"));
            }
        }

        private static void Dinheiro(Concurso concurso, List<Pendencia> itens)
        {
            if (concurso.ARealizar > 0)
            {
                var jogo = concurso.ValorPorJogo;
                var jogos = jogo > 0 ? (long)decimal.Floor(concurso.ARealizar / jogo) : 0;
                var detalhe = jogo <= 0 ? string.Empty
                    : jogos > 0 ? $" (dá para {Quantos(jogos, "jogo", "jogos")} de {Moeda(jogo)})"
                    : $" (menos que um jogo de {Moeda(jogo)})";
                itens.Add(new Pendencia("bi-piggy-bank", $"Falta apostar {Moeda(concurso.ARealizar)} do arrecadado{detalhe}.", "dados"));
            }
            else if (concurso.Margem > 0)
            {
                itens.Add(new Pendencia("bi-cash-coin",
                    $"Os jogos passam do arrecadado em {Moeda(concurso.Margem)}: é a margem do administrador, que diminui com novos PIX.",
                    "dados"));
            }
        }

        private static void Fila(Concurso concurso, List<Pendencia> itens)
        {
            var pendentes = concurso.Fila.Count(f => !f.Pago);

            if (pendentes > 0)
            {
                itens.Add(new Pendencia("bi-hourglass-split",
                    pendentes == 1 ? "1 jogo da fila ainda não foi pago na Caixa." : $"{pendentes} jogos da fila ainda não foram pagos na Caixa.",
                    "jogos-fila"));
            }
        }

        private static void Limite(Concurso concurso, ContextoPendencias contexto, List<Pendencia> itens)
        {
            var limite = contexto.LimiteAporte;
            var acima = limite > 0 ? concurso.AcimaDoLimite(limite) : Array.Empty<ParticipanteConcurso>();

            if (acima.Count > 0)
            {
                itens.Add(new Pendencia("bi-exclamation-triangle",
                    $"{(acima.Count == 1 ? "1 participante passa" : $"{acima.Count} participantes passam")} do limite de {Moeda(limite)}: " +
                    string.Join("; ", acima.Select(p => $"{p.Nome} ({Moeda(p.Excedente(limite))} acima)")) + ".",
                    "limite-aporte"));
            }
        }

        // ------------------------------------------------------------------
        // Concursos encerrados (com carteira)
        // ------------------------------------------------------------------

        private static void Resultado(Concurso concurso, ContextoPendencias contexto, List<Pendencia> itens)
        {
            if (!string.IsNullOrWhiteSpace(concurso.Resultado)
                || !CatalogoLoterias.Existe(concurso.Loteria) || !CatalogoLoterias.Obter(concurso.Loteria).PermiteConferencia)
            {
                return;
            }

            itens.Add(new Pendencia("bi-card-checklist",
                contexto.Oficial != null
                    ? "Encerrado sem o resultado: o da Caixa já saiu e aparece no formulário; confira e salve para conferir os jogos."
                    : "Encerrado sem o resultado: informe as dezenas sorteadas para conferir os jogos.",
                "dados"));
        }

        private static void Premio(Concurso concurso, ContextoPendencias contexto, List<Pendencia> itens)
        {
            if (contexto.PremioPago || contexto.Conferencia is not ConferenciaResultado conferencia)
            {
                return;
            }

            if (conferencia.PossuiValoresIndefinidos)
            {
                itens.Add(new Pendencia("bi-award",
                    "Há jogos premiados em faixa sem valor: informe o prêmio por faixa e lance o pagamento nas carteiras.",
                    "premios-faixa"));
            }
            else if (conferencia.TotalPremio > 0)
            {
                // Prêmio maior que o ganho: ainda é a estimativa da Caixa.
                var estimado = ConcursoService.ImpedimentoPagamentoPremio(concurso, conferencia) != null;
                itens.Add(new Pendencia("bi-award",
                    $"Os jogos ganharam {Moeda(conferencia.TotalPremio)}: " +
                    (estimado ? "troque o prêmio estimado pelo valor recebido e lance o pagamento nas carteiras." : "lance o pagamento do prêmio nas carteiras."),
                    "pagamento-premio"));
            }
        }

        private static void Reserva(Concurso concurso, ContextoPendencias contexto, List<Pendencia> itens)
        {
            if (!contexto.PremioPago || contexto.ReservaDistribuida
                || ConcursoService.ImpedimentoDistribuicaoReserva(concurso, premioPago: true, contexto.Hoje) != null
                || concurso.PrazoReclamacoes is not DateOnly prazo)
            {
                return;
            }

            itens.Add(new Pendencia("bi-shield-check",
                $"O prazo para reclamações acabou em {Data(prazo)}: distribua o fundo de reserva de {Moeda(ConcursoService.FundoReserva(concurso))} nas carteiras.",
                "fundo-reserva"));
        }

        // ------------------------------------------------------------------
        // Nos dois casos
        // ------------------------------------------------------------------

        private static void Comprovantes(Concurso concurso, List<Pendencia> itens)
        {
            if (ApostasNosJogos(concurso) is not long lidas || lidas == concurso.ApostasEfetivadas)
            {
                return;
            }

            if (concurso.ApostasEfetivadas > lidas)
            {
                itens.Add(new Pendencia("bi-file-earmark-pdf",
                    $"Faltam comprovantes de {Quantos(concurso.ApostasEfetivadas - lidas, "aposta", "apostas")}: " +
                    $"{Quantos(concurso.ApostasEfetivadas, "aposta efetivada", "apostas efetivadas")} e {lidas.ToString("N0", Cultura)} nos PDFs enviados.",
                    "comprovantes"));
            }
            else
            {
                itens.Add(new Pendencia("bi-pencil-square",
                    $"Os PDFs enviados têm {Quantos(lidas, "aposta", "apostas")}, e as apostas efetivadas são " +
                    $"{concurso.ApostasEfetivadas.ToString("N0", Cultura)}: atualize as apostas efetivadas.",
                    "dados"));
            }
        }

        private static string Moeda(decimal valor) => valor.ToString("C", Cultura);

        private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", Cultura);

        private static string Quantos(long quantidade, string singular, string plural) =>
            $"{quantidade.ToString("N0", Cultura)} {(quantidade == 1 ? singular : plural)}";
    }
}
