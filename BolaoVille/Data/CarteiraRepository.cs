using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static BolaoVille.Data.RegistroDeAlteracoes;

namespace BolaoVille.Data
{
    /// <summary>Resultado da importação dos PIX do extrato.</summary>
    public record ResultadoImportacaoPix(int Importados, int JaImportados, decimal ValorImportado);

    /// <summary>
    /// Carteira dos participantes: PIX do extrato (entradas), saldos, extrato e
    /// lançamentos manuais. O dinheiro chega aos concursos pela vinculação de
    /// participantes (<see cref="IConcursoRepository.VincularParticipantes"/>).
    /// </summary>
    public interface ICarteiraRepository
    {
        // PIX do extrato -------------------------------------------------------

        /// <summary>
        /// Para cada PIX informado (na mesma ordem), onde ele já foi importado
        /// ("na carteira de Ana", ou "em Mega da Virada" nos PIX antigos, dos
        /// concursos), ou <c>null</c> se ainda não foi. O lançamento do extrato é
        /// reconhecido pela data, hora e documento, mesmo que o valor tenha sido
        /// corrigido na revisão.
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
        /// Importa os PIX na carteira, ignorando os já importados: cria o
        /// participante que ainda não existe e lança cada PIX como entrada na
        /// carteira dele, tudo numa transação.
        /// </summary>
        /// <exception cref="InvalidOperationException">Outro envio importou algum destes PIX ao mesmo tempo (nada foi importado).</exception>
        ResultadoImportacaoPix ImportarPix(IReadOnlyList<PixParaImportar> pix);

        /// <summary>
        /// Exclui um PIX importado na carteira, com a entrada dele. Devolve
        /// <c>false</c> quando o PIX não existe ou é de um concurso anterior à carteira.
        /// </summary>
        /// <exception cref="InvalidOperationException">PIX já usado: a carteira ficaria negativa.</exception>
        bool ExcluirPix(int participanteId, long pixId);

        // Saldos e extrato -----------------------------------------------------

        /// <summary>Saldo de cada participante que tem lançamentos, por nome.</summary>
        IReadOnlyList<SaldoCarteira> ListarSaldos();

        /// <summary>Extrato completo; <c>null</c> quando o participante não existe.</summary>
        ExtratoCarteira ObterExtrato(int participanteId);

        /// <summary>
        /// Lança um crédito (valor positivo) ou débito (valor negativo) manual.
        /// </summary>
        /// <exception cref="InvalidOperationException">Participante inexistente ou valor zero.</exception>
        void LancarManual(int participanteId, DateTime data, string descricao, decimal valor);

        /// <summary>Exclui um lançamento manual; os automáticos seguem os concursos.</summary>
        /// <exception cref="InvalidOperationException">Crédito já usado: a carteira ficaria negativa.</exception>
        bool ExcluirManual(int participanteId, long lancamentoId);

        /// <summary>Saldo atual da carteira (zero sem lançamentos).</summary>
        decimal ObterSaldo(int participanteId);

        /// <summary>
        /// Participantes com saldo maior que zero na carteira, por nome, com o
        /// que cada um já tem no concurso (tela "Vincular participantes").
        /// </summary>
        IReadOnlyList<ParticipanteParaVincular> ListarParaVincular(string concursoId);

        /// <summary>Pagamento do prêmio do concurso já lançado; <c>null</c> se ainda não foi.</summary>
        PagamentoPremio ObterPagamentoPremio(string concursoId);

        /// <summary>
        /// Credita a parte de cada participante (nome → valor) no prêmio do
        /// concurso, vinculando cada lançamento ao concurso de origem.
        /// </summary>
        /// <exception cref="InvalidOperationException">Concurso inexistente, já pago, sem valores ou participante desconhecido.</exception>
        PagamentoPremio LancarPremios(string concursoId, IReadOnlyDictionary<string, decimal> premios, string descricao);

        /// <summary>Desfaz o pagamento do prêmio do concurso em todas as carteiras; devolve quantos lançamentos saíram.</summary>
        /// <exception cref="InvalidOperationException">
        /// Algum participante já usou o prêmio (a carteira ficaria negativa): o
        /// valor sustenta a aposta de outro concurso.
        /// </exception>
        int DesfazerPremios(string concursoId);

        /// <summary>Distribuição do fundo de reserva do concurso já lançada; <c>null</c> se ainda não foi.</summary>
        DistribuicaoReserva ObterDistribuicaoReserva(string concursoId);

        /// <summary>Concursos com prêmio pago e com fundo de reserva distribuído, numa só consulta (painel da administração).</summary>
        CreditosDosConcursos ObterCreditosDosConcursos();

