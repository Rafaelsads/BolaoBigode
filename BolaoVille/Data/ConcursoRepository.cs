using BolaoVille.Domain.Bolao;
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

    /// <summary>Armazenamento dos concursos do bolão, participantes, PIX e comprovantes.</summary>
    public interface IConcursoRepository
    {
        /// <summary>Concursos do sorteio mais recente para o mais antigo.</summary>
        IReadOnlyList<Concurso> Listar();

        /// <summary>Retorna <c>null</c> quando o concurso não existe.</summary>
        Concurso Obter(string id);

        /// <summary>Concurso em destaque na tela inicial (o mais recente).</summary>
        Concurso ObterAtual();

        /// <summary>
        /// Cria ou atualiza os dados do concurso. Participantes, PIX e
        /// comprovantes (com os jogos lidos deles) têm operações próprias.
        /// </summary>
        void Salvar(Concurso concurso);

        void Excluir(string id);

        // Participantes e PIX ------------------------------------------------

        /// <summary>
        /// Dos PIX informados (por <see cref="PixParaImportar.Chave"/>), quais já
        /// foram importados e em qual concurso (título).
        /// </summary>
        IReadOnlyDictionary<string, string> PixJaImportados(IEnumerable<PixParaImportar> pix);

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
        void DefinirPremiosFaixa(string id, IReadOnlyDictionary<int, decimal> valores);
    }

    /// <summary>Implementação com Entity Framework Core e PostgreSQL.</summary>
    public class ConcursoRepository : IConcursoRepository
    {
        private static readonly Regex IdValido = new("^[a-z0-9][a-z0-9-]{0,79}$", RegexOptions.Compiled);
        private static readonly Regex ArquivoValido = new("^([a-f0-9]{32})\\.pdf$", RegexOptions.Compiled);

        private readonly BolaoDbContext _db;

        public ConcursoRepository(BolaoDbContext db)
        {
            _db = db;
        }

        public static bool IdEhValido(string id) => id != null && IdValido.IsMatch(id);

        public IReadOnlyList<Concurso> Listar() =>
            Consulta()
                .OrderByDescending(c => c.DataSorteio.HasValue)
                .ThenByDescending(c => c.DataSorteio)
                .ThenByDescending(c => c.CriadoEm)
                .AsEnumerable()
                .Select(ParaDominio)
                .ToList();

        public Concurso Obter(string id)
        {
            if (!IdEhValido(id))
            {
                return null;
            }

            var entidade = Consulta().FirstOrDefault(c => c.Slug == id);
            return entidade == null ? null : ParaDominio(entidade);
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

            if (entidade == null)
            {
                // Todo concurso novo entra na carteira dos participantes.
                entidade = new ConcursoEntidade { Slug = concurso.Id, CriadoEm = agora, LancaNaCarteira = true };
                _db.Concursos.Add(entidade);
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

            _db.SaveChanges();

            concurso.CriadoEm = entidade.CriadoEm;
            concurso.AtualizadoEm = entidade.AtualizadoEm;
            concurso.LancaNaCarteira = entidade.LancaNaCarteira;
        }

        public void Excluir(string id)
        {
            if (IdEhValido(id))
            {
                _db.Concursos.Where(c => c.Slug == id).ExecuteDelete();
            }
        }

        // ------------------------------------------------------------------
        // Participantes e PIX
        // ------------------------------------------------------------------

        public IReadOnlyDictionary<string, string> PixJaImportados(IEnumerable<PixParaImportar> pix)
        {
            var datas = pix.Select(p => p.DataHora).Distinct().ToList();

            return _db.PixRecebidos
                .AsNoTracking()
                .Where(p => datas.Contains(p.DataHora))
                .Select(p => new { p.DataHora, p.Documento, p.Valor, p.Concurso.Titulo })
                .AsEnumerable()
                .GroupBy(p => PixParaImportar.ChavePix(p.DataHora, p.Documento, p.Valor))
                .ToDictionary(g => g.Key, g => g.First().Titulo);
        }

        public ResultadoImportacaoPix ImportarPix(string id, IReadOnlyList<PixParaImportar> pix)
        {
            var concurso = ObterEntidade(id);
            var jaImportados = PixJaImportados(pix);
            var agora = DateTime.UtcNow;
            var novos = pix
                .Where(p => p.Valor > 0 && !string.IsNullOrWhiteSpace(p.Participante) && !jaImportados.ContainsKey(p.Chave))
                .GroupBy(p => p.Chave)
                .Select(g => g.First())
                .ToList();

            var participantes = ObterOuCriarParticipantes(novos.Select(p => p.Participante), agora);

            foreach (var item in novos)
            {
                _db.PixRecebidos.Add(new PixRecebidoEntidade
                {
                    ConcursoId = concurso.Id,
                    Participante = participantes[NormalizarNome(item.Participante)],
                    DataHora = DateTime.SpecifyKind(item.DataHora, DateTimeKind.Unspecified),
                    Documento = item.Documento,
                    Historico = item.Historico ?? "PIX",
                    NomeExtrato = string.IsNullOrWhiteSpace(item.NomeExtrato) ? item.Participante.Trim() : item.NomeExtrato.Trim(),
                    Valor = item.Valor,
                    ImportadoEm = agora
                });
            }

            _db.SaveChanges();
            RecalcularApostas(concurso.Id, participantes.Values.Select(p => p.Id));

            return new ResultadoImportacaoPix(novos.Count, pix.Count - novos.Count, novos.Sum(p => p.Valor));
        }

        public void ExcluirPix(string id, long pixId)
        {
            var pix = _db.PixRecebidos.FirstOrDefault(p => p.Id == pixId && p.Concurso.Slug == id);

            if (pix == null)
            {
                return;
            }

            _db.PixRecebidos.Remove(pix);
            _db.SaveChanges();
            RecalcularApostas(pix.ConcursoId, new[] { pix.ParticipanteId });
        }

        public void SalvarParticipante(string id, string nome, decimal valorAvulso)
        {
            if (string.IsNullOrWhiteSpace(nome))
            {
                throw new ArgumentException("Informe o nome do participante.", nameof(nome));
            }

            var concurso = ObterEntidade(id);
            var participante = ObterOuCriarParticipantes(new[] { nome }, DateTime.UtcNow).Values.Single();
            _db.SaveChanges();

            var aposta = _db.Apostas.FirstOrDefault(a => a.ConcursoId == concurso.Id && a.ParticipanteId == participante.Id);

            if (aposta == null)
            {
                aposta = new ApostaEntidade { ConcursoId = concurso.Id, ParticipanteId = participante.Id };
                _db.Apostas.Add(aposta);
            }

            aposta.ValorAvulso = Math.Max(0, valorAvulso);
            aposta.Valor = aposta.ValorAvulso + _db.PixRecebidos
                .Where(p => p.ConcursoId == concurso.Id && p.ParticipanteId == participante.Id)
                .Sum(p => p.Valor);

            if (aposta.Valor <= 0 && aposta.SaldoEmConta <= 0)
            {
                _db.Apostas.Remove(aposta);
            }

            _db.SaveChanges();
            AtualizarCarteiras(concurso.Id, new[] { participante.Id });
        }

        public void DefinirSaldosEmConta(string id, IReadOnlyDictionary<int, decimal> saldos)
        {
            ArgumentNullException.ThrowIfNull(saldos);

            var concurso = ObterEntidade(id);
            var valores = saldos.Where(s => s.Value > 0).ToDictionary(s => s.Key, s => s.Value);
            var ids = valores.Keys.ToList();

            if (_db.Participantes.Count(p => ids.Contains(p.Id)) != ids.Count)
            {
                throw new InvalidOperationException("Participante não encontrado.");
            }

            var apostas = _db.Apostas.Where(a => a.ConcursoId == concurso.Id).ToList();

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

            _db.SaveChanges();
            AtualizarCarteiras(concurso.Id, apostas.Select(a => a.ParticipanteId).Concat(ids));
        }

        public void RemoverParticipante(string id, string nome)
        {
            var normalizado = NormalizarNome(nome);
            var concurso = ObterEntidade(id);
            var participanteId = _db.Participantes.Where(p => p.NomeNormalizado == normalizado).Select(p => (int?)p.Id).FirstOrDefault();

            if (participanteId == null)
            {
                return;
            }

            // As entradas dos PIX saem junto (chave estrangeira em cascata).
            _db.PixRecebidos.Where(p => p.ConcursoId == concurso.Id && p.ParticipanteId == participanteId).ExecuteDelete();
            _db.Apostas.Where(a => a.ConcursoId == concurso.Id && a.ParticipanteId == participanteId).ExecuteDelete();
            AtualizarCarteiras(concurso.Id, new[] { participanteId.Value });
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
            var concurso = ObterEntidade(id);
            var ordem = _db.Jogos.Where(j => j.ConcursoId == concurso.Id).Max(j => (int?)j.Ordem) ?? 0;

            using var memoria = new MemoryStream();
            conteudo.CopyTo(memoria);
            var dados = memoria.ToArray();

            var entidade = new ComprovanteEntidade
            {
                Id = Guid.NewGuid(),
                ConcursoId = concurso.Id,
                NomeOriginal = string.IsNullOrWhiteSpace(nomeOriginal) ? "comprovante.pdf" : Path.GetFileName(nomeOriginal),
                Tamanho = dados.LongLength,
                EnviadoEm = DateTime.UtcNow,
                NumeroCompra = string.IsNullOrWhiteSpace(numeroCompra) ? null : numeroCompra.Trim(),
                Conteudo = new ComprovanteConteudoEntidade { Dados = dados },
                Jogos = (jogos ?? Array.Empty<string>())
                    .Select(jogo => new JogoEntidade { ConcursoId = concurso.Id, Ordem = ++ordem, Dezenas = LerDezenas(jogo) })
                    .ToList()
            };

            _db.Comprovantes.Add(entidade);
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

            if (IdEhValido(id) && comprovanteId != null)
            {
                // A chave estrangeira remove em cascata o conteúdo e os jogos lidos do PDF;
                // os jogos da fila pagos por ele voltam a "não pago".
                var removidos = _db.Comprovantes.Where(c => c.Id == comprovanteId && c.Concurso.Slug == id).ExecuteDelete();

                if (removidos > 0)
                {
                    // Outro comprovante com o mesmo jogo continua pagando o jogo da fila.
                    _db.ChangeTracker.Clear();
                    ConciliarFila(_db.Concursos.Where(c => c.Slug == id).Select(c => c.Id).Single());
                }
            }
        }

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
            var existentes = _db.PremiosFaixa.Where(p => p.ConcursoId == concurso.Id).ToList();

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
                    SaldoEmConta = a.SaldoEmConta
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
