using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static BolaoVille.Data.RegistroDeAlteracoes;

namespace BolaoVille.Data
{
    /// <summary>Resultado da importação dos PIX do extrato.</summary>
    public record ResultadoImportacaoPix(int Importados, int JaImportados, decimal ValorImportado);

    /// <summary>Concurso que ainda recebe jogos gerados (não encerrado).</summary>
    public record ConcursoEmAberto(string Id, string Titulo, DateOnly? DataSorteio, SituacaoConcurso Situacao);

    /// <summary>Resultado do envio de jogos gerados para a fila do concurso.</summary>
    /// <param name="Adicionados">Jogos novos na fila.</param>
    /// <param name="JaNaFila">Jogos ignorados porque já estavam na fila.</param>
    /// <param name="JaPagos">Jogos novos que já constavam em comprovante enviado (entraram pagos).</param>
    public record ResultadoFila(int Adicionados, int JaNaFila, int JaPagos);

    /// <summary>
    /// Armazenamento dos concursos do bolão, participantes, PIX e comprovantes.
    /// </summary>
    /// <remarks>
    /// Depois que o prêmio de um concurso é lançado nas carteiras, o rateio
    /// fica travado: participantes, PIX, valores, percentuais e situação não
    /// mudam mais (as operações lançam <see cref="InvalidOperationException"/>
    /// com a mensagem para o usuário) até o pagamento ser desfeito.
    /// </remarks>
    public interface IConcursoRepository
    {
        /// <summary>Concursos do sorteio mais recente para o mais antigo.</summary>
        IReadOnlyList<Concurso> Listar();

        /// <summary>
        /// Concursos com aposta do participante, do sorteio mais recente para o mais
        /// antigo. O nome vale sem diferença de acentos, maiúsculas e espaços
        /// (<see cref="ConcursoRepository.NormalizarNome"/>).
        /// </summary>
        IReadOnlyList<Concurso> ListarDoParticipante(string nome);

        /// <summary>Identificadores (da URL) de todos os concursos.</summary>
        IReadOnlyList<string> ListarIds();

        int Contar();

        /// <summary>Retorna <c>null</c> quando o concurso não existe.</summary>
        Concurso Obter(string id);

        /// <summary>Concurso em destaque na tela inicial (o mais recente).</summary>
        Concurso ObterAtual();

        /// <summary>
        /// O concurso em aberto (não encerrado) de sorteio mais recente; sem nenhum
        /// em aberto, o mais recente de todos (<see cref="ObterAtual"/>).
        /// </summary>
        Concurso ObterUltimoEmAberto();

        /// <summary>
        /// Cria ou atualiza os dados do concurso. Participantes, PIX e
        /// comprovantes (com os jogos lidos deles) têm operações próprias.
        /// </summary>
        /// <exception cref="InvalidOperationException">Prêmio já pago e mudança em valor, percentual, situação ou modalidade.</exception>
        void Salvar(Concurso concurso);

        /// <exception cref="InvalidOperationException">Prêmio do concurso já pago nas carteiras.</exception>
        void Excluir(string id);

        // Participantes e PIX ------------------------------------------------

        /// <summary>
        /// Para cada PIX informado (na mesma ordem), o título do concurso em
        /// que já foi importado, ou <c>null</c> se ainda não foi. O lançamento
        /// do extrato é reconhecido pela data, hora e documento, mesmo que o
        /// valor tenha sido corrigido na revisão.
        /// </summary>
        IReadOnlyList<string> PixJaImportados(IReadOnlyList<PixParaImportar> pix);

        /// <summary>
        /// Participante já cadastrado de cada nome lido do extrato (o mesmo
        /// nome, o participante que recebeu PIX com esse nome antes ou o único
        /// cujo nome começa por ele, já que a Caixa corta o nome em 18 letras);
        /// <c>null</c> quando seria um participante novo.
        /// </summary>
        IReadOnlyDictionary<string, string> ReconhecerParticipantes(IEnumerable<string> nomes);

        /// <summary>
        /// Dos nomes informados, os já cadastrados como participante, na forma
        /// de <see cref="ConcursoRepository.NormalizarNome"/> (sem acentos e em minúsculas).
        /// </summary>
        IReadOnlySet<string> NomesCadastrados(IEnumerable<string> nomes);

        /// <summary>
        /// Dos nomes informados, os de cadastros marcados como do administrador
        /// (isentos do limite de aporte), na forma de <see cref="ConcursoRepository.NormalizarNome"/>.
        /// </summary>
        IReadOnlySet<string> NomesDeAdministradores(IEnumerable<string> nomes);

        /// <summary>Importa os PIX, ignorando os já importados, e atualiza o total de cada participante.</summary>
        ResultadoImportacaoPix ImportarPix(string id, IReadOnlyList<PixParaImportar> pix);

        void ExcluirPix(string id, long pixId);

        /// <summary>
        /// Cria ou atualiza o participante no concurso com o valor recebido fora
        /// do PIX. O saldo em conta é mantido (só muda pelos saldos da carteira).
        /// </summary>
        void SalvarParticipante(string id, string nome, decimal valorAvulso);

        /// <summary>Remove o participante do concurso, inclusive os PIX atribuídos a ele.</summary>
        void RemoverParticipante(string id, string nome);

        /// <summary>
        /// Define o saldo em conta de cada participante (id → valor) usado no
        /// concurso, criando quem ainda não está nele e zerando os demais. A
        /// carteira acompanha: o saldo sai dela junto com a aposta.
        /// </summary>
        void DefinirSaldosEmConta(string id, IReadOnlyDictionary<int, decimal> saldos);

        // Comprovantes -------------------------------------------------------

        /// <summary>
        /// Grava o PDF e os jogos lidos dele (no fim da lista do concurso),
        /// marca como pagos os jogos da fila com as mesmas dezenas e devolve os
        /// dados do comprovante criado.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// A mesma compra (nº da compra) ou o mesmo arquivo já foi enviado ao concurso:
        /// os jogos contariam em dobro na conferência.
        /// </exception>
        Comprovante AdicionarComprovante(string id, string nomeOriginal, Stream conteudo,
            string numeroCompra = null, IReadOnlyList<string> jogos = null);

        /// <summary>Abre o PDF para leitura; <c>null</c> quando não existe.</summary>
        Stream AbrirComprovante(string id, string arquivo);

        /// <summary>Remove o PDF e os jogos lidos dele.</summary>
        void ExcluirComprovante(string id, string arquivo);

        /// <summary>Remove os jogos digitados antes da leitura dos comprovantes.</summary>
        int RemoverJogosSemComprovante(string id);

        // Fila de jogos para pagamento ---------------------------------------

        /// <summary>Concursos não encerrados da modalidade (do sorteio mais recente para o mais antigo).</summary>
        IReadOnlyList<ConcursoEmAberto> ListarEmAberto(TipoConcurso loteria);

        /// <summary>
        /// Põe os jogos ("1,5,12,...") no fim da fila do concurso, ignorando os
        /// que já estão nela, e marca como pagos os que já vieram em comprovante.
        /// </summary>
        ResultadoFila AdicionarNaFila(string id, IReadOnlyList<string> jogos);