        /// <summary>
        /// Prêmio e fundo de reserva creditados ao participante em cada concurso,
        /// pelo identificador do concurso. O nome vale sem diferença de acentos e
        /// maiúsculas. Não traz o saldo da carteira.
        /// </summary>
        IReadOnlyDictionary<string, CreditoDoParticipante> ObterCreditosDoParticipante(string nome);

        /// <summary>
        /// Credita a parte de cada participante (nome → valor) no saldo do fundo de
        /// reserva do concurso (cláusula 7.2), depois do pagamento do prêmio.
        /// </summary>
        /// <param name="fundo">Fundo de reserva do concurso, em centavos.</param>
        /// <param name="despesas">Despesas pagas com o fundo (impostos, honorários); ficam no registro de alterações.</param>
        /// <param name="descricaoDespesas">Em que as despesas foram usadas.</param>
        /// <exception cref="InvalidOperationException">
        /// Concurso inexistente, prêmio não pago, fundo já distribuído, valores que
        /// passam do saldo do fundo ou participante desconhecido.
        /// </exception>
        DistribuicaoReserva DistribuirReserva(string concursoId, IReadOnlyDictionary<string, decimal> valores,
            decimal fundo, decimal despesas, string descricaoDespesas);

        /// <summary>Desfaz a distribuição do fundo de reserva em todas as carteiras; devolve quantos lançamentos saíram.</summary>
        /// <exception cref="InvalidOperationException">Algum participante já usou o valor (a carteira ficaria negativa).</exception>
        int DesfazerReserva(string concursoId);
    }

    public class CarteiraRepository : ICarteiraRepository
    {
        public const string DescricaoAposta = "Aposta no concurso";

        private readonly BolaoDbContext _db;
        private readonly IOrigemAlteracao _origem;

        public CarteiraRepository(BolaoDbContext db, IOrigemAlteracao origem = null)
        {
            _db = db;
            _origem = origem;
        }

