using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Carteiras;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using static BolaoVille.Data.RegistroDeAlteracoes;

namespace BolaoVille.Data
{
    /// <summary>Carteira dos participantes: saldos, extrato e lançamentos manuais.</summary>
    public interface ICarteiraRepository
    {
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
        /// Participantes com saldo para usar no concurso: o saldo atual da
        /// carteira mais o que já foi carregado nele. Só quem tem algum valor.
        /// </summary>
        IReadOnlyList<SaldoParaConcurso> ListarSaldosParaConcurso(string concursoId);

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
        public const string DescricaoAvulso = "Depósito avulso (fora do PIX)";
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
                    ConcursoTitulo = l.Concurso.Titulo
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
                    "excluir deixaria a carteira negativa. Tire antes o saldo em conta do concurso em que ele foi usado, " +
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

        public IReadOnlyList<SaldoParaConcurso> ListarSaldosParaConcurso(string concursoId)
        {
            var concursoIdBanco = ConcursoRepository.IdEhValido(concursoId)
                ? _db.Concursos.Where(c => c.Slug == concursoId).Select(c => (int?)c.Id).FirstOrDefault()
                : null;

            if (concursoIdBanco == null)
            {
                return Array.Empty<SaldoParaConcurso>();
            }

            var saldos = _db.LancamentosCarteira
                .GroupBy(l => l.ParticipanteId)
                .Select(g => new { ParticipanteId = g.Key, Saldo = g.Sum(l => l.Valor) })
                .ToDictionary(s => s.ParticipanteId, s => s.Saldo);
            var carregados = _db.Apostas
                .Where(a => a.ConcursoId == concursoIdBanco && a.SaldoEmConta > 0)
                .ToDictionary(a => a.ParticipanteId, a => a.SaldoEmConta);
            var ids = saldos.Keys.Union(carregados.Keys).ToList();
            var cadastros = _db.Participantes.Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Nome, p.Administrador })
                .ToDictionary(p => p.Id);
            var cultura = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

            return ids
                .Select(id => new SaldoParaConcurso(id, cadastros[id].Nome, saldos.GetValueOrDefault(id), carregados.GetValueOrDefault(id),
                    cadastros[id].Administrador))
                .Where(s => s.Disponivel > 0 || s.JaCarregado > 0)
                .OrderBy(s => s.Nome, StringComparer.Create(cultura, true))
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

            // Crédito já usado (saldo em conta de outro concurso, débito): tirá-lo deixaria a carteira negativa.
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
                    "Tire antes o saldo em conta do concurso em que ele foi usado (Saldos em conta) ou, se esse concurso " +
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
        /// concursos com <see cref="ConcursoEntidade.LancaNaCarteira"/>):
        /// uma entrada por PIX recebido, uma entrada com o valor avulso e uma
        /// saída com o total aplicado no concurso (PIX + avulso). Lançamentos
        /// que deixaram de existir no concurso são removidos. Não grava: quem
        /// chama faz o <c>SaveChanges</c>.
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
            var pix = db.PixRecebidos
                .Where(p => p.ConcursoId == concursoId && ids.Contains(p.ParticipanteId))
                .Select(p => new { p.Id, p.ParticipanteId, p.DataHora, p.Documento, p.Historico, p.Valor })
                .ToList();
            var apostas = db.Apostas
                .Where(a => a.ConcursoId == concursoId && ids.Contains(a.ParticipanteId))
                .ToList()
                .Where(a => db.Entry(a).State != EntityState.Deleted)
                .ToDictionary(a => a.ParticipanteId);
            var existentes = db.LancamentosCarteira
                .Where(l => l.ConcursoId == concursoId && ids.Contains(l.ParticipanteId)
                    && (l.Tipo == TipoLancamento.PixRecebido || l.Tipo == TipoLancamento.DepositoAvulso || l.Tipo == TipoLancamento.ApostaConcurso))
                .ToList();