        /// <summary>Tira da fila um jogo ainda não pago.</summary>
        bool RemoverDaFila(string id, long jogoFilaId);

        /// <summary>Tira da fila todos os jogos ainda não pagos; devolve quantos saíram.</summary>
        int RemoverNaoPagosDaFila(string id);

        // Prêmios por faixa --------------------------------------------------

        /// <summary>
        /// Substitui os valores de prêmio por faixa (acertos → valor). Faixas
        /// ausentes deixam de ter valor informado.
        /// </summary>
        /// <exception cref="InvalidOperationException">Prêmio do concurso já pago nas carteiras.</exception>
        void DefinirPremiosFaixa(string id, IReadOnlyDictionary<int, decimal> valores);
    }

    /// <summary>Implementação com Entity Framework Core e PostgreSQL.</summary>
    public class ConcursoRepository : IConcursoRepository
    {
        private static readonly Regex IdValido = new("^[a-z0-9][a-z0-9-]{0,79}$", RegexOptions.Compiled);
        private static readonly Regex ArquivoValido = new("^([a-f0-9]{32})\\.pdf$", RegexOptions.Compiled);

        /// <summary>
        /// A Caixa corta o nome do pagador em 18 caracteres. A partir deste
        /// tamanho, o nome do extrato pode ser o começo de um nome maior.
        /// </summary>
        internal const int TamanhoNomeCortadoNoExtrato = 15;

        private readonly BolaoDbContext _db;
        private readonly IOrigemAlteracao _origem;

        public ConcursoRepository(BolaoDbContext db, IOrigemAlteracao origem = null)
        {
            _db = db;
            _origem = origem;
        }

        public static bool IdEhValido(string id) => id != null && IdValido.IsMatch(id);

        public IReadOnlyList<Concurso> Listar() => Ordenados(Consulta());

        public IReadOnlyList<Concurso> ListarDoParticipante(string nome)
        {
            var normalizado = NormalizarNome(nome);

            if (normalizado.Length == 0)
            {
                return Array.Empty<Concurso>();
            }

            return Ordenados(Consulta().Where(c => c.Apostas.Any(a => a.Participante.NomeNormalizado == normalizado)));
        }

        /// <summary>Do sorteio mais recente para o mais antigo; sem data, os cadastrados por último primeiro.</summary>
        private static IReadOnlyList<Concurso> Ordenados(IQueryable<ConcursoEntidade> consulta) =>
            consulta
                .OrderByDescending(c => c.DataSorteio.HasValue)
                .ThenByDescending(c => c.DataSorteio)
                .ThenByDescending(c => c.CriadoEm)
                .AsEnumerable()
                .Select(ParaDominio)
                .ToList();

        public IReadOnlyList<string> ListarIds() => _db.Concursos.Select(c => c.Slug).ToList();

        public int Contar() => _db.Concursos.Count();

        public Concurso Obter(string id)
        {
            if (!IdEhValido(id))
            {
                return null;
            }

            var entidade = Consulta().FirstOrDefault(c => c.Slug == id);
            return entidade == null ? null : ParaDominio(entidade);
        }

        public Concurso ObterUltimoEmAberto()
        {
            var slug = _db.Concursos
                .Where(c => c.Situacao != SituacaoConcurso.Encerrado)
                .OrderByDescending(c => c.DataSorteio.HasValue)
                .ThenByDescending(c => c.DataSorteio)
                .ThenByDescending(c => c.CriadoEm)
                .Select(c => c.Slug)
                .FirstOrDefault();

            return slug == null ? ObterAtual() : Obter(slug);
        }

        public Concurso ObterAtual()
        {
            var slug = _db.Concursos
                .OrderByDescending(c => c.DataSorteio.HasValue)
                .ThenByDescending(c => c.DataSorteio)
                .ThenByDescending(c => c.CriadoEm)
                .Select(c => c.Slug)
                .FirstOrDefault();

            return slug == null ? null : Obter(slug);
        }

        public void Salvar(Concurso concurso)
        {
            ArgumentNullException.ThrowIfNull(concurso);

            if (!IdEhValido(concurso.Id))
            {
                throw new ArgumentException("Identificador de concurso inválido.", nameof(concurso));
            }

            var agora = DateTime.UtcNow;
            var entidade = _db.Concursos.FirstOrDefault(c => c.Slug == concurso.Id);
            var novo = entidade == null;
            var mudancas = string.Empty;

            if (novo)
            {
                // Todo concurso novo entra na carteira dos participantes.
                entidade = new ConcursoEntidade { Slug = concurso.Id, CriadoEm = agora, LancaNaCarteira = true };
                _db.Concursos.Add(entidade);
            }
            else
            {
                if (MudaORateio(entidade, concurso))
                {
                    GarantirPremioNaoPago(entidade, "o prêmio, o valor de cada jogo, as apostas, os percentuais, a situação e a modalidade");
                }

                mudancas = DescreverMudancas(entidade, concurso);
            }

            entidade.Titulo = concurso.Titulo;
            entidade.Loteria = concurso.Loteria;
            entidade.NumeroConcurso = concurso.NumeroConcurso;
            entidade.DataSorteio = concurso.DataSorteio;
            entidade.Situacao = concurso.Situacao;
            entidade.Premio = concurso.Premio;
            entidade.ValorPorJogo = concurso.ValorPorJogo;
            entidade.ApostasEfetivadas = concurso.ApostasEfetivadas;
            entidade.PercentualAdministrador = concurso.PercentualAdministrador;
            entidade.PercentualReserva = concurso.PercentualReserva;
            entidade.Resultado = LerDezenas(concurso.Resultado);
            entidade.AtualizadoEm = agora;

            if (novo)
            {
                _db.Registrar(_origem, AcaoAdmin.CriarConcurso, entidade, detalhe: DescreverConcurso(entidade));
            }
            else if (mudancas.Length > 0)
            {
                _db.Registrar(_origem, AcaoAdmin.AlterarConcurso, entidade, detalhe: mudancas);
            }

            _db.SaveChanges();

            concurso.CriadoEm = entidade.CriadoEm;
            concurso.AtualizadoEm = entidade.AtualizadoEm;
            concurso.LancaNaCarteira = entidade.LancaNaCarteira;
        }

        /// <summary>Campos que entram na divisão do prêmio (e no que já foi pago nas carteiras).</summary>
        private static bool MudaORateio(ConcursoEntidade atual, Concurso novo) =>
            atual.Loteria != novo.Loteria
            || atual.Situacao != novo.Situacao
            || atual.Premio != novo.Premio
            || atual.ValorPorJogo != novo.ValorPorJogo
            || atual.ApostasEfetivadas != novo.ApostasEfetivadas
            || atual.PercentualAdministrador != novo.PercentualAdministrador
            || atual.PercentualReserva != novo.PercentualReserva;