        /// <summary>Agora no horário de Brasília (mesma referência dos PIX do extrato), em segundos inteiros.</summary>
        public static DateTime AgoraNoBrasil()
        {
            var agora = DateTime.UtcNow.AddHours(-3);
            return new DateTime(agora.Ticks - agora.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        }

        // ------------------------------------------------------------------
        // PIX do extrato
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
                .Select(p => new { p.Id, p.DataHora, p.Documento, p.Valor, Concurso = p.Concurso.Titulo, Participante = p.Participante.Nome })
                .AsEnumerable()
                .Where(p => dias.Contains(p.DataHora.Date))
                .Select(p => (p.Id, p.DataHora, p.Documento, p.Valor, Onde: p.Concurso != null ? $"em {p.Concurso}" : $"na carteira de {p.Participante}"))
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
                        resultado[indice] = livres[igual].Onde;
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
                    resultado[indice] = livres[0].Onde;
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

                if (mesmo.Onde != null)
                {
                    resultado[i] = mesmo.Onde;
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
                .GroupBy(p => ConcursoRepository.NormalizarNome(p.NomeExtrato))
                .ToDictionary(g => g.Key, g => porId[g.OrderByDescending(p => p.Ultimo).First().ParticipanteId]);

            foreach (var nome in pedidos)
            {
                var normalizado = ConcursoRepository.NormalizarNome(nome);

                // Nome no limite do extrato pode ter sido cortado ("Ana Exemplo da Sil"); nome curto é o nome todo.
                var comecaCom = normalizado.Length >= ConcursoRepository.TamanhoNomeCortadoNoExtrato
                    ? participantes.Where(p => p.NomeNormalizado.StartsWith(normalizado, StringComparison.Ordinal)).Take(2).ToList()
                    : new();

                resultado[nome] = anteriores.TryGetValue(normalizado, out var anterior) ? anterior
                    : porNormalizado.TryGetValue(normalizado, out var mesmoNome) ? mesmoNome
                    : comecaCom.Count == 1 ? comecaCom[0].Nome
                    : null;
            }

            return resultado;
        }

        public IReadOnlySet<string> NomesCadastrados(IEnumerable<string> nomes)
        {
            var normalizados = (nomes ?? Enumerable.Empty<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(ConcursoRepository.NormalizarNome)
                .Distinct()
                .ToList();

            return _db.Participantes
                .Where(p => normalizados.Contains(p.NomeNormalizado))
                .Select(p => p.NomeNormalizado)
                .AsEnumerable()
                .ToHashSet();
        }

        public ResultadoImportacaoPix ImportarPix(IReadOnlyList<PixParaImportar> pix)
        {
            ArgumentNullException.ThrowIfNull(pix);

            try
            {
                return _db.EmTransacao(() => ImportarPixNaTransacao(pix));
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                _db.ChangeTracker.Clear();
                throw new InvalidOperationException(
                    "Algum destes PIX foi importado ao mesmo tempo por outro envio. Nada foi importado agora: leia o extrato de novo.");
            }
        }

        /// <summary>Participante (criado se preciso), PIX e entrada na carteira: um único <c>SaveChanges</c>, dentro da transação.</summary>
        private ResultadoImportacaoPix ImportarPixNaTransacao(IReadOnlyList<PixParaImportar> pix)
        {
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
                var participante = participantes[ConcursoRepository.NormalizarNome(item.Participante)];
                var registro = new PixRecebidoEntidade
                {
                    Participante = participante,
                    DataHora = DateTime.SpecifyKind(item.DataHora, DateTimeKind.Unspecified),
                    Documento = Limitar(item.Documento.Trim(), 20),
                    Historico = Limitar(string.IsNullOrWhiteSpace(item.Historico) ? "PIX" : item.Historico.Trim(), 60),
                    NomeExtrato = Limitar(string.IsNullOrWhiteSpace(item.NomeExtrato) ? item.Participante.Trim() : item.NomeExtrato.Trim(), 120),
                    Valor = item.Valor,
                    ImportadoEm = agora
                };

                _db.PixRecebidos.Add(registro);
                _db.LancamentosCarteira.Add(new LancamentoCarteiraEntidade
                {
                    Participante = participante,
                    Pix = registro,
                    Tipo = TipoLancamento.PixRecebido,
                    Data = registro.DataHora,
                    Descricao = DescricaoPix(registro.Historico, registro.Documento),
                    Valor = registro.Valor,
                    CriadoEm = agora
                });
            }

            if (novos.Count > 0)
            {
                var nomes = novos.Select(p => participantes[ConcursoRepository.NormalizarNome(p.Participante)].Nome).ToList();
                var ignorados = pix.Count - novos.Count;

                _db.Registrar(_origem, AcaoAdmin.ImportarPix,
                    participante: nomes.Distinct().Count() == 1 ? nomes[0] : null,
                    valor: novos.Sum(p => p.Valor),
                    detalhe: $"{Quantos(novos.Count, "PIX", "PIX")} na carteira: {Valores(novos.Select((p, i) => (nomes[i], p.Valor)))}" +
                        (ignorados == 0 ? "" : ignorados == 1 ? ". 1 ignorado (já importado ou repetido)" : $". {ignorados} ignorados (já importados ou repetidos)"));
            }

            _db.SaveChanges();
            return new ResultadoImportacaoPix(novos.Count, pix.Count - novos.Count, novos.Sum(p => p.Valor));
        }

        /// <summary>
        /// Associa cada nome a um participante existente (mesmo nome sem
        /// acentos/maiúsculas) ou a um novo. A grafia mais recente passa a ser a exibida.
        /// </summary>
        private Dictionary<string, ParticipanteEntidade> ObterOuCriarParticipantes(IEnumerable<string> nomes, DateTime agora)
        {
            var porNormalizado = nomes
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .GroupBy(ConcursoRepository.NormalizarNome)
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

        public bool ExcluirPix(int participanteId, long pixId) => _db.EmTransacao(() =>
        {
            // Os PIX antigos, importados no concurso, acompanham o concurso.
            var pix = _db.PixRecebidos
                .Where(p => p.Id == pixId && p.ParticipanteId == participanteId && p.ConcursoId == null)
                .Select(p => new { p.DataHora, p.Documento, p.NomeExtrato, p.Valor, p.Participante.Nome })
                .FirstOrDefault();

            if (pix == null)
            {
                return false;
            }

            var saldo = ObterSaldo(participanteId);

            if (saldo - pix.Valor < 0)
            {
                throw new InvalidOperationException(
                    $"O PIX de {Reais(pix.Valor)} já foi usado (saldo atual {Reais(saldo)}): excluir deixaria a carteira negativa. " +
                    "Diminua antes o valor dele no concurso em que foi vinculado, ou lance um débito com o valor a corrigir.");
            }

            // A entrada na carteira sai junto (chave estrangeira em cascata).
            _db.PixRecebidos.Where(p => p.Id == pixId).ExecuteDelete();
            _db.Registrar(_origem, AcaoAdmin.ExcluirPix, participante: pix.Nome, valor: pix.Valor,
                detalhe: $"PIX de {DiaHora(pix.DataHora)}, doc. {pix.Documento}, nome no extrato: {pix.NomeExtrato}. Saiu da carteira");
            _db.SaveChanges();
            return true;
        });

        private static string Limitar(string texto, int tamanho) => texto.Length <= tamanho ? texto : texto[..tamanho];

        // ------------------------------------------------------------------
        // Saldos e extrato
        // ------------------------------------------------------------------

        public IReadOnlyList<SaldoCarteira> ListarSaldos() =>
            _db.LancamentosCarteira
                .AsNoTracking()
                .GroupBy(l => new { l.ParticipanteId, l.Participante.Nome })
                .Select(g => new SaldoCarteira
                {
                    ParticipanteId = g.Key.ParticipanteId,
                    Nome = g.Key.Nome,
                    Entradas = g.Where(l => l.Valor > 0).Sum(l => l.Valor),
                    Saidas = -g.Where(l => l.Valor < 0).Sum(l => l.Valor),
                    QuantidadeLancamentos = g.Count(),
                    UltimoLancamento = g.Max(l => (DateTime?)l.Data)
                })
                .AsEnumerable()
                .OrderBy(s => s.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
                .ToList();

        public ExtratoCarteira ObterExtrato(int participanteId)
        {
            var nome = _db.Participantes.Where(p => p.Id == participanteId).Select(p => p.Nome).FirstOrDefault();

            if (nome == null)
            {
                return null;
            }

            var lancamentos = _db.LancamentosCarteira
                .AsNoTracking()
                .Where(l => l.ParticipanteId == participanteId)
                .Select(l => new LancamentoCarteira
                {
                    Id = l.Id,
                    Data = l.Data,
                    Tipo = l.Tipo,
                    Descricao = l.Descricao,
                    Valor = l.Valor,
                    ConcursoId = l.Concurso.Slug,
                    ConcursoTitulo = l.Concurso.Titulo,
                    PixId = l.PixId
                })
                .ToList();

            return new ExtratoCarteira(participanteId, nome, lancamentos);
        }

        public void LancarManual(int participanteId, DateTime data, string descricao, decimal valor)
        {
            if (valor == 0)
            {
                throw new InvalidOperationException("Informe um valor diferente de zero.");
            }

            var nome = _db.Participantes.Where(p => p.Id == participanteId).Select(p => p.Nome).FirstOrDefault()
                ?? throw new InvalidOperationException("Participante não encontrado.");

            var tipo = valor > 0 ? TipoLancamento.Credito : TipoLancamento.Debito;
            var lancamento = new LancamentoCarteiraEntidade
            {
                ParticipanteId = participanteId,
                Tipo = tipo,
                Data = DateTime.SpecifyKind(data, DateTimeKind.Unspecified),
                Descricao = string.IsNullOrWhiteSpace(descricao) ? TiposLancamento.Nome(tipo) : descricao.Trim(),
                Valor = valor,
                CriadoEm = DateTime.UtcNow
            };

            _db.LancamentosCarteira.Add(lancamento);
            _db.Registrar(_origem, AcaoAdmin.LancarManual, participante: nome, valor: valor,
                detalhe: $"{TiposLancamento.Nome(tipo)} de {DiaHora(lancamento.Data)}: {lancamento.Descricao}");
            _db.SaveChanges();
        }

        public bool ExcluirManual(int participanteId, long lancamentoId) => _db.EmTransacao(() =>
        {
            var manual = _db.LancamentosCarteira
                .Where(l => l.Id == lancamentoId
                    && l.ParticipanteId == participanteId
                    && (l.Tipo == TipoLancamento.Credito || l.Tipo == TipoLancamento.Debito));
            var lancamento = manual.Select(l => new { l.Valor, l.Tipo, l.Data, l.Descricao, l.Participante.Nome }).FirstOrDefault();

            if (lancamento == null)
            {
                return false;
            }

            var saldo = ObterSaldo(participanteId);

            if (lancamento.Valor > 0 && saldo - lancamento.Valor < 0)
            {
                throw new InvalidOperationException(
                    $"O crédito de {Reais(lancamento.Valor)} já foi usado (saldo atual {Reais(saldo)}): " +
                    "excluir deixaria a carteira negativa. Diminua antes o valor dele no concurso em que foi vinculado, " +
                    "ou lance um débito com o valor a corrigir.");
            }

            if (manual.ExecuteDelete() == 0)
            {
                return false;
            }

            _db.Registrar(_origem, AcaoAdmin.ExcluirLancamento, participante: lancamento.Nome, valor: lancamento.Valor,
                detalhe: $"{TiposLancamento.Nome(lancamento.Tipo)} de {DiaHora(lancamento.Data)}: {lancamento.Descricao}");
            _db.SaveChanges();
            return true;
        });

        public decimal ObterSaldo(int participanteId) =>
            _db.LancamentosCarteira.Where(l => l.ParticipanteId == participanteId).Sum(l => (decimal?)l.Valor) ?? 0m;

        public IReadOnlyList<ParticipanteParaVincular> ListarParaVincular(string concursoId)
        {
            var concursoIdBanco = ConcursoRepository.IdEhValido(concursoId)
                ? _db.Concursos.Where(c => c.Slug == concursoId).Select(c => (int?)c.Id).FirstOrDefault()
                : null;

            if (concursoIdBanco == null)
            {
                return Array.Empty<ParticipanteParaVincular>();
            }

            var saldos = _db.LancamentosCarteira
                .GroupBy(l => l.ParticipanteId)
                .Select(g => new { ParticipanteId = g.Key, Saldo = g.Sum(l => l.Valor) })
                .Where(s => s.Saldo > 0)
                .ToDictionary(s => s.ParticipanteId, s => s.Saldo);
            var ids = saldos.Keys.ToList();
            var cadastros = _db.Participantes
                .Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Nome, p.Administrador })
                .ToList();
            var noConcurso = _db.Apostas
                .Where(a => a.ConcursoId == concursoIdBanco && ids.Contains(a.ParticipanteId))
                .ToDictionary(a => a.ParticipanteId, a => a.ValorApostado);

            return cadastros
                .Select(p => new ParticipanteParaVincular(p.Id, p.Nome, saldos[p.Id], noConcurso.GetValueOrDefault(p.Id), p.Administrador))
                .OrderBy(s => s.Nome, StringComparer.Create(Cultura, true))
                .ToList();
        }

        // ------------------------------------------------------------------
        // Pagamento de prêmio (concurso encerrado)
        // ------------------------------------------------------------------

        public PagamentoPremio ObterPagamentoPremio(string concursoId)
        {
            if (!ConcursoRepository.IdEhValido(concursoId))
            {
                return null;
            }

            var premios = _db.LancamentosCarteira
                .AsNoTracking()
                .Where(l => l.Tipo == TipoLancamento.PremioConcurso && l.Concurso.Slug == concursoId)
                .Select(l => new { l.Valor, l.Data })
                .ToList();

            return premios.Count == 0
                ? null
                : new PagamentoPremio(premios.Count, premios.Sum(p => p.Valor), premios.Max(p => p.Data));
        }

        public PagamentoPremio LancarPremios(string concursoId, IReadOnlyDictionary<string, decimal> premios, string descricao)
        {
            ArgumentNullException.ThrowIfNull(premios);

            var concurso = (ConcursoRepository.IdEhValido(concursoId) ? _db.Concursos.FirstOrDefault(c => c.Slug == concursoId) : null)
                ?? throw new InvalidOperationException("Concurso não encontrado.");

            if (_db.LancamentosCarteira.Any(l => l.ConcursoId == concurso.Id && l.Tipo == TipoLancamento.PremioConcurso))
            {
                throw new InvalidOperationException($"O prêmio de {concurso.Titulo} já foi lançado nas carteiras. Desfaça o pagamento para lançar de novo.");
            }

            var porNormalizado = premios
                .Where(p => !string.IsNullOrWhiteSpace(p.Key) && p.Value > 0)
                .GroupBy(p => ConcursoRepository.NormalizarNome(p.Key))
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Value));

