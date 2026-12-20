using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Conferencia;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace BolaoVille.ViewModels
{
    /// <summary>Concurso como os participantes o veem.</summary>
    public class ConcursoViewModel
    {
        public Concurso Concurso { get; init; }

        /// <summary>Conferência dos jogos quando o resultado foi informado.</summary>
        public ConferenciaResultado Conferencia { get; init; }

        public string ErroConferencia { get; init; }

        public IReadOnlyList<LinhaParticipante> Participantes { get; init; } = new List<LinhaParticipante>();

        /// <summary>O resultado exibido veio dos resultados oficiais da Caixa (não foi digitado).</summary>
        public bool ResultadoOficial { get; init; }

        /// <summary>Os valores das faixas vêm do rateio oficial da Caixa.</summary>
        public bool RateioOficial { get; init; }

        /// <param name="resultados">
        /// Quando informado, busca o resultado oficial pelo nº do concurso: vale
        /// se não houver resultado digitado, e o rateio dá o valor das faixas.
        /// </param>
        public static ConcursoViewModel Criar(Concurso concurso, ConcursoService servico, Data.IResultadosOficiais resultados = null)
        {
            var encontrado = concurso.NumeroConcurso.HasValue && resultados != null
                ? resultados.ObterConcurso(concurso.Loteria, concurso.NumeroConcurso.Value)
                : null;

            return CriarComOficial(concurso, servico, encontrado);
        }

        /// <param name="encontrado">
        /// Resultado oficial do concurso, já buscado. As dezenas valem só quando
        /// não há resultado digitado; o rateio, quando o resultado é o mesmo.
        /// </param>
        public static ConcursoViewModel CriarComOficial(Concurso concurso, ConcursoService servico, ConcursoOficial encontrado)
        {
            var oficial = false;
            if (string.IsNullOrWhiteSpace(concurso.Resultado) && encontrado != null)
            {
                concurso.Resultado = encontrado.ResultadoOrdenado;
                oficial = true;
            }

            var (conferencia, erro) = servico.Conferir(concurso, encontrado);

            return new ConcursoViewModel
            {
                Concurso = concurso,
                Conferencia = conferencia,
                ErroConferencia = erro,
                ResultadoOficial = oficial,
                RateioOficial = ConcursoService.RateioValePara(concurso, encontrado),
                Participantes = concurso.Participantes
                    .OrderBy(p => p.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
                    .Select(p => new LinhaParticipante(
                        p.Nome,
                        p.ValorApostado,
                        concurso.PercentualRelativo(p),
                        concurso.PremioEstimado(p)))
                    .ToList()
            };
        }
    }

    public record LinhaParticipante(string Nome, decimal ValorApostado, decimal Percentual, decimal PremioEstimado);

    /// <summary>Tela inicial: PIX, regras e concurso atual.</summary>
    public class InicioViewModel
    {
        public BolaoOptions Bolao { get; init; }

        /// <summary><c>null</c> enquanto nenhum concurso foi cadastrado.</summary>
        public ConcursoViewModel Atual { get; init; }

        public int TotalConcursos { get; init; }

        /// <summary>Último resultado oficial de cada modalidade com histórico.</summary>
        public IReadOnlyList<UltimoResultado> UltimosResultados { get; init; } = new List<UltimoResultado>();
    }

    /// <summary>Resultado mais recente de uma modalidade, para os cartões da tela inicial.</summary>
    /// <param name="Proximo">Próximo concurso em aberto na Caixa (<c>null</c> se não divulgado).</param>
    public record UltimoResultado(Loteria Loteria, ConcursoOficial Concurso, ProximoConcursoViewModel Proximo = null);

    /// <summary>Formulário de cadastro/edição de concurso (administração).</summary>
    public class ConcursoFormViewModel
    {
        private const string ListaNumerosRegex = @"^\s*$|^\s*\d+(\s*,\s*\d+)*\s*$";

        public string Id { get; set; }

        [Display(Name = "Título")]
        [Required(ErrorMessage = "Informe o título do concurso.")]
        [StringLength(80, ErrorMessage = "Use até 80 caracteres.")]
        public string Titulo { get; set; }

        [Display(Name = "Loteria")]
        public TipoConcurso Loteria { get; set; } = TipoConcurso.MegaSena;

        [Display(Name = "Nº do concurso na Caixa")]
        [Range(1, 999999, ErrorMessage = "Informe um número válido.")]
        public int? NumeroConcurso { get; set; }

        [Display(Name = "Data do sorteio")]
        [DataType(DataType.Date)]
        public DateOnly? DataSorteio { get; set; }

        [Display(Name = "Situação")]
        public SituacaoConcurso Situacao { get; set; }

        [Display(Name = "Prêmio estimado (R$)")]
        [Range(0, 99999999999, ErrorMessage = "Informe um valor maior ou igual a zero.")]
        public decimal Premio { get; set; }

        [Display(Name = "Valor de cada jogo (R$)")]
        [Range(0, 999999, ErrorMessage = "Informe um valor maior ou igual a zero.")]
        public decimal ValorPorJogo { get; set; }

        [Display(Name = "Apostas efetivadas")]
        [Range(0, 1000000, ErrorMessage = "Informe uma quantidade maior ou igual a zero.")]
        public int ApostasEfetivadas { get; set; }

        [Display(Name = "% do administrador")]
        [Range(0, 100, ErrorMessage = "Informe um percentual entre 0 e 100.")]
        public decimal PercentualAdministrador { get; set; } = 5m;

        [Display(Name = "% do fundo de reserva")]
        [Range(0, 100, ErrorMessage = "Informe um percentual entre 0 e 100.")]
        public decimal PercentualReserva { get; set; } = 10m;

        [Display(Name = "Resultado do sorteio")]
        [RegularExpression(ListaNumerosRegex, ErrorMessage = "Informe as dezenas separadas por vírgula. Ex.: 5,12,33")]
        public string Resultado { get; set; }

        /// <summary>Próximo concurso em aberto de cada modalidade: preenche número, data e prêmio de um concurso novo.</summary>
        public IReadOnlyDictionary<TipoConcurso, ProximoConcurso> Proximos { get; set; } = new Dictionary<TipoConcurso, ProximoConcurso>();

        /// <summary>Marcado no formulário: grava o resultado também no histórico de sorteios.</summary>
        [Display(Name = "Incluir este resultado no histórico de sorteios")]
        public bool IncluirNoHistorico { get; set; }

        /// <summary>O campo Resultado veio preenchido com o resultado oficial da Caixa.</summary>
        public bool ResultadoOficialSugerido { get; set; }

        /// <summary>O resultado salvo já consta no histórico (a opção deixa de ser exibida).</summary>
        public bool ResultadoNoHistorico { get; set; }

        /// <summary>O histórico tem o rateio da Caixa deste concurso: os valores das faixas já vêm dele.</summary>
        public bool RateioOficial { get; set; }

        /// <summary>Dados exibidos junto ao formulário (participantes e comprovantes).</summary>
        public Concurso Atual { get; set; }

        /// <summary>Conferência dos jogos salvos com o resultado salvo (para a área de prêmios por faixa).</summary>
        public ConferenciaResultado Conferencia { get; set; }

        /// <summary>Pagamento do prêmio já lançado nas carteiras; <c>null</c> se ainda não foi.</summary>
        public BolaoVille.Domain.Carteiras.PagamentoPremio PagamentoPremio { get; set; }

        /// <summary>Motivo para não lançar o prêmio nas carteiras (conferência dos jogos); <c>null</c> se pode.</summary>
        public string ImpedimentoPagamento { get; set; }

        /// <summary>Sem conferência completa: o administrador digita o valor do prêmio para confirmar.</summary>
        public bool PagamentoExigeConfirmacao { get; set; }

        /// <summary>Prêmio já lançado nas carteiras: valores, participantes e PIX ficam travados.</summary>
        public bool PremioPago => PagamentoPremio != null;

        /// <summary>A área de pagamento do prêmio aparece nos concursos encerrados com prêmio.</summary>
        public bool ExibePagamentoPremio =>
            !Novo && Atual is { Situacao: SituacaoConcurso.Encerrado, Premio: > 0 } || PagamentoPremio != null;

        /// <summary>Distribuição do fundo de reserva já lançada nas carteiras; <c>null</c> se ainda não foi.</summary>
        public BolaoVille.Domain.Carteiras.DistribuicaoReserva DistribuicaoReserva { get; set; }

        /// <summary>Motivo para ainda não distribuir o fundo de reserva (prêmio não pago, prazo para reclamações); <c>null</c> se pode.</summary>
        public string ImpedimentoReserva { get; set; }

        /// <summary>A área do fundo de reserva aparece nos concursos encerrados com fundo, ou já distribuído.</summary>
        public bool ExibeReserva =>
            !Novo && Atual is { Situacao: SituacaoConcurso.Encerrado } && ConcursoService.FundoReserva(Atual) > 0
            || DistribuicaoReserva != null;

        public bool Novo => string.IsNullOrEmpty(Id);

        /// <summary>A área de prêmios por faixa aparece depois de salvos os jogos e o resultado.</summary>
        public bool ExibePremiosFaixa => !Novo && AceitaPremiosFaixa(Atual);

        /// <summary>Concurso com jogos e resultado salvos, de modalidade com faixas de premiação.</summary>
        public static bool AceitaPremiosFaixa(Concurso concurso) =>
            concurso != null
            && concurso.Jogos.Count > 0
            && !string.IsNullOrWhiteSpace(concurso.Resultado)
            && CatalogoLoterias.Existe(concurso.Loteria)
            && CatalogoLoterias.Obter(concurso.Loteria).PermiteConferencia;

        public static ConcursoFormViewModel De(Concurso c) => new()
        {
            Id = c.Id,
            Titulo = c.Titulo,
            Loteria = c.Loteria,
            NumeroConcurso = c.NumeroConcurso,
            DataSorteio = c.DataSorteio,
            Situacao = c.Situacao,
            Premio = c.Premio,
            ValorPorJogo = c.ValorPorJogo,
            ApostasEfetivadas = c.ApostasEfetivadas,
            PercentualAdministrador = c.PercentualAdministrador,
            PercentualReserva = c.PercentualReserva,
            Resultado = c.Resultado,
            Atual = c
        };

        public void AplicarEm(Concurso c)
        {
            c.Titulo = Titulo.Trim();
            c.Loteria = Loteria;
            c.NumeroConcurso = NumeroConcurso;
            c.DataSorteio = DataSorteio;
            c.Situacao = Situacao;
            c.Premio = Premio;
            c.ValorPorJogo = ValorPorJogo;
            c.ApostasEfetivadas = ApostasEfetivadas;
            c.PercentualAdministrador = PercentualAdministrador;
            c.PercentualReserva = PercentualReserva;
            c.Resultado = string.IsNullOrWhiteSpace(Resultado) ? null : Resultado.Replace(" ", string.Empty);
        }
    }

    public class EntrarViewModel
    {
        [Display(Name = "Senha de administrador")]
        [Required(ErrorMessage = "Informe a senha.")]
        [DataType(DataType.Password)]
        public string Senha { get; set; }

        public string ReturnUrl { get; set; }

        public bool SenhaConfigurada { get; set; } = true;
    }

    /// <summary>Tela de manutenção do histórico de sorteios.</summary>
    public class HistoricoAdminViewModel
    {
        public Loteria Loteria { get; init; }

        public int TotalConcursos { get; init; }

        public IReadOnlyList<SorteioHistorico> Recentes { get; init; } = new List<SorteioHistorico>();

        // Campos do formulário "Incluir sorteio"
        public TipoConcurso TipoLoteria { get; set; }

        [Display(Name = "Dezenas sorteadas")]
        public string Dezenas { get; set; }

        [Display(Name = "2º sorteio")]
        public string DezenasSegundoSorteio { get; set; }

        [Display(Name = "Nº do concurso")]
        public int? NumeroConcurso { get; set; }

        [Display(Name = "Data do sorteio")]
        public DateOnly? Data { get; set; }

        public bool DuasExtracoes => Loteria?.SorteiosPorConcurso > 1;

        /// <summary>Situação do histórico (só nas modalidades com API).</summary>
        public Data.SituacaoHistorico Situacao { get; init; }

        /// <summary>Próximo concurso gravado pela última atualização (só nas modalidades com API).</summary>
        public ProximoConcurso Proximo { get; init; }

        /// <summary>Quando foi a última atualização pela API (UTC); <c>null</c> se ainda não houve desde que o site iniciou.</summary>
        public DateTime? UltimaAtualizacao { get; init; }

        /// <summary>O que a última atualização fez nesta modalidade.</summary>
        public Services.Resultados.ResultadoSincronizacao ResultadoAtualizacao { get; init; }
    }

    /// <summary>Revisão dos PIX lidos do extrato antes da importação na carteira.</summary>
    public class RevisarPixViewModel
    {
        public string Cliente { get; set; }

        public string Periodo { get; set; }

        public List<LinhaPixRevisao> Linhas { get; set; } = new();

        /// <summary>Lançamentos do extrato que não são PIX recebidos (débitos, saldos).</summary>
        public int OutrosLancamentos { get; set; }

        public List<string> LinhasNaoReconhecidas { get; set; } = new();

        /// <summary>Motivo de a importação não ter sido feita (PIX marcados com problema).</summary>
        [BindNever]
        public string Erro { get; set; }

        public int ComDivergencia => Linhas.Count(l => l.SaldoConfere == false);
    }

    /// <summary>
    /// Uma linha da revisão. Os dados do extrato vão em campos ocultos e voltam
    /// no POST com o nome e o valor (editáveis), para a revisão poder ser
    /// mostrada de novo quando algum PIX marcado tem problema.
    /// </summary>
    public class LinhaPixRevisao
    {
        public bool Selecionado { get; set; }

        public DateTime DataHora { get; set; }

        public string Documento { get; set; }

        public string Historico { get; set; }

        public string NomeExtrato { get; set; }

        /// <summary>Nome do participante (pode ser corrigido na revisão).</summary>
        public string Participante { get; set; }

        public decimal Valor { get; set; }

        public bool? SaldoConfere { get; set; }

        /// <summary>Onde este PIX já foi importado ("na carteira de Ana"), se foi.</summary>
        [BindNever]
        public string JaImportadoEm { get; set; }

        /// <summary>O nome não é de nenhum participante cadastrado: a importação cria um novo.</summary>
        [BindNever]
        public bool ParticipanteNovo { get; set; }

        /// <summary>Problema que impediu a importação (valor ou nome inválido).</summary>
        [BindNever]
        public string Problema { get; set; }
    }

    /// <summary>Planilha do concurso, no mesmo formato da que é enviada ao grupo.</summary>
    public class PlanilhaViewModel
    {
        public ConcursoViewModel Dados { get; init; }

        public BolaoOptions Bolao { get; init; }

        public Concurso Concurso => Dados.Concurso;

        /// <summary>% para conferência: participantes + administrador.</summary>
        public decimal PercentualConferencia => Concurso.PercentualParticipantes + Concurso.PercentualAdministrador;

        public decimal ValorConferencia => Concurso.Premio * PercentualConferencia / 100m;

        /// <summary>Quando a planilha foi montada, no horário de Brasília (sem horário de verão desde 2019).</summary>
        public DateTime GeradaEm { get; init; } = DateTime.UtcNow.AddHours(-3);
    }

    /// <summary>
    /// Tela "Vincular participantes": quem tem saldo na carteira, com o valor a
    /// vincular ao concurso (sai da carteira como aposta).
    /// </summary>
    public class VincularParticipantesViewModel
    {
        public Concurso Concurso { get; init; }

        public IReadOnlyList<LinhaVinculacaoTela> Linhas { get; init; } = new List<LinhaVinculacaoTela>();

        /// <summary>Motivo de o concurso não receber vinculações (anterior à carteira, encerrado, prêmio pago).</summary>
        public string Impedimento { get; init; }

        /// <summary>Valores com problema: nada foi vinculado.</summary>
        public string Erro { get; set; }

        /// <summary>Limite de aporte por participante em cada concurso (cláusula 3); zero sem limite.</summary>
        public decimal LimiteAporte { get; init; }

        public decimal TotalSaldo => Linhas.Sum(l => l.Participante.Saldo);

        public decimal TotalAVincular => Linhas.Sum(l => l.Valor);

        /// <summary>Valor do concurso hoje (cota de todos os participantes, inclusive os sem saldo).</summary>
        public decimal TotalNoConcurso => Concurso.TotalArrecadado;
    }

    /// <summary>Uma linha da vinculação, como a tela mostra.</summary>
    /// <param name="Valor">Valor a vincular: o saldo da carteira, ou o que foi digitado.</param>
    /// <param name="Digitado">Texto digitado que não pôde ser lido (volta para corrigir); <c>null</c> mostra o <paramref name="Valor"/>.</param>
    /// <param name="Problema">Por que o valor não foi aceito.</param>
    public record LinhaVinculacaoTela(Domain.Carteiras.ParticipanteParaVincular Participante, decimal Valor, string Digitado, string Problema)
    {
        /// <summary>Valor no concurso depois de vincular o valor sugerido.</summary>
        public decimal NoConcursoDepois => Participante.NoConcurso + Valor;

        /// <summary>Saldo da carteira depois de vincular (negativo quando o valor passa do saldo).</summary>
        public decimal SaldoDepois => Participante.Saldo - Valor;

        /// <summary>Quanto o valor no concurso passa do limite de aporte; zero dentro dele ou para o administrador.</summary>
        public decimal Excedente(decimal limite) =>
            Domain.Bolao.LimiteAporte.Excedente(NoConcursoDepois, limite, Participante.Administrador);
    }

    /// <summary>Uma linha do formulário de vinculação, como volta no POST.</summary>
    public class LinhaVinculacao
    {
        public int ParticipanteId { get; set; }

        /// <summary>Valor a vincular agora (zero: o participante fica como está).</summary>
        public decimal Valor { get; set; }

        /// <summary>Valor do participante no concurso quando a tela foi aberta (evita debitar em dobro).</summary>
        public decimal NoConcursoAntes { get; set; }
    }

    /// <summary>Lista pública de resultados oficiais da Caixa.</summary>
    public class ResultadosViewModel
    {
        public Loteria Loteria { get; init; }

        public PaginaResultados Pagina { get; set; }

        /// <summary>Número de concurso pesquisado; <c>null</c> na listagem.</summary>
        public int? Busca { get; init; }

        /// <summary>Próximo concurso em aberto na Caixa (<c>null</c> se não divulgado).</summary>
        public ProximoConcursoViewModel Proximo { get; set; }
    }
}