        /// <summary>Para o registro de alterações: "Prêmio: R$ 1.000,00 → R$ 2.000,00; Situação: Apostado → Encerrado".</summary>
        private static string DescreverMudancas(ConcursoEntidade atual, Concurso novo)
        {
            var mudancas = new List<string>();

            void Comparar<T>(string campo, T antes, T depois, Func<T, string> texto)
            {
                if (!EqualityComparer<T>.Default.Equals(antes, depois))
                {
                    mudancas.Add($"{campo}: {texto(antes)} → {texto(depois)}");
                }
            }

            Comparar("Título", atual.Titulo, novo.Titulo, t => t);
            Comparar("Modalidade", atual.Loteria, novo.Loteria, NomeLoteria);
            Comparar("Nº do concurso", atual.NumeroConcurso, novo.NumeroConcurso, n => n?.ToString(Cultura) ?? "—");
            Comparar("Data do sorteio", atual.DataSorteio, novo.DataSorteio, Dia);
            Comparar("Situação", atual.Situacao, novo.Situacao, s => s.ToString());
            Comparar("Prêmio", atual.Premio, novo.Premio, Reais);
            Comparar("Valor do jogo", atual.ValorPorJogo, novo.ValorPorJogo, Reais);
            Comparar("Apostas efetivadas", atual.ApostasEfetivadas, novo.ApostasEfetivadas, n => n.ToString(Cultura));
            Comparar("% do administrador", atual.PercentualAdministrador, novo.PercentualAdministrador, Percentual);
            Comparar("% da reserva", atual.PercentualReserva, novo.PercentualReserva, Percentual);
            Comparar("Resultado", Dezenas(atual.Resultado), Dezenas(LerDezenas(novo.Resultado)), d => d);

            return string.Join("; ", mudancas);
        }

        private static string DescreverConcurso(ConcursoEntidade c) =>
            $"{NomeLoteria(c.Loteria)}{(c.NumeroConcurso is int numero ? $" nº {numero}" : "")}, sorteio {Dia(c.DataSorteio)}, " +
            $"situação {c.Situacao}, prêmio {Reais(c.Premio)}, jogo {Reais(c.ValorPorJogo)}, " +
            $"administrador {Percentual(c.PercentualAdministrador)}, reserva {Percentual(c.PercentualReserva)}";

        public void Excluir(string id)
        {
            if (!IdEhValido(id))
            {
                return;
            }

            EmTransacao(() =>
            {
                var concurso = _db.Concursos.FirstOrDefault(c => c.Slug == id);

                if (concurso == null)
                {
                    return;
                }

                // Excluir apagaria das carteiras o prêmio já creditado (e talvez já usado em outro concurso).
                GarantirPremioNaoPago(concurso, "o concurso");

                var apostas = _db.Apostas.Where(a => a.ConcursoId == concurso.Id);
                var participantes = apostas.Count();
                var recebido = apostas.Sum(a => a.Valor);
                var saldoEmConta = apostas.Sum(a => a.SaldoEmConta);
                var pix = _db.PixRecebidos.Count(p => p.ConcursoId == concurso.Id);
                var comprovantes = _db.Comprovantes.Count(c => c.ConcursoId == concurso.Id);

                _db.Concursos.Where(c => c.Id == concurso.Id).ExecuteDelete();
                _db.Registrar(_origem, AcaoAdmin.ExcluirConcurso, concurso, valor: recebido,
                    detalhe: $"{Quantos(participantes, "participante")}, {Quantos(pix, "PIX", "PIX")}, recebido {Reais(recebido)} (PIX e avulso), " +
                        $"saldo em conta {Reais(saldoEmConta)}, {Quantos(comprovantes, "comprovante")}, situação {concurso.Situacao}");
                _db.SaveChanges();
            });
        }

        /// <summary>
        /// Depois de o prêmio ser lançado nas carteiras, o que define a parte de
        /// cada um não pode mudar: o pagamento ficaria diferente do rateio.
        /// </summary>
        /// <param name="oQue">O que seria alterado (para a mensagem).</param>
        private void GarantirPremioNaoPago(ConcursoEntidade concurso, string oQue)
        {
            if (_db.LancamentosCarteira.Any(l => l.ConcursoId == concurso.Id && l.Tipo == TipoLancamento.PremioConcurso))
            {
                throw new InvalidOperationException(
                    $"O prêmio de {concurso.Titulo} já foi lançado nas carteiras, então não dá para alterar {oQue}: " +
                    "o pagamento ficaria diferente da divisão do prêmio. Se precisar corrigir, use \"Desfazer pagamento\" " +
                    "(em Pagamento do prêmio), faça a correção e lance o prêmio de novo.");
            }
        }

        /// <summary>Tudo ou nada: veja <see cref="Transacoes.EmTransacao{T}"/>.</summary>
        private T EmTransacao<T>(Func<T> acao) => _db.EmTransacao(acao);

        private void EmTransacao(Action acao) => _db.EmTransacao(acao);

        private static bool ViolouUnicidade(DbUpdateException ex) =>
            ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

        // ------------------------------------------------------------------
        // Participantes e PIX
        // ------------------------------------------------------------------

        public IReadOnlyList<string> PixJaImportados(IReadOnlyList<PixParaImportar> pix)
        {
            ArgumentNullException.ThrowIfNull(pix);

            var resultado = new string[pix.Count];

            if (pix.Count == 0)
            {
                return resultado;
            }

            var dias = pix.Select(p => p.DataHora.Date).ToHashSet();
            var inicio = DateTime.SpecifyKind(dias.Min(), DateTimeKind.Unspecified);
            var fim = DateTime.SpecifyKind(dias.Max().AddDays(1), DateTimeKind.Unspecified);
            var doPeriodo = _db.PixRecebidos
                .AsNoTracking()
                .Where(p => p.DataHora >= inicio && p.DataHora < fim)
                .Select(p => new { p.Id, p.DataHora, p.Documento, p.Valor, p.Concurso.Titulo })
                .AsEnumerable()
                .Where(p => dias.Contains(p.DataHora.Date))
                .ToList();
            var usados = new HashSet<long>();

            var gravados = doPeriodo
                .GroupBy(p => PixParaImportar.ChavePix(p.DataHora, p.Documento))
                .ToDictionary(g => g.Key, g => g.ToList());

            // No extrato, o nº do documento é dia/hora/minuto: dois PIX no mesmo
            // segundo têm a mesma chave. Cada PIX gravado reconhece um só do
            // extrato: primeiro o de mesmo valor, depois (valor corrigido na
            // revisão) o próximo da mesma chave.
            foreach (var grupo in pix.Select((p, i) => (Pix: p, Indice: i)).GroupBy(x => x.Pix.Chave))
            {
                if (!gravados.TryGetValue(grupo.Key, out var livres))
                {
                    continue;
                }

                var semValorIgual = new List<int>();

                foreach (var (item, indice) in grupo)
                {
                    var igual = livres.FindIndex(g => g.Valor == item.Valor);

                    if (igual >= 0)
                    {
                        resultado[indice] = livres[igual].Titulo;
                        usados.Add(livres[igual].Id);
                        livres.RemoveAt(igual);
                    }
                    else
                    {
                        semValorIgual.Add(indice);
                    }
                }

                foreach (var indice in semValorIgual.Take(livres.Count))
                {
                    resultado[indice] = livres[0].Titulo;
                    usados.Add(livres[0].Id);
                    livres.RemoveAt(0);
                }
            }

            // OFX e CSV às vezes trazem só o dia (meia-noite), e o PDF traz a hora:
            // quando um dos lados não tem hora, vale o mesmo dia, documento e valor.
            for (var i = 0; i < pix.Count; i++)
            {
                if (resultado[i] != null)
                {
                    continue;
                }

                var item = pix[i];
                var documento = (item.Documento ?? string.Empty).Trim();
                var semHora = item.DataHora.TimeOfDay == TimeSpan.Zero;
                var mesmo = doPeriodo.FirstOrDefault(g =>
                    !usados.Contains(g.Id)
                    && (semHora || g.DataHora.TimeOfDay == TimeSpan.Zero)
                    && g.DataHora.Date == item.DataHora.Date
                    && g.Valor == item.Valor
                    && documento.Length > 0
                    && string.Equals((g.Documento ?? string.Empty).Trim(), documento, StringComparison.Ordinal));

                if (mesmo != null)
                {
                    resultado[i] = mesmo.Titulo;
                    usados.Add(mesmo.Id);
                }
            }

            return resultado;
        }