            if (porNormalizado.Count == 0)
            {
                throw new InvalidOperationException("Nenhum participante tem prêmio a receber neste concurso.");
            }

            var chaves = porNormalizado.Keys.ToList();
            var participantes = _db.Participantes
                .Where(p => chaves.Contains(p.NomeNormalizado))
                .Select(p => new { p.NomeNormalizado, p.Id, p.Nome })
                .ToDictionary(p => p.NomeNormalizado);
            var desconhecido = chaves.FirstOrDefault(n => !participantes.ContainsKey(n));

            if (desconhecido != null)
            {
                throw new InvalidOperationException($"Participante \"{desconhecido}\" não encontrado.");
            }

            var data = AgoraNoBrasil();
            var agora = DateTime.UtcNow;
            var texto = string.IsNullOrWhiteSpace(descricao) ? $"Prêmio do concurso {concurso.Titulo}" : descricao.Trim();
            texto = texto.Length <= 200 ? texto : texto[..200];

            foreach (var (normalizado, valor) in porNormalizado)
            {
                _db.LancamentosCarteira.Add(new LancamentoCarteiraEntidade
                {
                    ParticipanteId = participantes[normalizado].Id,
                    ConcursoId = concurso.Id,
                    Tipo = TipoLancamento.PremioConcurso,
                    Data = data,
                    Descricao = texto,
                    Valor = valor,
                    CriadoEm = agora
                });
            }

