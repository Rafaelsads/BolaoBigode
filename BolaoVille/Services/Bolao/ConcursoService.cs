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
    /// <summary>Regras dos concursos do bolão que não dependem de tela.</summary>
    public class ConcursoService
    {
        private readonly ConferenciaService _conferencia;

        public ConcursoService(ConferenciaService conferencia)
        {
            _conferencia = conferencia;
        }

        /// <summary>
        /// Identificador legível para a URL: "Mega-Sena 24/2026" → "mega-sena-24-2026".
        /// Recebe os ids existentes para não repetir.
        /// </summary>
        public static string CriarId(string titulo, IEnumerable<string> existentes)
        {
            var baseId = Textos.ParaUrl(titulo);

            if (baseId.Length == 0)
            {
                baseId = "concurso";
            }

            if (baseId.Length > 70)
            {
                baseId = baseId[..70].Trim('-');
            }

            var usados = new HashSet<string>(existentes ?? Enumerable.Empty<string>());
            var id = baseId;

            for (var i = 2; usados.Contains(id); i++)
            {
                id = $"{baseId}-{i}";
            }

            return id;
        }

        /// <summary>
        /// Valida e normaliza os jogos digitados (um por linha ou separados por "|").
        /// </summary>
        /// <exception cref="InvalidOperationException">Jogo fora das regras da loteria (mensagem para o usuário).</exception>
        public static List<string> LerJogos(TipoConcurso tipo, string texto)
        {
            var loteria = CatalogoLoterias.Obter(tipo);
            var jogos = new List<string>();
            var numero = 0;

            foreach (var linha in ListaNumeros.SepararJogos(texto))
            {
                numero++;
                List<int> dezenas;

                try
                {
                    dezenas = ListaNumeros.Ler(linha);
                }
                catch (FormatException)
                {
                    throw new InvalidOperationException($"O jogo {numero} (\"{linha}\") tem caracteres que não são números.");
                }

                dezenas.Sort();

                if (dezenas.Count < loteria.DezenasPorAposta)
                {
                    throw new InvalidOperationException(
                        $"O jogo {numero} tem {dezenas.Count} dezenas; a {loteria.Nome} exige no mínimo {loteria.DezenasPorAposta}.");
                }

                if (dezenas.Any(d => d < loteria.DezenaMinima || d > loteria.DezenaMaxima))
                {
                    throw new InvalidOperationException(
                        $"O jogo {numero} tem dezenas fora do intervalo da {loteria.Nome} ({loteria.DezenaMinima} a {loteria.DezenaMaxima}).");
                }

                jogos.Add(string.Join(",", dezenas));
            }

            return jogos;
        }

        /// <summary>
        /// Lê os jogos favoritos digitados: as regras de <see cref="LerJogos"/> e o
        /// máximo de dezenas da aposta. Sem o máximo, vários jogos colados na mesma
        /// linha virariam um jogo só, com dezenas demais.
        /// </summary>
        /// <exception cref="InvalidOperationException">Jogo fora das regras da loteria (mensagem para o usuário).</exception>
        public static List<string> LerFavoritos(TipoConcurso tipo, string texto)
        {
            var loteria = CatalogoLoterias.Obter(tipo);
            var jogos = LerJogos(tipo, texto);

            for (var i = 0; i < jogos.Count; i++)
            {
                var dezenas = ListaNumeros.Ler(jogos[i]).Count;

                if (dezenas > loteria.MaximoDezenasPorAposta)
                {
                    throw new InvalidOperationException(
                        $"O jogo {i + 1} tem {dezenas} dezenas; a {loteria.Nome} aceita no máximo {loteria.MaximoDezenasPorAposta}. " +
                        "Digite um jogo por linha.");
                }
            }

            return jogos;
        }

        /// <summary>
        /// Lê o resultado oficial de um sorteio para o histórico: exatamente a
        /// quantidade de dezenas sorteadas, no intervalo da loteria e sem
        /// repetição.
        /// </summary>
        /// <exception cref="InvalidOperationException">Resultado fora das regras (mensagem para o usuário).</exception>
        public static int[] LerSorteioOficial(TipoConcurso tipo, string texto)
        {
            var loteria = CatalogoLoterias.Obter(tipo);
            var partes = (texto ?? string.Empty).Split(new[] { ',', ';', ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
            var dezenas = new int[partes.Length];

            for (var i = 0; i < partes.Length; i++)
            {
                if (!int.TryParse(partes[i], NumberStyles.None, CultureInfo.InvariantCulture, out dezenas[i]))
                {
                    throw new InvalidOperationException($"\"{partes[i]}\" não é um número válido.");
                }
            }

            if (dezenas.Length != loteria.DezenasSorteadas)
            {
                throw new InvalidOperationException(
                    $"Informe {loteria.DezenasSorteadas} números para a {loteria.Nome}; foram informados {dezenas.Length}.");
            }

            if (dezenas.Any(d => d < loteria.DezenaMinima || d > loteria.DezenaMaxima))
            {
                throw new InvalidOperationException(
                    $"Os números da {loteria.Nome} vão de {loteria.DezenaMinima} a {loteria.DezenaMaxima}.");
            }

            if (dezenas.Distinct().Count() != dezenas.Length)
            {
                throw new InvalidOperationException("O resultado tem dezenas repetidas.");
            }

            Array.Sort(dezenas);
            return dezenas;
        }

        /// <summary>
        /// Parte de cada participante no prêmio de um concurso encerrado, para
        /// o pagamento nas carteiras, sobre o "R$ Prêmio" informado (o prêmio real
        /// recebido). Veja <see cref="Concurso.PartesDoPremio"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">Concurso não encerrado ou sem prêmio (mensagem para o usuário).</exception>
        public static IReadOnlyList<PremioParticipante> CalcularPremios(Concurso concurso)
        {
            ArgumentNullException.ThrowIfNull(concurso);

            if (concurso.Situacao != SituacaoConcurso.Encerrado)
            {
                throw new InvalidOperationException(
                    $"O concurso \"{concurso.Titulo}\" ainda não está encerrado. Marque-o como \"Encerrado\" e informe em \"Prêmio\" o valor recebido.");
            }

            if (concurso.Premio <= 0)
            {
                throw new InvalidOperationException($"O concurso \"{concurso.Titulo}\" não tem prêmio informado.");
            }

            return concurso.PartesDoPremio(concurso.Premio)
                .Select(p => new PremioParticipante(p.Participante.Nome, p.Valor))
                .Where(s => s.Valor > 0)
                .OrderBy(s => s.Nome, Brasil.OrdemAlfabetica)
                .ToList();
        }

        /// <summary>
        /// Fundo de reserva em centavos (cláusula 7): o percentual da reserva sobre
        /// o prêmio, truncado no centavo para nunca passar do valor reservado.
        /// </summary>
        public static decimal FundoReserva(Concurso concurso)
        {
            ArgumentNullException.ThrowIfNull(concurso);
            return Math.Max(0, Concurso.TruncarNoCentavo(concurso.PremioReserva));
        }

        /// <summary>
        /// Parte de cada participante no saldo do fundo de reserva (cláusula 7.2):
        /// <paramref name="valor"/> (o fundo menos as despesas pagas com ele)
        /// dividido só entre os participantes, pelo valor apostado de cada um. O
        /// fundo não é do Administrador: a margem só entra depois de assumida por
        /// um participante (inclusive o Administrador, pela carteira dele), e os
        /// centavos da divisão também vão para os participantes (<see cref="Rateio.Dividir"/>).
        /// </summary>
        public static IReadOnlyList<PremioParticipante> CalcularReserva(Concurso concurso, decimal valor)
        {
            ArgumentNullException.ThrowIfNull(concurso);
            var partes = Rateio.Dividir(valor, concurso.Participantes.Select(p => p.ValorApostado).ToList());

            return concurso.Participantes
                .Select((p, i) => new PremioParticipante(p.Nome, partes[i]))
                .Where(s => s.Valor > 0)
                .OrderBy(s => s.Nome, Brasil.OrdemAlfabetica)
                .ToList();
        }

        /// <summary>
        /// Motivo para ainda não distribuir o fundo de reserva; <c>null</c> quando
        /// pode. O fundo é distribuído com o concurso encerrado, o prêmio já pago
        /// nas carteiras e o prazo para reclamações vencido (cláusulas 7.2 e 14).
        /// </summary>
        /// <param name="hoje">Data de hoje no horário de Brasília.</param>
        public static string ImpedimentoDistribuicaoReserva(Concurso concurso, bool premioPago, DateOnly hoje)
        {
            ArgumentNullException.ThrowIfNull(concurso);
            var cultura = Brasil.Cultura;

            if (concurso.Situacao != SituacaoConcurso.Encerrado)
            {
                return "O fundo de reserva só é distribuído depois que o concurso é encerrado.";
            }

            if (FundoReserva(concurso) <= 0)
            {
                return "Este concurso não tem fundo de reserva: o prêmio ou o percentual da reserva está zerado.";
            }

            if (!premioPago)
            {
                return "Lance antes o pagamento do prêmio nas carteiras: o fundo de reserva é distribuído depois dele.";
            }

            if (concurso.PrazoReclamacoes is not DateOnly prazo)
            {
                return "Informe a data do sorteio: o prazo para reclamações (cláusula 14) é contado a partir dela.";
            }

            if (!concurso.ValoresAceitos(hoje))
            {
                return $"O fundo de reserva pode ser distribuído a partir de {prazo.AddDays(1).ToString("dd/MM/yyyy", cultura)}, " +
                    $"depois do prazo para reclamações, que vai até {prazo.ToString("dd/MM/yyyy", cultura)} (cláusula 14).";
            }

            return null;
        }

        /// <summary>
        /// Sem a conferência completa dos jogos (concurso sem jogos ou resultado,
        /// ou faixa premiada sem valor), o pagamento do prêmio exige que o
        /// administrador digite o valor recebido para confirmar.
        /// </summary>
        public static bool PagamentoExigeConfirmacao(ConferenciaResultado conferencia) =>
            conferencia == null || conferencia.PossuiValoresIndefinidos;

        /// <summary>
        /// Motivo para não lançar o prêmio nas carteiras, pela conferência dos
        /// jogos com o resultado; <c>null</c> quando pode lançar. Evita pagar o
        /// prêmio estimado da Caixa, que fica no campo "Prêmio" até ser trocado
        /// pelo valor ganho. Prêmio menor que o ganho é aceito (ex.: líquido do
        /// imposto de renda). Sem conferência completa, vale o valor informado.
        /// </summary>
        public static string ImpedimentoPagamentoPremio(Concurso concurso, ConferenciaResultado conferencia)
        {
            ArgumentNullException.ThrowIfNull(concurso);

            if (conferencia == null || conferencia.PossuiValoresIndefinidos)
            {
                return null;
            }

            var cultura = Brasil.Cultura;

            if (conferencia.TotalPremio <= 0)
            {
                return "Os jogos deste concurso não foram premiados (conferência com o resultado): não há prêmio para lançar.";
            }

            if (concurso.Premio > conferencia.TotalPremio)
            {
                return $"O prêmio do concurso ({concurso.Premio.ToString("C", cultura)}) é maior que o total ganho pelos jogos " +
                    $"({conferencia.TotalPremio.ToString("C", cultura)}): provavelmente ainda é o prêmio estimado. " +
                    "Atualize o prêmio com o valor recebido (em \"Prêmio por faixa\" ou no campo Prêmio) antes de lançar.";
            }

            return null;
        }

        /// <summary>
        /// Confere os jogos do concurso quando o resultado já foi informado.
        /// Retorna <c>null</c> se ainda não há resultado ou jogos.
        /// </summary>
        /// <param name="oficial">
        /// Resultado oficial do concurso, com o rateio da Caixa. Os valores do
        /// rateio valem quando o resultado conferido é o mesmo; os informados
        /// pelo administrador têm prioridade.
        /// </param>
        public (ConferenciaResultado Conferencia, string Erro) Conferir(Concurso concurso, ConcursoOficial oficial = null)
        {
            if (concurso == null || string.IsNullOrWhiteSpace(concurso.Resultado) || concurso.Jogos.Count == 0
                || !CatalogoLoterias.PermiteConferencia(concurso.Loteria))
            {
                return (null, null);
            }

            try
            {
                var valores = new Dictionary<int, decimal>();

                if (RateioValePara(concurso, oficial))
                {
                    foreach (var (acertos, valor) in oficial.PremiosPorAcertos())
                    {
                        valores[acertos] = valor;
                    }
                }

                foreach (var (acertos, valor) in concurso.PremiosFaixa)
                {
                    valores[acertos] = valor;
                }

                // Com valores por faixa (do rateio ou informados), o "Prêmio" do concurso
                // pode ser o total ganho pelo bolão; não serve mais de valor da faixa principal.
                var premioPrincipal = valores.Count > 0 ? 0 : concurso.Premio;
                var resultado = _conferencia.Conferir(concurso.Loteria, concurso.Resultado, string.Join("|", concurso.Jogos),
                    premioPrincipal, valores);
                return (resultado, null);
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException)
            {
                return (null, ex.Message);
            }
        }

        /// <summary>
        /// O rateio oficial vale para a conferência: há rateio e as dezenas
        /// conferidas são as do 1º sorteio oficial (em qualquer ordem).
        /// </summary>
        public static bool RateioValePara(Concurso concurso, ConcursoOficial oficial)
        {
            if (oficial == null || oficial.Rateio.Count == 0 || string.IsNullOrWhiteSpace(concurso?.Resultado))
            {
                return false;
            }

            try
            {
                return ListaNumeros.Ler(concurso.Resultado).OrderBy(d => d).SequenceEqual(oficial.Extracoes[0].OrderBy(d => d));
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }

    /// <summary>Parte de um participante no prêmio do concurso.</summary>
    public record PremioParticipante(string Nome, decimal Valor);

    /// <summary>Seção <c>Bolao</c> do appsettings: dados exibidos na tela inicial.</summary>
    public class BolaoOptions
    {
        public const string Secao = "Bolao";

        public string Nome { get; set; } = "BolãoVille";

        /// <summary>
        /// Limite de aporte por participante em cada concurso (cláusula 3 do
        /// contrato): o valor apostado por ele no concurso. O sistema só
        /// avisa quando alguém passa dele; zero desliga o aviso.
        /// </summary>
        public decimal LimiteAportePorConcurso { get; set; } = LimiteAporte.DoContrato;

        public PixOptions Pix { get; set; } = new();

        /// <summary>Número de WhatsApp com DDI e DDD, só dígitos (ex.: 5541999999999).</summary>
        public string WhatsApp { get; set; }

        public string WhatsAppFormatado =>
            WhatsApp is { Length: 13 }
                ? $"({WhatsApp.Substring(2, 2)}) {WhatsApp.Substring(4, 5)}-{WhatsApp.Substring(9)}"
                : WhatsApp;

        /// <summary>Link do WhatsApp com mensagem pronta pedindo a chave PIX.</summary>
        public string WhatsAppPedirPix =>
            $"https://wa.me/{WhatsApp}?text={Uri.EscapeDataString($"Olá! Quero participar do {Nome}. Pode me enviar a chave PIX?")}";

        /// <summary>Link do WhatsApp pedindo a chave PIX depois de aceitar as regras (com nome e versão aceita).</summary>
        public string WhatsAppPedirPixAposAceite(string participante, string versao) =>
            $"https://wa.me/{WhatsApp}?text={Uri.EscapeDataString($"Olá! Sou {participante}, li e aceitei as regras do {Nome} (versão {versao}). Pode me enviar a chave PIX?")}";
    }

    /// <summary>
    /// Dados do PIX exibidos ao público. A chave verdadeira (CPF) nunca fica no
    /// sistema: a tela mostra só a versão mascarada e pede que o interessado
    /// chame no WhatsApp para receber a chave completa.
    /// </summary>
    public class PixOptions
    {
        /// <summary>Chave já mascarada para exibição (ex.: ***.291.209-**). Nunca a chave completa.</summary>
        public string ChaveMascarada { get; set; }

        /// <summary>Tipo da chave exibido na tela (CPF, e-mail, telefone, aleatória).</summary>
        public string TipoChave { get; set; }

        public string Favorecido { get; set; }

        public string Banco { get; set; }

        public bool Configurado => !string.IsNullOrWhiteSpace(ChaveMascarada);
    }

    /// <summary>
    /// Seção <c>Admin</c>: senha única do administrador. Não deve ficar no
    /// appsettings.json; use user-secrets (desenvolvimento) ou a variável de
    /// ambiente <c>Admin__Senha</c> (produção).
    /// </summary>
    public class AdminOptions
    {
        public const string Secao = "Admin";

        public string Senha { get; set; }

        public bool Configurado => !string.IsNullOrEmpty(Senha);
    }
}