        public IReadOnlyDictionary<string, string> ReconhecerParticipantes(IEnumerable<string> nomes)
        {
            var pedidos = (nomes ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
            var resultado = new Dictionary<string, string>();

            if (pedidos.Count == 0)
            {
                return resultado;
            }

            var participantes = _db.Participantes.AsNoTracking().Select(p => new { p.Id, p.Nome, p.NomeNormalizado }).ToList();
            var porNormalizado = participantes.ToDictionary(p => p.NomeNormalizado, p => p.Nome);
            var porId = participantes.ToDictionary(p => p.Id, p => p.Nome);

            // Quem recebeu, por último, os PIX com cada nome do extrato (a correção feita na revisão vale de novo).
            var anteriores = _db.PixRecebidos
                .AsNoTracking()
                .GroupBy(p => new { p.NomeExtrato, p.ParticipanteId })
                .Select(g => new { g.Key.NomeExtrato, g.Key.ParticipanteId, Ultimo = g.Max(p => p.ImportadoEm) })
                .AsEnumerable()
                .GroupBy(p => NormalizarNome(p.NomeExtrato))
                .ToDictionary(g => g.Key, g => porId[g.OrderByDescending(p => p.Ultimo).First().ParticipanteId]);

            foreach (var nome in pedidos)
            {
                var normalizado = NormalizarNome(nome);

                // Nome no limite do extrato pode ter sido cortado ("Ana Exemplo da Sil"); nome curto é o nome todo.
                var comecaCom = normalizado.Length >= TamanhoNomeCortadoNoExtrato
                    ? participantes.Where(p => p.NomeNormalizado.StartsWith(normalizado, StringComparison.Ordinal)).Take(2).ToList()
                    : new();

                resultado[nome] = anteriores.TryGetValue(normalizado, out var anterior) ? anterior
                    : porNormalizado.TryGetValue(normalizado, out var mesmoNome) ? mesmoNome
                    : comecaCom.Count == 1 ? comecaCom[0].Nome
                    : null;
            }

            return resultado;
        }

        public IReadOnlySet<string> NomesCadastrados(IEnumerable<string> nomes) => Normalizados(nomes, administradores: false);

        public IReadOnlySet<string> NomesDeAdministradores(IEnumerable<string> nomes) => Normalizados(nomes, administradores: true);

        /// <summary>Dos nomes informados, os cadastrados (só os do administrador, com <paramref name="administradores"/>), normalizados.</summary>
        private IReadOnlySet<string> Normalizados(IEnumerable<string> nomes, bool administradores)
        {
            var normalizados = (nomes ?? Enumerable.Empty<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(NormalizarNome)
                .Distinct()
                .ToList();

            return _db.Participantes
                .Where(p => normalizados.Contains(p.NomeNormalizado) && (!administradores || p.Administrador))
                .Select(p => p.NomeNormalizado)
                .AsEnumerable()
                .ToHashSet();
        }

        public ResultadoImportacaoPix ImportarPix(string id, IReadOnlyList<PixParaImportar> pix)
        {
            ArgumentNullException.ThrowIfNull(pix);

            try
            {
                return EmTransacao(() => ImportarPixNaTransacao(id, pix));
            }
            catch (DbUpdateException ex) when (ViolouUnicidade(ex))
            {
                throw new InvalidOperationException(
                    "Algum destes PIX foi importado ao mesmo tempo por outro envio. Nada foi importado agora: leia o extrato de novo.");
            }
        }

        private ResultadoImportacaoPix ImportarPixNaTransacao(string id, IReadOnlyList<PixParaImportar> pix)
        {
            var concurso = ObterEntidade(id);
            GarantirPremioNaoPago(concurso, "os PIX");

            // A mesma linha do extrato enviada duas vezes conta uma vez só.
            var validos = pix
                .Where(p => p.Valor > 0 && !string.IsNullOrWhiteSpace(p.Participante) && !string.IsNullOrWhiteSpace(p.Documento))
                .GroupBy(p => (p.Chave, p.Valor))
                .Select(g => g.First())
                .ToList();
            var jaImportados = PixJaImportados(validos);
            var novos = validos.Where((_, i) => jaImportados[i] == null).ToList();
            var agora = DateTime.UtcNow;

            var participantes = ObterOuCriarParticipantes(novos.Select(p => p.Participante), agora);

            foreach (var item in novos)
            {
                _db.PixRecebidos.Add(new PixRecebidoEntidade
                {
                    ConcursoId = concurso.Id,
                    Participante = participantes[NormalizarNome(item.Participante)],
                    DataHora = DateTime.SpecifyKind(item.DataHora, DateTimeKind.Unspecified),
                    Documento = Limitar(item.Documento.Trim(), 20),
                    Historico = Limitar(string.IsNullOrWhiteSpace(item.Historico) ? "PIX" : item.Historico.Trim(), 60),
                    NomeExtrato = Limitar(string.IsNullOrWhiteSpace(item.NomeExtrato) ? item.Participante.Trim() : item.NomeExtrato.Trim(), 120),
                    Valor = item.Valor,
                    ImportadoEm = agora
                });
            }

            if (novos.Count > 0)
            {
                var nomes = novos.Select(p => participantes[NormalizarNome(p.Participante)].Nome).ToList();
                var ignorados = pix.Count - novos.Count;

                _db.Registrar(_origem, AcaoAdmin.ImportarPix, concurso,
                    participante: nomes.Distinct().Count() == 1 ? nomes[0] : null,
                    valor: novos.Sum(p => p.Valor),
                    detalhe: $"{Quantos(novos.Count, "PIX", "PIX")}: {Valores(novos.Select((p, i) => (nomes[i], p.Valor)))}" +
                        (ignorados == 0 ? "" : ignorados == 1 ? ". 1 ignorado (já importado ou repetido)" : $". {ignorados} ignorados (já importados ou repetidos)"));
            }

            _db.SaveChanges();
            RecalcularApostas(concurso.Id, participantes.Values.Select(p => p.Id));

            return new ResultadoImportacaoPix(novos.Count, pix.Count - novos.Count, novos.Sum(p => p.Valor));
        }

        public void ExcluirPix(string id, long pixId) => EmTransacao(() =>
        {
            var pix = IdEhValido(id)
                ? _db.PixRecebidos.Include(p => p.Concurso).Include(p => p.Participante).FirstOrDefault(p => p.Id == pixId && p.Concurso.Slug == id)
                : null;

            if (pix == null)
            {
                return;
            }

            GarantirPremioNaoPago(pix.Concurso, "os PIX");
            _db.PixRecebidos.Remove(pix);
            _db.Registrar(_origem, AcaoAdmin.ExcluirPix, pix.Concurso, pix.Participante.Nome, pix.Valor,
                $"PIX de {DiaHora(pix.DataHora)}, doc. {pix.Documento}, nome no extrato: {pix.NomeExtrato}");
            _db.SaveChanges();
            RecalcularApostas(pix.ConcursoId, new[] { pix.ParticipanteId });
        });

        public void SalvarParticipante(string id, string nome, decimal valorAvulso)
        {
            if (string.IsNullOrWhiteSpace(nome))
            {
                throw new ArgumentException("Informe o nome do participante.", nameof(nome));
            }

            EmTransacao(() =>
            {
                var concurso = ObterEntidade(id);
                GarantirPremioNaoPago(concurso, "os participantes");

                var participante = ObterOuCriarParticipantes(new[] { nome }, DateTime.UtcNow).Values.Single();
                _db.SaveChanges();

                var aposta = _db.Apostas.FirstOrDefault(a => a.ConcursoId == concurso.Id && a.ParticipanteId == participante.Id);
                var avulsoAntes = aposta?.ValorAvulso;

                if (aposta == null)
                {
                    aposta = new ApostaEntidade { ConcursoId = concurso.Id, ParticipanteId = participante.Id };
                    _db.Apostas.Add(aposta);
                }

                aposta.ValorAvulso = Math.Max(0, valorAvulso);
                aposta.Valor = aposta.ValorAvulso + _db.PixRecebidos
                    .Where(p => p.ConcursoId == concurso.Id && p.ParticipanteId == participante.Id)
                    .Sum(p => p.Valor);

                var saiu = aposta.Valor <= 0 && aposta.SaldoEmConta <= 0;

                if (saiu)
                {
                    _db.Apostas.Remove(aposta);
                }

                // Sem aposta antes e sem valor agora, nada mudou no concurso.
                if (avulsoAntes != aposta.ValorAvulso && !(avulsoAntes == null && saiu))
                {
                    _db.Registrar(_origem, AcaoAdmin.SalvarParticipante, concurso, participante.Nome, aposta.ValorAvulso,
                        avulsoAntes == null
                            ? $"Entrou no concurso com {Reais(aposta.ValorAvulso)} de valor avulso"
                            : $"Valor avulso: {Reais(avulsoAntes.Value)} → {Reais(aposta.ValorAvulso)}" + (saiu ? " (saiu do concurso)" : ""));
                }

                _db.SaveChanges();
                AtualizarCarteiras(concurso.Id, new[] { participante.Id });
            });
        }

        public void DefinirSaldosEmConta(string id, IReadOnlyDictionary<int, decimal> saldos)
        {
            ArgumentNullException.ThrowIfNull(saldos);

            EmTransacao(() =>
            {
                var concurso = ObterEntidade(id);
                GarantirPremioNaoPago(concurso, "os saldos em conta");

                var valores = saldos.Where(s => s.Value > 0).ToDictionary(s => s.Key, s => s.Value);
                var ids = valores.Keys.ToList();

                if (_db.Participantes.Count(p => ids.Contains(p.Id)) != ids.Count)
                {
                    throw new InvalidOperationException("Participante não encontrado.");
                }

                var apostas = _db.Apostas.Where(a => a.ConcursoId == concurso.Id).ToList();
                var antes = apostas.ToDictionary(a => a.ParticipanteId, a => a.SaldoEmConta);

                foreach (var aposta in apostas)
                {
                    aposta.SaldoEmConta = valores.GetValueOrDefault(aposta.ParticipanteId);

                    if (aposta.Valor <= 0 && aposta.SaldoEmConta <= 0)
                    {
                        _db.Apostas.Remove(aposta);
                    }
                }

                foreach (var (participanteId, valor) in valores.Where(v => apostas.All(a => a.ParticipanteId != v.Key)))
                {
                    _db.Apostas.Add(new ApostaEntidade { ConcursoId = concurso.Id, ParticipanteId = participanteId, SaldoEmConta = valor });
                }

                RegistrarSaldosEmConta(concurso, antes, valores);
                _db.SaveChanges();
                AtualizarCarteiras(concurso.Id, apostas.Select(a => a.ParticipanteId).Concat(ids));
            });
        }

        /// <summary>Saldo em conta de cada um que mudou: "Nome: R$ 0,00 → R$ 2,00".</summary>
        private void RegistrarSaldosEmConta(ConcursoEntidade concurso, IReadOnlyDictionary<int, decimal> antes, IReadOnlyDictionary<int, decimal> depois)
        {
            var mudaram = antes.Keys.Union(depois.Keys)
                .Where(id => antes.GetValueOrDefault(id) != depois.GetValueOrDefault(id))
                .ToList();

            if (mudaram.Count == 0)
            {
                return;
            }

            var nomes = _db.Participantes
                .Where(p => mudaram.Contains(p.Id))
                .Select(p => new { p.Id, p.Nome })
                .ToDictionary(p => p.Id, p => p.Nome);
            var detalhe = string.Join("; ", mudaram
                .OrderBy(id => nomes[id], StringComparer.Create(Cultura, true))
                .Select(id => $"{nomes[id]}: {Reais(antes.GetValueOrDefault(id))} → {Reais(depois.GetValueOrDefault(id))}"));

            _db.Registrar(_origem, AcaoAdmin.DefinirSaldosEmConta, concurso,
                participante: mudaram.Count == 1 ? nomes[mudaram[0]] : null,
                valor: depois.Values.Sum(),
                detalhe: detalhe);
        }

        public void RemoverParticipante(string id, string nome) => EmTransacao(() =>
        {
            var normalizado = NormalizarNome(nome);
            var concurso = ObterEntidade(id);
            var participante = _db.Participantes.Where(p => p.NomeNormalizado == normalizado).Select(p => new { p.Id, p.Nome }).FirstOrDefault();

            if (participante == null)
            {
                return;
            }

            GarantirPremioNaoPago(concurso, "os participantes");

            var aposta = _db.Apostas.AsNoTracking().FirstOrDefault(a => a.ConcursoId == concurso.Id && a.ParticipanteId == participante.Id);
            var pix = _db.PixRecebidos.Where(p => p.ConcursoId == concurso.Id && p.ParticipanteId == participante.Id).Select(p => p.Valor).ToList();

            // As entradas dos PIX saem junto (chave estrangeira em cascata).
            _db.PixRecebidos.Where(p => p.ConcursoId == concurso.Id && p.ParticipanteId == participante.Id).ExecuteDelete();
            _db.Apostas.Where(a => a.ConcursoId == concurso.Id && a.ParticipanteId == participante.Id).ExecuteDelete();

            if (aposta != null || pix.Count > 0)
            {
                _db.Registrar(_origem, AcaoAdmin.RemoverParticipante, concurso, participante.Nome,
                    (aposta?.Valor ?? 0) + (aposta?.SaldoEmConta ?? 0),
                    $"Tinha {Quantos(pix.Count, "PIX", "PIX")} ({Reais(pix.Sum())}), avulso de {Reais(aposta?.ValorAvulso ?? 0)} " +
                    $"e saldo em conta de {Reais(aposta?.SaldoEmConta ?? 0)}");
            }

            AtualizarCarteiras(concurso.Id, new[] { participante.Id });
        });

        private static string Limitar(string texto, int tamanho) => texto.Length <= tamanho ? texto : texto[..tamanho];

        /// <summary>
        /// Só o nome do arquivo enviado, sem a pasta. Alguns navegadores mandam o
        /// caminho completo do Windows ("C:\pasta\recibo.pdf"), e no Linux (produção)
        /// Path.GetFileName não reconhece a barra invertida como separador.
        /// </summary>
        internal static string NomeDoArquivo(string caminho)
        {
            var nome = (caminho ?? string.Empty).Replace('\\', '/');
            nome = nome[(nome.LastIndexOf('/') + 1)..].Trim();
            return nome.Length == 0 ? "comprovante.pdf" : Limitar(nome, 255);
        }

        /// <summary>Acerta na carteira as entradas (PIX e avulso) e a saída (aposta) do concurso.</summary>
        private void AtualizarCarteiras(int concursoId, IEnumerable<int> participantesIds)
        {
            CarteiraRepository.Sincronizar(_db, concursoId, participantesIds);
            _db.SaveChanges();
        }

        /// <summary>
        /// Total de cada aposta = soma dos PIX + valor avulso; sem valor, a aposta sai.
        /// Também lança os PIX como entradas na carteira e a aposta como saída.
        /// </summary>
        private void RecalcularApostas(int concursoId, IEnumerable<int> participantesIds)
        {
            var ids = participantesIds.Distinct().ToList();

            foreach (var participanteId in ids)
            {
                var somaPix = _db.PixRecebidos.Where(p => p.ConcursoId == concursoId && p.ParticipanteId == participanteId).Sum(p => p.Valor);
                var aposta = _db.Apostas.FirstOrDefault(a => a.ConcursoId == concursoId && a.ParticipanteId == participanteId);

                if (aposta == null)
                {
                    if (somaPix > 0)
                    {
                        _db.Apostas.Add(new ApostaEntidade { ConcursoId = concursoId, ParticipanteId = participanteId, Valor = somaPix });
                    }

                    continue;
                }

                aposta.Valor = somaPix + aposta.ValorAvulso;

                if (aposta.Valor <= 0 && aposta.SaldoEmConta <= 0)
                {
                    _db.Apostas.Remove(aposta);
                }
            }

            _db.SaveChanges();
            AtualizarCarteiras(concursoId, ids);
        }

        /// <summary>
        /// Associa cada nome a um participante existente (mesmo nome sem
        /// acentos/maiúsculas) ou a um novo. A grafia mais recente passa a ser a exibida.
        /// </summary>
        private Dictionary<string, ParticipanteEntidade> ObterOuCriarParticipantes(IEnumerable<string> nomes, DateTime agora)
        {
            var porNormalizado = nomes
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .GroupBy(NormalizarNome)
                .ToDictionary(g => g.Key, g => Regex.Replace(g.Last().Trim(), @"\s+", " "));

            var chaves = porNormalizado.Keys.ToList();
            var existentes = _db.Participantes.Where(p => chaves.Contains(p.NomeNormalizado)).ToDictionary(p => p.NomeNormalizado);

            foreach (var (normalizado, nome) in porNormalizado)
            {
                if (!existentes.TryGetValue(normalizado, out var participante))
                {
                    participante = new ParticipanteEntidade { NomeNormalizado = normalizado, CriadoEm = agora };
                    _db.Participantes.Add(participante);
                    existentes[normalizado] = participante;
                }

                participante.Nome = nome;
            }

            return existentes;
        }

        private ConcursoEntidade ObterEntidade(string id) =>
            (IdEhValido(id) ? _db.Concursos.FirstOrDefault(c => c.Slug == id) : null)
            ?? throw new InvalidOperationException("Concurso não encontrado.");

        // ------------------------------------------------------------------
        // Comprovantes
        // ------------------------------------------------------------------

        public Comprovante AdicionarComprovante(string id, string nomeOriginal, Stream conteudo,
            string numeroCompra = null, IReadOnlyList<string> jogos = null)
        {
            ArgumentNullException.ThrowIfNull(conteudo);

            var concurso = ObterEntidade(id);
            var ordem = _db.Jogos.Where(j => j.ConcursoId == concurso.Id).Max(j => (int?)j.Ordem) ?? 0;
            var numero = string.IsNullOrWhiteSpace(numeroCompra) ? null : numeroCompra.Trim();

            using var memoria = new MemoryStream();
            conteudo.CopyTo(memoria);
            var dados = memoria.ToArray();

            // A mesma compra enviada de novo faria os jogos contarem em dobro na conferência.
            if (numero != null && _db.Comprovantes.Any(c => c.ConcursoId == concurso.Id && c.NumeroCompra == numero))
            {
                throw new InvalidOperationException($"A compra nº {numero} já foi enviada neste concurso.");
            }

            // Sem o nº da compra, compara o arquivo com os já enviados de mesmo tamanho.
            if (numero == null && _db.Comprovantes
                    .Where(c => c.ConcursoId == concurso.Id && c.Tamanho == dados.LongLength)
                    .Select(c => c.Conteudo.Dados)
                    .AsEnumerable()
                    .Any(d => d.AsSpan().SequenceEqual(dados)))
            {
                throw new InvalidOperationException("Este PDF já foi enviado neste concurso.");
            }

            var entidade = new ComprovanteEntidade
            {
                Id = Guid.NewGuid(),
                ConcursoId = concurso.Id,
                NomeOriginal = NomeDoArquivo(nomeOriginal),
                Tamanho = dados.LongLength,
                EnviadoEm = DateTime.UtcNow,
                NumeroCompra = numero == null ? null : Limitar(numero, 30),
                Conteudo = new ComprovanteConteudoEntidade { Dados = dados },
                Jogos = (jogos ?? Array.Empty<string>())
                    .Select(jogo => new JogoEntidade { ConcursoId = concurso.Id, Ordem = ++ordem, Dezenas = LerDezenas(jogo) })
                    .ToList()
            };

            _db.Comprovantes.Add(entidade);
            _db.Registrar(_origem, AcaoAdmin.EnviarComprovante, concurso,
                detalhe: DescreverComprovante(entidade.NomeOriginal, entidade.NumeroCompra, entidade.Jogos.Count));
            _db.SaveChanges();

            var comprovante = ParaDominio(entidade, entidade.Jogos.Count);
            comprovante.JogosDaFilaPagos = ConciliarFila(concurso.Id);
            return comprovante;
        }

        public Stream AbrirComprovante(string id, string arquivo)
        {
            var comprovanteId = LerArquivo(arquivo);

            if (!IdEhValido(id) || comprovanteId == null)
            {
                return null;
            }

            var dados = _db.Comprovantes
                .Where(c => c.Id == comprovanteId && c.Concurso.Slug == id)
                .Select(c => c.Conteudo.Dados)
                .FirstOrDefault();

            return dados == null ? null : new MemoryStream(dados, writable: false);
        }

        public void ExcluirComprovante(string id, string arquivo)
        {
            var comprovanteId = LerArquivo(arquivo);

            if (!IdEhValido(id) || comprovanteId == null)
            {
                return;
            }

            EmTransacao(() =>
            {
                var comprovante = _db.Comprovantes
                    .Where(c => c.Id == comprovanteId && c.Concurso.Slug == id)
                    .Select(c => new { c.NomeOriginal, c.NumeroCompra, Jogos = c.Jogos.Count })
                    .FirstOrDefault();

                if (comprovante == null)
                {
                    return;
                }

                var concurso = ObterEntidade(id);

                // A chave estrangeira remove em cascata o conteúdo e os jogos lidos do PDF;
                // os jogos da fila pagos por ele voltam a "não pago". Outro comprovante
                // com o mesmo jogo continua pagando o jogo da fila.
                _db.Comprovantes.Where(c => c.Id == comprovanteId).ExecuteDelete();
                ConciliarFila(concurso.Id);

                _db.Registrar(_origem, AcaoAdmin.ExcluirComprovante, concurso,
                    detalhe: DescreverComprovante(comprovante.NomeOriginal, comprovante.NumeroCompra, comprovante.Jogos));
                _db.SaveChanges();
            });
        }

        private static string DescreverComprovante(string arquivo, string numeroCompra, int jogos) =>
            $"{arquivo}{(numeroCompra == null ? "" : $", compra nº {numeroCompra}")}, {Quantos(jogos, "jogo")}";

        public int RemoverJogosSemComprovante(string id) =>
            IdEhValido(id)
                ? _db.Jogos.Where(j => j.ComprovanteId == null && j.Concurso.Slug == id).ExecuteDelete()
                : 0;

        // ------------------------------------------------------------------
        // Fila de jogos para pagamento
        // ------------------------------------------------------------------

        public IReadOnlyList<ConcursoEmAberto> ListarEmAberto(TipoConcurso loteria) =>
            _db.Concursos
                .AsNoTracking()
                .Where(c => c.Loteria == loteria && c.Situacao != SituacaoConcurso.Encerrado)
                .OrderByDescending(c => c.DataSorteio.HasValue)
                .ThenByDescending(c => c.DataSorteio)
                .ThenByDescending(c => c.CriadoEm)
                .Select(c => new ConcursoEmAberto(c.Slug, c.Titulo, c.DataSorteio, c.Situacao))
                .ToList();

        public ResultadoFila AdicionarNaFila(string id, IReadOnlyList<string> jogos)
        {
            ArgumentNullException.ThrowIfNull(jogos);

            // O índice único (concurso, dezenas) barra jogo repetido mesmo com dois
            // envios ao mesmo tempo; quem perder a corrida relê a fila e tenta de novo.
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return AdicionarNaFilaUmaVez(id, jogos);
                }
                catch (DbUpdateException ex) when (tentativa < 3 && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    _db.ChangeTracker.Clear();
                }
            }
        }