            foreach (var participanteId in ids)
            {
                var doParticipante = existentes.Where(l => l.ParticipanteId == participanteId).ToList();
                var pixDoParticipante = pix.Where(p => p.ParticipanteId == participanteId).ToList();
                apostas.TryGetValue(participanteId, out var aposta);

                // PIX: uma entrada por PIX importado.
                var pixLancados = doParticipante.Where(l => l.PixId.HasValue).Select(l => l.PixId.Value).ToHashSet();
                foreach (var p in pixDoParticipante.Where(p => !pixLancados.Contains(p.Id)))
                {
                    db.LancamentosCarteira.Add(new LancamentoCarteiraEntidade
                    {
                        ParticipanteId = participanteId,
                        ConcursoId = concursoId,
                        PixId = p.Id,
                        Tipo = TipoLancamento.PixRecebido,
                        Data = p.DataHora,
                        Descricao = DescricaoPix(p.Historico, p.Documento),
                        Valor = p.Valor,
                        CriadoEm = agora
                    });
                }

                // Valor avulso: uma entrada que acompanha o valor informado no concurso.
                var avulso = Atualizar(db, doParticipante, participanteId, concursoId, TipoLancamento.DepositoAvulso,
                    aposta?.ValorAvulso ?? 0, DescricaoAvulso, null, agora);

                // Aposta: saída com o total aplicado (PIX + avulso + saldo em conta),
                // depois das entradas que a pagaram. O saldo em conta usado sai aqui.
                var datasEntradas = pixDoParticipante.Select(p => p.DataHora)
                    .Concat(avulso != null ? new[] { avulso.Data } : Array.Empty<DateTime>())
                    .ToList();
                var saldoEmConta = aposta?.SaldoEmConta ?? 0;
                Atualizar(db, doParticipante, participanteId, concursoId, TipoLancamento.ApostaConcurso,
                    -((aposta?.Valor ?? 0) + saldoEmConta), DescricaoDaAposta(saldoEmConta),
                    datasEntradas.Count > 0 ? datasEntradas.Max() : null, agora);
            }
        }

        /// <summary>"Aposta no concurso", com o quanto veio do saldo em conta.</summary>
        public static string DescricaoDaAposta(decimal saldoEmConta) =>
            saldoEmConta > 0
                ? $"{DescricaoAposta} (inclui {saldoEmConta.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))} do saldo em conta)"
                : DescricaoAposta;

        public static string DescricaoPix(string historico, string documento)
        {
            var texto = $"PIX recebido · {historico} · doc. {documento}";
            return texto.Length <= 200 ? texto : texto[..200];
        }

        /// <summary>Cria, altera ou remove o lançamento único do tipo no concurso.</summary>
        private static LancamentoCarteiraEntidade Atualizar(BolaoDbContext db, List<LancamentoCarteiraEntidade> doParticipante,
            int participanteId, int concursoId, TipoLancamento tipo, decimal valor, string descricao, DateTime? data, DateTime agora)
        {
            var lancamento = doParticipante.FirstOrDefault(l => l.Tipo == tipo);

            if (valor == 0)
            {
                if (lancamento != null)
                {
                    db.LancamentosCarteira.Remove(lancamento);
                }

                return null;
            }

            if (lancamento == null)
            {
                lancamento = new LancamentoCarteiraEntidade
                {
                    ParticipanteId = participanteId,
                    ConcursoId = concursoId,
                    Tipo = tipo,
                    Data = AgoraNoBrasil(),
                    CriadoEm = agora
                };
                db.LancamentosCarteira.Add(lancamento);
            }

            lancamento.Valor = valor;
            lancamento.Descricao = descricao;

            if (data.HasValue)
            {
                lancamento.Data = DateTime.SpecifyKind(data.Value, DateTimeKind.Unspecified);
            }

            return lancamento;
        }
    }
}
