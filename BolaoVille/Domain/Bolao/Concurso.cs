using BolaoVille.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace BolaoVille.Domain.Bolao
{
    public enum SituacaoConcurso
    {
        /// <summary>Recebendo os PIX dos participantes.</summary>
        Arrecadando = 0,

        /// <summary>Jogos feitos na Caixa, aguardando o sorteio.</summary>
        Apostado = 1,

        /// <summary>Sorteio realizado.</summary>
        Encerrado = 2
    }

    /// <summary>
    /// Uma rodada do bolão: quem participou, quanto cada um aportou, os jogos
    /// feitos e os comprovantes. Segue as regras da planilha: todo o valor
    /// arrecadado vira jogos e o prêmio é dividido entre participantes,
    /// administrador e fundo de reserva.
    /// </summary>
    public class Concurso
    {
        public string Id { get; set; }

        public string Titulo { get; set; }

        public TipoConcurso Loteria { get; set; } = TipoConcurso.MegaSena;

        /// <summary>Número do concurso na Caixa.</summary>
        public int? NumeroConcurso { get; set; }

        public DateOnly? DataSorteio { get; set; }

        public SituacaoConcurso Situacao { get; set; }

        /// <summary>Prêmio estimado (ou pago) da faixa principal.</summary>
        public decimal Premio { get; set; }

        public decimal ValorPorJogo { get; set; }

        public int ApostasEfetivadas { get; set; }

        public decimal PercentualAdministrador { get; set; } = 5m;

        public decimal PercentualReserva { get; set; } = 10m;

        /// <summary>Dezenas sorteadas, separadas por vírgula (vazio até o sorteio).</summary>
        public string Resultado { get; set; }

        public List<ParticipanteConcurso> Participantes { get; set; } = new();

        /// <summary>
        /// Jogos realizados, um por item ("1,5,12,23,44,51"). Vêm dos
        /// comprovantes da Caixa enviados em PDF (somente leitura nas telas).
        /// </summary>
        public List<string> Jogos { get; set; } = new();

        /// <summary>Jogos digitados antes da leitura dos comprovantes (sem PDF de origem).</summary>
        public int JogosSemComprovante { get; set; }

        /// <summary>
        /// Jogos gerados e enviados ao concurso, em fila para pagamento na
        /// Caixa. Ficam pagos quando um comprovante traz as mesmas dezenas.
        /// </summary>
        public List<JogoFila> Fila { get; set; } = new();

        public List<Comprovante> Comprovantes { get; set; } = new();

        /// <summary>
        /// Valor do prêmio de cada faixa (acertos → valor por aposta premiada),
        /// informado depois do sorteio. Tem prioridade sobre os valores fixos
        /// e o prêmio estimado na conferência dos jogos.
        /// </summary>
        public Dictionary<int, decimal> PremiosFaixa { get; set; } = new();

        /// <summary>PIX importados do extrato bancário.</summary>
        public List<PixRecebido> Pix { get; set; } = new();

        public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

        public DateTime AtualizadoEm { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// PIX, avulso e aposta deste concurso entram na carteira dos
        /// participantes (somente leitura: definido na criação do concurso;
        /// os concursos anteriores à carteira ficam de fora).
        /// </summary>
        public bool LancaNaCarteira { get; set; }

        // ------------------------------------------------------------------
        // Valores calculados (não são gravados)
        // ------------------------------------------------------------------

        /// <summary>Valor disponível para jogos: recebido + saldos em conta usados.</summary>
        [JsonIgnore]
        public decimal TotalArrecadado => TotalRecebido + TotalSaldoEmConta;

        /// <summary>Dinheiro novo neste concurso (PIX + avulso).</summary>
        [JsonIgnore]
        public decimal TotalRecebido => Participantes.Sum(p => p.Apostado);

        /// <summary>Saldos das carteiras dos participantes usados neste concurso.</summary>
        [JsonIgnore]
        public decimal TotalSaldoEmConta => Participantes.Sum(p => p.SaldoEmConta);

        /// <summary>
        /// Apostas simples dos jogos pagos na Caixa (lidos dos comprovantes): um jogo
        /// de 7 dezenas na Mega-Sena vale 7, como em "Apostas efetivadas". <c>null</c>
        /// quando a modalidade não tem conferência ou algum jogo não pôde ser lido.
        /// </summary>
        [JsonIgnore]
        public long? ApostasNosJogos
        {
            get
            {
                if (!CatalogoLoterias.Existe(Loteria) || !CatalogoLoterias.Obter(Loteria).PermiteConferencia)
                {
                    return null;
                }

                var porAposta = CatalogoLoterias.Obter(Loteria).DezenasPorAposta;

                try
                {
                    return Jogos.Sum(j => Services.Conferencia.Combinatoria.Combinacoes(ListaNumeros.Ler(j).Count, porAposta));
                }
                catch (Exception ex) when (ex is FormatException or OverflowException)
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Apostas que valem para o total aplicado. Em andamento, o maior entre as
        /// apostas efetivadas (digitadas) e as dos jogos pagos: o que já foi pago na
        /// Caixa conta mesmo antes de o número ser atualizado. Encerrado, valem as
        /// digitadas (o rateio já fechado não muda); só sem elas, as dos jogos pagos.
        /// </summary>
        [JsonIgnore]
        public long ApostasConsideradas
        {
            get
            {
                var nosJogos = ApostasNosJogos ?? 0;

                if (Situacao == SituacaoConcurso.Encerrado)
                {
                    return ApostasEfetivadas > 0 ? ApostasEfetivadas : nosJogos;
                }

                return Math.Max(ApostasEfetivadas, nosJogos);
            }
        }

        /// <summary>Valor em jogos: apostas consideradas × valor de cada jogo.</summary>
        [JsonIgnore]
        public decimal TotalAplicado => ApostasConsideradas * ValorPorJogo;

        /// <summary>Valor arrecadado que ainda não virou jogo.</summary>
        [JsonIgnore]
        public decimal ARealizar => Math.Max(0, TotalArrecadado - TotalAplicado);

        /// <summary>
        /// Margem: excedente de jogos que o administrador paga além do valor
        /// arrecadado (ex.: R$ 1.000 em jogos e R$ 900 recebidos = R$ 100).
        /// Diminui sozinha quando chegam novos PIX. No rateio, é a cota de
        /// quem pagou o excedente.
        /// </summary>
        [JsonIgnore]
        public decimal Margem => Math.Max(0, TotalAplicado - TotalArrecadado);

        /// <summary>Base do rateio: total recebido mais a margem.</summary>
        [JsonIgnore]
        public decimal BaseRateio => TotalArrecadado + Margem;

        /// <summary>Participação (%) da margem no prêmio.</summary>
        [JsonIgnore]
        public decimal PercentualMargem => Percentual(Margem);

        [JsonIgnore]
        public decimal PremioMargem => Premio * PercentualMargem / 100m;

        /// <summary>Parte do prêmio dividida entre os participantes (ex.: 85%).</summary>
        [JsonIgnore]
        public decimal PercentualParticipantes => 100m - PercentualAdministrador - PercentualReserva;

        [JsonIgnore]
        public decimal PremioAdministrador => Premio * PercentualAdministrador / 100m;

        [JsonIgnore]
        public decimal PremioReserva => Premio * PercentualReserva / 100m;

        [JsonIgnore]
        public decimal PremioParticipantes => Premio * PercentualParticipantes / 100m;

        /// <summary>Dias para reclamar ou contestar valores, contados da data do sorteio (cláusula 14 do contrato).</summary>
        public const int DiasParaReclamacoes = 30;

        /// <summary>
        /// Último dia para reclamações: data do sorteio + 30 dias (cláusula 14).
        /// <c>null</c> antes de o concurso ser encerrado ou sem a data do sorteio.
        /// </summary>
        [JsonIgnore]
        public DateOnly? PrazoReclamacoes =>
            Situacao == SituacaoConcurso.Encerrado ? DataSorteio?.AddDays(DiasParaReclamacoes) : null;

        /// <summary>Passou o prazo de reclamações: os valores do concurso estão aceitos (cláusula 14).</summary>
        /// <param name="hoje">Data de hoje no horário de Brasília.</param>
        public bool ValoresAceitos(DateOnly hoje) => PrazoReclamacoes is DateOnly prazo && hoje > prazo;

        /// <summary>
        /// Participação (%) do participante no prêmio:
        /// (apostado + saldo em conta) × percentual dos participantes ÷ (total arrecadado + margem).
        /// </summary>
        public decimal PercentualRelativo(ParticipanteConcurso participante) => Percentual(participante.Cota);

        private decimal Percentual(decimal valor)
        {
            var baseRateio = BaseRateio;
            return baseRateio <= 0 ? 0 : valor * PercentualParticipantes / baseRateio;
        }

        public decimal PremioEstimado(ParticipanteConcurso participante) =>
            Premio * PercentualRelativo(participante) / 100m;

        /// <summary>
        /// Participantes cuja cota (apostado + saldo em conta) passa do limite de
        /// aporte por concurso (cláusula 3), em ordem alfabética. O administrador
        /// é isento. Só avisa: os valores e o rateio não mudam.
        /// </summary>
        public IReadOnlyList<ParticipanteConcurso> AcimaDoLimite(decimal limite) =>
            Participantes
                .Where(p => p.Excedente(limite) > 0)
                .OrderBy(p => p.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
                .ToList();

        [JsonIgnore]
        public string Nome => CatalogoLoterias.Existe(Loteria) ? CatalogoLoterias.Obter(Loteria).Nome : Loteria.ToString();
    }

    public class ParticipanteConcurso
    {
        public string Nome { get; set; }

        /// <summary>Total apostado (PIX + avulso).</summary>
        public decimal Apostado { get; set; }

        /// <summary>Soma dos PIX recebidos do participante.</summary>
        public decimal ValorPix { get; set; }

        /// <summary>Valor recebido fora do PIX.</summary>
        public decimal ValorAvulso { get; set; }

        /// <summary>
        /// Saldo da carteira do participante usado neste concurso (carregado
        /// na tela "Saldos em conta"). Nos concursos anteriores à carteira, é
        /// o antigo "Result Ant.": prêmio do concurso anterior reinvestido.
        /// </summary>
        public decimal SaldoEmConta { get; set; }

        /// <summary>Participação no rateio: apostado + saldo em conta.</summary>
        [JsonIgnore]
        public decimal Cota => Apostado + SaldoEmConta;

        /// <summary>
        /// Cadastro marcado como do administrador: isento do limite de aporte por
        /// concurso (cláusula 3 do contrato).
        /// </summary>
        public bool Administrador { get; set; }

        /// <summary>Quanto a cota passa do limite de aporte por concurso; zero dentro do limite ou para o administrador.</summary>
        public decimal Excedente(decimal limite) => LimiteAporte.Excedente(Cota, limite, Administrador);
    }

    /// <summary>PIX recebido de um participante, lido do extrato.</summary>
    public class PixRecebido
    {
        public long Id { get; set; }

        public DateTime DataHora { get; set; }

        public string Documento { get; set; }

        public string Historico { get; set; }

        /// <summary>Nome do favorecido como veio no extrato.</summary>
        public string NomeExtrato { get; set; }

        /// <summary>Participante a quem o PIX foi atribuído.</summary>
        public string Participante { get; set; }

        public decimal Valor { get; set; }
    }

    /// <summary>PIX lido do extrato e confirmado pelo administrador para importação.</summary>
    public record PixParaImportar(DateTime DataHora, string Documento, string Historico, string NomeExtrato, string Participante, decimal Valor)
    {
        /// <summary>
        /// Identifica o lançamento no extrato (evita importar duas vezes). Não
        /// inclui o valor: ele pode ser corrigido na revisão (erro do OCR), e o
        /// mesmo extrato lido de novo traria o valor errado como se fosse outro PIX.
        /// </summary>
        public string Chave => ChavePix(DataHora, Documento);

        public static string ChavePix(DateTime dataHora, string documento) =>
            $"{dataHora:yyyyMMddHHmmss}|{documento?.Trim()}";
    }

    /// <summary>Jogo na fila para pagamento.</summary>
    public class JogoFila
    {
        public long Id { get; set; }

        /// <summary>Dezenas em ordem crescente, separadas por vírgula.</summary>
        public string Dezenas { get; set; }

        /// <summary>Um comprovante enviado trouxe este jogo.</summary>
        public bool Pago { get; set; }

        /// <summary>Nome do PDF que pagou o jogo; <c>null</c> enquanto não pago.</summary>
        public string Comprovante { get; set; }
    }

    /// <summary>PDF com o comprovante dos jogos feitos na Caixa.</summary>
    public class Comprovante
    {
        /// <summary>Nome do arquivo gravado (gerado pelo sistema).</summary>
        public string Arquivo { get; set; }

        /// <summary>Nome do arquivo enviado pelo administrador.</summary>
        public string NomeOriginal { get; set; }

        public long Tamanho { get; set; }

        public DateTime EnviadoEm { get; set; } = DateTime.UtcNow;

        /// <summary>"Número da Compra" lido do PDF (evita enviar a mesma compra duas vezes).</summary>
        public string NumeroCompra { get; set; }

        /// <summary>Jogos lidos deste PDF.</summary>
        public int QuantidadeJogos { get; set; }

        /// <summary>Jogos da fila marcados como pagos por este PDF (preenchido só ao enviar).</summary>
        [JsonIgnore]
        public int JogosDaFilaPagos { get; set; }
    }
}