        private ResultadoFila AdicionarNaFilaUmaVez(string id, IReadOnlyList<string> jogos)
        {
            var concurso = ObterEntidade(id);
            var naFila = _db.JogosFila
                .Where(f => f.ConcursoId == concurso.Id)
                .Select(f => f.Dezenas)
                .AsEnumerable()
                .Select(ChaveJogo)
                .ToHashSet();
            var ordem = _db.JogosFila.Where(f => f.ConcursoId == concurso.Id).Max(f => (int?)f.Ordem) ?? 0;
            var agora = DateTime.UtcNow;
            var adicionados = 0;

            foreach (var jogo in jogos)
            {
                var dezenas = LerDezenas(jogo)?.OrderBy(d => d).ToArray();

                if (dezenas == null || dezenas.Length == 0 || !naFila.Add(ChaveJogo(dezenas)))
                {
                    continue;
                }

                _db.JogosFila.Add(new JogoFilaEntidade { ConcursoId = concurso.Id, Ordem = ++ordem, Dezenas = dezenas, CriadoEm = agora });
                adicionados++;
            }

            _db.SaveChanges();
            var pagos = ConciliarFila(concurso.Id);

            return new ResultadoFila(adicionados, jogos.Count - adicionados, pagos);
        }

        public bool RemoverDaFila(string id, long jogoFilaId) =>
            IdEhValido(id)
            && _db.JogosFila.Where(f => f.Id == jogoFilaId && f.JogoId == null && f.Concurso.Slug == id).ExecuteDelete() > 0;