            _db.Registrar(_origem, AcaoAdmin.LancarPremio, concurso, valor: porNormalizado.Values.Sum(),
                detalhe: $"{texto}. {Quantos(porNormalizado.Count, "participante")}: " +
                    Valores(porNormalizado.Select(p => (participantes[p.Key].Nome, p.Value))));

            try
            {
                _db.SaveChanges();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                // Dois envios ao mesmo tempo (ex.: duplo clique): o índice único barrou o segundo pagamento.
                _db.ChangeTracker.Clear();
                throw new InvalidOperationException($"O prêmio de {concurso.Titulo} já foi lançado nas carteiras.");
            }

            return new PagamentoPremio(porNormalizado.Count, porNormalizado.Values.Sum(), data);
        }

        public int DesfazerPremios(string concursoId)
        {
            if (!ConcursoRepository.IdEhValido(concursoId))
            {
                return 0;
            }

            return _db.EmTransacao(() => DesfazerPremiosNaTransacao(concursoId));
        }

        private int DesfazerPremiosNaTransacao(string concursoId)
        {
            var concurso = _db.Concursos.FirstOrDefault(c => c.Slug == concursoId);

            if (concurso == null)
            {
                return 0;
            }

            // O fundo de reserva é distribuído na proporção do prêmio pago: sai primeiro.
            if (_db.LancamentosCarteira.Any(l => l.ConcursoId == concurso.Id && l.Tipo == TipoLancamento.ReservaConcurso))
            {
                throw new InvalidOperationException(
                    $"O fundo de reserva de {concurso.Titulo} já foi distribuído nas carteiras. " +
                    "Desfaça antes a distribuição do fundo de reserva e depois o pagamento do prêmio.");
            }

            return DesfazerCreditos(concurso, TipoLancamento.PremioConcurso, AcaoAdmin.DesfazerPremio, "prêmio");
        }