        public int RemoverNaoPagosDaFila(string id) =>
            IdEhValido(id)
                ? _db.JogosFila.Where(f => f.JogoId == null && f.Concurso.Slug == id).ExecuteDelete()
                : 0;

        /// <summary>
        /// Liga cada jogo da fila ainda não pago a um jogo lido de comprovante
        /// com as mesmas dezenas (cada jogo do comprovante paga um só da fila).
        /// Jogos digitados sem comprovante não contam. Devolve quantos ficaram pagos.
        /// </summary>
        private int ConciliarFila(int concursoId)
        {
            var pendentes = _db.JogosFila
                .Where(f => f.ConcursoId == concursoId && f.JogoId == null)
                .OrderBy(f => f.Ordem)
                .ToList();

            if (pendentes.Count == 0)
            {
                return 0;
            }

            var usados = _db.JogosFila.Where(f => f.ConcursoId == concursoId && f.JogoId != null).Select(f => f.JogoId.Value).ToList();
            var livres = _db.Jogos
                .Where(j => j.ConcursoId == concursoId && j.ComprovanteId != null && !usados.Contains(j.Id))
                .OrderBy(j => j.Ordem)
                .Select(j => new { j.Id, j.Dezenas })
                .AsEnumerable()
                .GroupBy(j => ChaveJogo(j.Dezenas))
                .ToDictionary(g => g.Key, g => new Queue<long>(g.Select(j => j.Id)));
            var pagos = 0;

            foreach (var item in pendentes)
            {
                if (livres.TryGetValue(ChaveJogo(item.Dezenas), out var jogos) && jogos.Count > 0)
                {
                    item.JogoId = jogos.Dequeue();
                    pagos++;
                }
            }

            if (pagos > 0)
            {
                _db.SaveChanges();
            }

            return pagos;
        }

        /// <summary>Dezenas em ordem crescente: o mesmo jogo, em qualquer ordem, tem a mesma chave.</summary>
        private static string ChaveJogo(IEnumerable<int> dezenas) => string.Join(",", dezenas.OrderBy(d => d));

        // ------------------------------------------------------------------
        // Prêmios por faixa
        // ------------------------------------------------------------------

        public void DefinirPremiosFaixa(string id, IReadOnlyDictionary<int, decimal> valores)
        {
            ArgumentNullException.ThrowIfNull(valores);

            var concurso = ObterEntidade(id);
            GarantirPremioNaoPago(concurso, "os valores dos prêmios por faixa");
            var existentes = _db.PremiosFaixa.Where(p => p.ConcursoId == concurso.Id).ToList();

            string Valor(decimal? valor) => valor is decimal v ? Reais(v) : "sem valor";
            var mudancas = existentes.Select(p => p.Acertos).Union(valores.Keys)
                .OrderByDescending(acertos => acertos)
                .Select(acertos => (Acertos: acertos,
                    Antes: existentes.FirstOrDefault(p => p.Acertos == acertos)?.Valor,
                    Depois: valores.TryGetValue(acertos, out var valor) ? valor : (decimal?)null))
                .Where(m => m.Antes != m.Depois)
                .Select(m => $"{m.Acertos} acertos: {Valor(m.Antes)} → {Valor(m.Depois)}")
                .ToList();

            // Um único SaveChanges grava tudo em uma transação e é compatível
            // com a estratégia de repetição do Npgsql (EnableRetryOnFailure).
            _db.PremiosFaixa.RemoveRange(existentes.Where(p => !valores.ContainsKey(p.Acertos)));

            foreach (var (acertos, valor) in valores)
            {
                var premio = existentes.FirstOrDefault(p => p.Acertos == acertos);

                if (premio == null)
                {
                    _db.PremiosFaixa.Add(new PremioFaixaEntidade { ConcursoId = concurso.Id, Acertos = acertos, Valor = valor });
                }
                else
                {
                    premio.Valor = valor;
                }
            }

            concurso.AtualizadoEm = DateTime.UtcNow;

            if (mudancas.Count > 0)
            {
                _db.Registrar(_origem, AcaoAdmin.DefinirPremiosFaixa, concurso, detalhe: string.Join("; ", mudancas));
            }

            _db.SaveChanges();
        }