        /// <summary>
        /// Tira das carteiras, de uma vez, os créditos do <paramref name="tipo"/>
        /// (prêmio ou fundo de reserva) lançados para o concurso, e registra a
        /// alteração. Recusa se alguém já usou o crédito: a carteira ficaria negativa.
        /// </summary>
        /// <param name="nome">O crédito, para as mensagens ("prêmio", "fundo de reserva").</param>
        private int DesfazerCreditos(ConcursoEntidade concurso, TipoLancamento tipo, AcaoAdmin acao, string nome)
        {
            var creditos = _db.LancamentosCarteira
                .Where(l => l.Tipo == tipo && l.ConcursoId == concurso.Id)
                .Select(l => new { l.ParticipanteId, l.Participante.Nome, l.Valor })
                .ToList();

            if (creditos.Count == 0)
            {
                return 0;
            }

            // Crédito já usado (vinculado a outro concurso, débito): tirá-lo deixaria a carteira negativa.
            var ids = creditos.Select(c => c.ParticipanteId).ToList();
            var saldos = _db.LancamentosCarteira
                .Where(l => ids.Contains(l.ParticipanteId))
                .GroupBy(l => l.ParticipanteId)
                .Select(g => new { ParticipanteId = g.Key, Saldo = g.Sum(l => l.Valor) })
                .ToDictionary(s => s.ParticipanteId, s => s.Saldo);
            var usados = creditos
                .Where(c => saldos.GetValueOrDefault(c.ParticipanteId) < c.Valor)
                .Select(c => $"{c.Nome} ({nome} {Reais(c.Valor)}, saldo {Reais(saldos.GetValueOrDefault(c.ParticipanteId))})")
                .ToList();

            if (usados.Count > 0)
            {
                throw new InvalidOperationException(
                    $"O {nome} já foi usado por {string.Join(", ", usados)}: desfazer deixaria a carteira negativa. " +
                    "Diminua antes o valor dele no concurso em que foi vinculado ou, se esse concurso " +
                    "já foi encerrado, corrija com um lançamento manual na carteira.");
            }

            var removidos = _db.LancamentosCarteira
                .Where(l => l.Tipo == tipo && l.ConcursoId == concurso.Id)
                .ExecuteDelete();

            _db.Registrar(_origem, acao, concurso, valor: creditos.Sum(c => c.Valor),
                detalhe: $"{Quantos(removidos, "lançamento")} de {nome} {(removidos == 1 ? "retirado" : "retirados")} das carteiras: " +
                    Valores(creditos.Select(c => (c.Nome, c.Valor))));
            _db.SaveChanges();
            return removidos;
        }

        // ------------------------------------------------------------------
        // Fundo de reserva (depois do prazo para reclamações)
        // ------------------------------------------------------------------

        public CreditosDosConcursos ObterCreditosDosConcursos()
        {
            var creditos = _db.LancamentosCarteira
                .AsNoTracking()
                .Where(l => l.ConcursoId != null
                    && (l.Tipo == TipoLancamento.PremioConcurso || l.Tipo == TipoLancamento.ReservaConcurso))
                .Select(l => new { l.Concurso.Slug, l.Tipo })
                .Distinct()
                .ToList();

            return new CreditosDosConcursos(
                creditos.Where(c => c.Tipo == TipoLancamento.PremioConcurso).Select(c => c.Slug).ToHashSet(),
                creditos.Where(c => c.Tipo == TipoLancamento.ReservaConcurso).Select(c => c.Slug).ToHashSet());
        }

        public IReadOnlyDictionary<string, CreditoDoParticipante> ObterCreditosDoParticipante(string nome)
        {
            var normalizado = ConcursoRepository.NormalizarNome(nome);

            if (normalizado.Length == 0)
            {
                return new Dictionary<string, CreditoDoParticipante>();
            }

            var creditos = _db.LancamentosCarteira
                .AsNoTracking()
                .Where(l => l.ConcursoId != null
                    && l.Participante.NomeNormalizado == normalizado
                    && (l.Tipo == TipoLancamento.PremioConcurso || l.Tipo == TipoLancamento.ReservaConcurso))
                .Select(l => new { l.Concurso.Slug, l.Tipo, l.Valor })
                .ToList();

            return creditos
                .GroupBy(c => c.Slug)
                .ToDictionary(g => g.Key, g => new CreditoDoParticipante(
                    g.Where(c => c.Tipo == TipoLancamento.PremioConcurso).Sum(c => c.Valor),
                    g.Where(c => c.Tipo == TipoLancamento.ReservaConcurso).Sum(c => c.Valor)));
        }

        public DistribuicaoReserva ObterDistribuicaoReserva(string concursoId)
        {
            if (!ConcursoRepository.IdEhValido(concursoId))
            {
                return null;
            }

            var creditos = _db.LancamentosCarteira
                .AsNoTracking()
                .Where(l => l.Tipo == TipoLancamento.ReservaConcurso && l.Concurso.Slug == concursoId)
                .Select(l => new { l.Valor, l.Data })
                .ToList();

            return creditos.Count == 0
                ? null
                : new DistribuicaoReserva(creditos.Count, creditos.Sum(c => c.Valor), creditos.Max(c => c.Data));
        }

        public DistribuicaoReserva DistribuirReserva(string concursoId, IReadOnlyDictionary<string, decimal> valores,
            decimal fundo, decimal despesas, string descricaoDespesas)
        {
            ArgumentNullException.ThrowIfNull(valores);

            var concurso = (ConcursoRepository.IdEhValido(concursoId) ? _db.Concursos.FirstOrDefault(c => c.Slug == concursoId) : null)
                ?? throw new InvalidOperationException("Concurso não encontrado.");

            if (!_db.LancamentosCarteira.Any(l => l.ConcursoId == concurso.Id && l.Tipo == TipoLancamento.PremioConcurso))
            {
                throw new InvalidOperationException(
                    $"O prêmio de {concurso.Titulo} ainda não foi lançado nas carteiras: o fundo de reserva é distribuído depois dele.");
            }

            if (_db.LancamentosCarteira.Any(l => l.ConcursoId == concurso.Id && l.Tipo == TipoLancamento.ReservaConcurso))
            {
                throw new InvalidOperationException(
                    $"O fundo de reserva de {concurso.Titulo} já foi distribuído. Desfaça a distribuição para lançar de novo.");
            }

            var porNormalizado = valores
                .Where(v => !string.IsNullOrWhiteSpace(v.Key) && v.Value > 0)
                .GroupBy(v => ConcursoRepository.NormalizarNome(v.Key))
                .ToDictionary(g => g.Key, g => g.Sum(v => v.Value));

            if (porNormalizado.Count == 0)
            {
                throw new InvalidOperationException("Nenhum participante tem valor a receber do fundo de reserva.");
            }

            var total = porNormalizado.Values.Sum();

            if (despesas < 0 || total > fundo - despesas)
            {
                throw new InvalidOperationException(
                    $"A distribuição ({Reais(total)}) passa do saldo do fundo de reserva ({Reais(fundo)} menos {Reais(despesas)} de despesas).");
            }

            var chaves = porNormalizado.Keys.ToList();
            var participantes = _db.Participantes
                .Where(p => chaves.Contains(p.NomeNormalizado))
                .Select(p => new { p.NomeNormalizado, p.Id, p.Nome })
                .ToDictionary(p => p.NomeNormalizado);
            var desconhecido = chaves.FirstOrDefault(n => !participantes.ContainsKey(n));

            if (desconhecido != null)
            {
                throw new InvalidOperationException($"Participante \"{desconhecido}\" não encontrado.");
            }

            var data = AgoraNoBrasil();
            var agora = DateTime.UtcNow;
            var texto = $"Fundo de reserva do concurso {concurso.Titulo}";
            texto = texto.Length <= 200 ? texto : texto[..200];

            foreach (var (normalizado, valor) in porNormalizado)
            {
                _db.LancamentosCarteira.Add(new LancamentoCarteiraEntidade
                {
                    ParticipanteId = participantes[normalizado].Id,
                    ConcursoId = concurso.Id,
                    Tipo = TipoLancamento.ReservaConcurso,
                    Data = data,
                    Descricao = texto,
                    Valor = valor,
                    CriadoEm = agora
                });
            }

            var restante = fundo - despesas - total;
            _db.Registrar(_origem, AcaoAdmin.DistribuirReserva, concurso, valor: total,
                detalhe: $"Fundo de {Reais(fundo)}" +
                    (despesas > 0 ? $", despesas de {Reais(despesas)} ({descricaoDespesas?.Trim()})" : ", sem despesas") +
                    $". {Quantos(porNormalizado.Count, "participante")}: " +
                    Valores(porNormalizado.Select(p => (participantes[p.Key].Nome, p.Value))) +
                    (restante > 0 ? $". {Reais(restante)} ficam com o administrador (parte da margem e centavos do arredondamento)" : string.Empty));

            try
            {
                _db.SaveChanges();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                // Dois envios ao mesmo tempo (ex.: duplo clique): o índice único barrou a segunda distribuição.
                _db.ChangeTracker.Clear();
                throw new InvalidOperationException($"O fundo de reserva de {concurso.Titulo} já foi distribuído.");
            }

            return new DistribuicaoReserva(porNormalizado.Count, total, data);
        }