        // ------------------------------------------------------------------

        private IQueryable<ConcursoEntidade> Consulta() =>
            _db.Concursos
                .AsNoTracking()
                .Include(c => c.Apostas).ThenInclude(a => a.Participante)
                .Include(c => c.Pix).ThenInclude(p => p.Participante)
                .Include(c => c.Jogos)
                .Include(c => c.Fila).ThenInclude(f => f.Jogo).ThenInclude(j => j.Comprovante)
                .Include(c => c.Comprovantes)
                .Include(c => c.PremiosFaixa)
                .AsSplitQuery();

        private static Concurso ParaDominio(ConcursoEntidade e) => new()
        {
            Id = e.Slug,
            Titulo = e.Titulo,
            Loteria = e.Loteria,
            NumeroConcurso = e.NumeroConcurso,
            DataSorteio = e.DataSorteio,
            Situacao = e.Situacao,
            Premio = e.Premio,
            ValorPorJogo = e.ValorPorJogo,
            ApostasEfetivadas = e.ApostasEfetivadas,
            PercentualAdministrador = e.PercentualAdministrador,
            PercentualReserva = e.PercentualReserva,
            Resultado = e.Resultado == null || e.Resultado.Length == 0 ? null : string.Join(",", e.Resultado),
            CriadoEm = e.CriadoEm,
            AtualizadoEm = e.AtualizadoEm,
            LancaNaCarteira = e.LancaNaCarteira,
            Participantes = e.Apostas
                .Select(a => new ParticipanteConcurso
                {
                    Nome = a.Participante?.Nome,
                    Apostado = a.Valor,
                    ValorAvulso = a.ValorAvulso,
                    ValorPix = a.Valor - a.ValorAvulso,
                    SaldoEmConta = a.SaldoEmConta,
                    Administrador = a.Participante?.Administrador ?? false
                })
                .ToList(),
            Pix = e.Pix
                .OrderByDescending(p => p.DataHora)
                .Select(p => new PixRecebido
                {
                    Id = p.Id,
                    DataHora = p.DataHora,
                    Documento = p.Documento,
                    Historico = p.Historico,
                    NomeExtrato = p.NomeExtrato,
                    Participante = p.Participante?.Nome,
                    Valor = p.Valor
                })
                .ToList(),
            Jogos = e.Jogos.OrderBy(j => j.Ordem).Select(j => string.Join(",", j.Dezenas)).ToList(),
            JogosSemComprovante = e.Jogos.Count(j => j.ComprovanteId == null),
            Fila = e.Fila
                .OrderBy(f => f.Ordem)
                .Select(f => new JogoFila
                {
                    Id = f.Id,
                    Dezenas = string.Join(",", f.Dezenas),
                    Pago = f.JogoId != null,
                    Comprovante = f.Jogo?.Comprovante?.NomeOriginal
                })
                .ToList(),
            Comprovantes = e.Comprovantes
                .OrderBy(c => c.EnviadoEm)
                .Select(c => ParaDominio(c, e.Jogos.Count(j => j.ComprovanteId == c.Id)))
                .ToList(),
            PremiosFaixa = e.PremiosFaixa.ToDictionary(p => p.Acertos, p => p.Valor)
        };

        private static Comprovante ParaDominio(ComprovanteEntidade c, int quantidadeJogos = 0) => new()
        {
            Arquivo = c.Id.ToString("N") + ".pdf",
            NomeOriginal = c.NomeOriginal,
            Tamanho = c.Tamanho,
            EnviadoEm = c.EnviadoEm,
            NumeroCompra = c.NumeroCompra,
            QuantidadeJogos = quantidadeJogos
        };

        private static Guid? LerArquivo(string arquivo)
        {
            var m = arquivo == null ? null : ArquivoValido.Match(arquivo);
            return m is { Success: true } && Guid.TryParseExact(m.Groups[1].Value, "N", out var id) ? id : null;
        }

        private static int[] LerDezenas(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return null;
            }

            return texto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(int.Parse)
                        .ToArray();
        }

        /// <summary>Minúsculas, sem acentos e com espaços simples: "  José  Silva" → "jose silva".</summary>
        public static string NormalizarNome(string nome)
        {
            var decomposto = (nome ?? string.Empty).Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var semAcento = new string(decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
            return Regex.Replace(semAcento, @"\s+", " ");
        }
    }
}