        public int DesfazerReserva(string concursoId)
        {
            if (!ConcursoRepository.IdEhValido(concursoId))
            {
                return 0;
            }

            return _db.EmTransacao(() =>
            {
                var concurso = _db.Concursos.FirstOrDefault(c => c.Slug == concursoId);
                return concurso == null ? 0 : DesfazerCreditos(concurso, TipoLancamento.ReservaConcurso, AcaoAdmin.DesfazerReserva, "fundo de reserva");
            });
        }

        // ------------------------------------------------------------------
        // Lançamentos automáticos (acompanham os concursos)
        // ------------------------------------------------------------------

        /// <summary>
        /// Deixa a carteira dos participantes de acordo com o concurso (só nos
        /// concursos com <see cref="ConcursoEntidade.LancaNaCarteira"/>): uma saída
        /// com o valor de cada um no concurso (o vinculado, mais o antigo saldo em
        /// conta). Sem valor no concurso, a saída é removida e o dinheiro volta para
        /// a carteira. Quando o valor muda, a saída passa para a data de agora (depois
        /// dos PIX que a pagaram). Não grava: quem chama faz o <c>SaveChanges</c>.
        /// </summary>
        internal static void Sincronizar(BolaoDbContext db, int concursoId, IEnumerable<int> participantesIds)
        {
            var ids = participantesIds.Distinct().ToList();

            // Concursos anteriores à carteira não geram lançamentos.
            if (ids.Count == 0 || !db.Concursos.Any(c => c.Id == concursoId && c.LancaNaCarteira))
            {
                return;
            }

            var agora = DateTime.UtcNow;
            var apostas = db.Apostas
                .Where(a => a.ConcursoId == concursoId && ids.Contains(a.ParticipanteId))
                .ToList()
                .Where(a => db.Entry(a).State != EntityState.Deleted)
                .ToDictionary(a => a.ParticipanteId);
            var saidas = db.LancamentosCarteira
                .Where(l => l.ConcursoId == concursoId && ids.Contains(l.ParticipanteId) && l.Tipo == TipoLancamento.ApostaConcurso)
                .ToDictionary(l => l.ParticipanteId);

            foreach (var participanteId in ids)
            {
                apostas.TryGetValue(participanteId, out var aposta);
                saidas.TryGetValue(participanteId, out var saida);
                var valor = -(aposta?.ValorApostado ?? 0);

                if (valor == 0)
                {
                    if (saida != null)
                    {
                        db.LancamentosCarteira.Remove(saida);
                    }

                    continue;
                }

                if (saida == null)
                {
                    saida = new LancamentoCarteiraEntidade
                    {
                        ParticipanteId = participanteId,
                        ConcursoId = concursoId,
                        Tipo = TipoLancamento.ApostaConcurso,
                        CriadoEm = agora
                    };
                    db.LancamentosCarteira.Add(saida);
                }

                if (saida.Valor != valor)
                {
                    saida.Data = AgoraNoBrasil();
                }

                saida.Valor = valor;
                saida.Descricao = DescricaoAposta;
            }
        }

        public static string DescricaoPix(string historico, string documento)
        {
            var texto = $"PIX recebido · {historico} · doc. {documento}";
            return texto.Length <= 200 ? texto : texto[..200];
        }
    }
}
