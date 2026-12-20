using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using static BolaoVille.Data.RegistroDeAlteracoes;

namespace BolaoVille.Data
{
    /// <summary>Resultado de <see cref="IParticipanteRepository.Renomear"/>.</summary>
    /// <param name="Nome">Nome como ficou gravado (espaços extras removidos).</param>
    /// <param name="MesmoNomeId">
    /// O nome já é de outro participante (este): nada mudou. Se for a mesma
    /// pessoa, o caminho é <see cref="IParticipanteRepository.Unificar"/>.
    /// </param>
    public record ResultadoRenomear(string Nome, int? MesmoNomeId);

    /// <summary>Resultado de <see cref="IParticipanteRepository.Unificar"/>: o que passou dos cadastros removidos para o que ficou.</summary>
    public record ResultadoUnificacao(string Mantido, IReadOnlyList<string> Removidos, int Apostas, int Pix, int Lancamentos);

    /// <summary>
    /// Cadastro dos participantes: a mesma pessoa em todos os concursos. Corrige
    /// nomes e junta cadastros duplicados (nome cortado no extrato × nome completo).
    /// </summary>
    public interface IParticipanteRepository
    {
        /// <summary>Todos os participantes, em ordem alfabética, com os concursos de que participaram.</summary>
        IReadOnlyList<ResumoParticipante> Listar();

        /// <summary>Retorna <c>null</c> quando o participante não existe.</summary>
        ResumoParticipante Obter(int participanteId);

        /// <summary>
        /// Nomes dos participantes com aposta em algum concurso que contêm o termo,
        /// sem diferença de acentos e maiúsculas (busca da página pública). O nome
        /// igual ao termo vem primeiro; os demais, em ordem alfabética.
        /// </summary>
        IReadOnlyList<string> BuscarNomes(string termo, int maximo);

        /// <summary>
        /// Troca o nome do participante (vale para todos os concursos). Nome que
        /// já é de outro participante não é gravado: veja <see cref="ResultadoRenomear.MesmoNomeId"/>.
        /// </summary>
        /// <exception cref="ArgumentException">Nome vazio ou longo demais.</exception>
        /// <exception cref="InvalidOperationException">Participante inexistente.</exception>
        ResultadoRenomear Renomear(int participanteId, string novoNome);

        /// <summary>
        /// Passa as apostas, os PIX e os lançamentos da carteira dos cadastros de
        /// <paramref name="removerIds"/> para <paramref name="manterId"/> e apaga
        /// esses cadastros, tudo numa transação. Valores, rateios e prêmios não
        /// mudam: é a mesma pessoa.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Nenhum cadastro para juntar, participante inexistente ou dois deles no
        /// mesmo concurso (as apostas teriam de ser somadas).
        /// </exception>
        ResultadoUnificacao Unificar(int manterId, IReadOnlyCollection<int> removerIds);

        /// <summary>
        /// Marca ou desmarca o cadastro como do administrador, isento do limite de
        /// aporte por concurso (cláusula 3). Devolve <c>false</c> quando já estava assim.
        /// </summary>
        /// <exception cref="InvalidOperationException">Participante inexistente.</exception>
        bool DefinirAdministrador(int participanteId, bool administrador);
    }

    public class ParticipanteRepository : IParticipanteRepository
    {
        /// <summary>Tamanho da coluna do nome no banco.</summary>
        public const int TamanhoMaximoNome = 120;

        private static readonly StringComparer OrdemAlfabetica = StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), true);

        private readonly BolaoDbContext _db;
        private readonly IOrigemAlteracao _origem;

        public ParticipanteRepository(BolaoDbContext db, IOrigemAlteracao origem = null)
        {
            _db = db;
            _origem = origem;
        }

        public IReadOnlyList<ResumoParticipante> Listar() => Resumos(null);

        public ResumoParticipante Obter(int participanteId) => Resumos(participanteId).FirstOrDefault();

        public IReadOnlyList<string> BuscarNomes(string termo, int maximo)
        {
            var normalizado = ConcursoRepository.NormalizarNome(termo);

            if (normalizado.Length == 0 || maximo <= 0)
            {
                return Array.Empty<string>();
            }

            return _db.Participantes
                .AsNoTracking()
                .Where(p => p.Apostas.Any() && p.NomeNormalizado.Contains(normalizado))
                .OrderBy(p => p.NomeNormalizado == normalizado ? 0 : 1)
                .ThenBy(p => p.NomeNormalizado)
                .Select(p => p.Nome)
                .Take(maximo)
                .ToList();
        }

        private List<ResumoParticipante> Resumos(int? participanteId)
        {
            var participantes = _db.Participantes.AsNoTracking();
            var apostas = _db.Apostas.AsQueryable();
            var lancamentos = _db.LancamentosCarteira.AsQueryable();

            if (participanteId is int id)
            {
                participantes = participantes.Where(p => p.Id == id);
                apostas = apostas.Where(a => a.ParticipanteId == id);
                lancamentos = lancamentos.Where(l => l.ParticipanteId == id);
            }

            var cadastros = participantes.Select(p => new { p.Id, p.Nome, p.NomeNormalizado, p.Administrador }).ToList();

            var apostado = apostas
                .GroupBy(a => a.ParticipanteId)
                .Select(g => new { ParticipanteId = g.Key, Valor = g.Sum(a => a.ValorApostado) })
                .ToDictionary(a => a.ParticipanteId, a => a.Valor);

            var saldos = lancamentos
                .GroupBy(l => l.ParticipanteId)
                .Select(g => new { ParticipanteId = g.Key, Saldo = g.Sum(l => l.Valor) })
                .ToDictionary(l => l.ParticipanteId, l => l.Saldo);

            var concursos = ConcursosDosParticipantes(participanteId is int unico ? new[] { unico } : null);

            return cadastros
                .Select(p => new ResumoParticipante
                {
                    Id = p.Id,
                    Nome = p.Nome,
                    NomeNormalizado = p.NomeNormalizado,
                    Concursos = concursos.GetValueOrDefault(p.Id) ?? Array.Empty<ConcursoDoParticipante>(),
                    Apostado = apostado.GetValueOrDefault(p.Id),
                    TemCarteira = saldos.ContainsKey(p.Id),
                    SaldoCarteira = saldos.GetValueOrDefault(p.Id),
                    Administrador = p.Administrador
                })
                .OrderBy(p => p.Nome, OrdemAlfabetica)
                .ToList();
        }

        /// <summary>
        /// Grupos de cadastros em que o nome de um é o começo do nome de outro, a
        /// partir do tamanho em que o extrato pode ter cortado o nome (a mesma regra
        /// que reconhece o participante ao importar os PIX). Uma cadeia de cortes
        /// ("Ana Exemplo da Sil", "Ana Exemplo da Silva", "Ana Exemplo da Silva Lima")
        /// forma um grupo só; o nome mais completo vem primeiro.
        /// </summary>
        public static IReadOnlyList<GrupoDeCadastros> GruposDeDuplicados(IReadOnlyList<ResumoParticipante> participantes)
        {
            ArgumentNullException.ThrowIfNull(participantes);

            var grupo = Enumerable.Range(0, participantes.Count).ToArray();

            int Raiz(int i)
            {
                while (grupo[i] != i)
                {
                    i = grupo[i] = grupo[grupo[i]];
                }

                return i;
            }

            for (var i = 0; i < participantes.Count; i++)
            {
                var curto = participantes[i].NomeNormalizado;

                if (curto.Length < ConcursoRepository.TamanhoNomeCortadoNoExtrato)
                {
                    continue;
                }

                for (var j = 0; j < participantes.Count; j++)
                {
                    var longo = participantes[j].NomeNormalizado;

                    if (longo.Length > curto.Length && longo.StartsWith(curto, StringComparison.Ordinal))
                    {
                        grupo[Raiz(i)] = Raiz(j);
                    }
                }
            }

            return Enumerable.Range(0, participantes.Count)
                .GroupBy(Raiz)
                .Where(g => g.Count() > 1)
                .Select(g => GrupoDeCadastros.De(g
                    .Select(i => participantes[i])
                    .OrderByDescending(p => p.NomeNormalizado.Length)
                    .ThenByDescending(p => p.Concursos.Count)
                    .ThenBy(p => p.Nome, OrdemAlfabetica)))
                .OrderBy(g => g.Cadastros[0].Nome, OrdemAlfabetica)
                .ToList();
        }

        public ResultadoRenomear Renomear(int participanteId, string novoNome)
        {
            var nome = Regex.Replace((novoNome ?? string.Empty).Trim(), @"\s+", " ");

            if (nome.Length == 0)
            {
                throw new ArgumentException("Informe o novo nome.");
            }

            if (nome.Length > TamanhoMaximoNome)
            {
                throw new ArgumentException($"O nome pode ter até {TamanhoMaximoNome} caracteres.");
            }

            var normalizado = ConcursoRepository.NormalizarNome(nome);
            var participante = _db.Participantes.FirstOrDefault(p => p.Id == participanteId)
                ?? throw new InvalidOperationException("Participante não encontrado.");
            var outroId = _db.Participantes
                .Where(p => p.NomeNormalizado == normalizado && p.Id != participanteId)
                .Select(p => (int?)p.Id)
                .FirstOrDefault();

            if (outroId != null)
            {
                return new ResultadoRenomear(nome, outroId);
            }

            // Nome novo, ou o mesmo com outras maiúsculas e acentos (o normalizado não muda).
            var anterior = participante.Nome;
            participante.Nome = nome;
            participante.NomeNormalizado = normalizado;

            if (anterior != nome)
            {
                _db.Registrar(_origem, AcaoAdmin.RenomearParticipante, participante: nome, detalhe: $"Nome anterior: {anterior}");
            }

            _db.SaveChanges();
            return new ResultadoRenomear(nome, null);
        }

        public ResultadoUnificacao Unificar(int manterId, IReadOnlyCollection<int> removerIds)
        {
            ArgumentNullException.ThrowIfNull(removerIds);
            var remover = removerIds.Where(id => id != manterId).Distinct().ToList();

            if (remover.Count == 0)
            {
                throw new InvalidOperationException("Escolha ao menos dois cadastros para unificar.");
            }

            var todos = remover.Prepend(manterId).ToList();

            return _db.EmTransacao(() =>
            {
                var cadastros = _db.Participantes
                    .Where(p => todos.Contains(p.Id))
                    .Select(p => new { p.Id, p.Nome, p.Administrador })
                    .ToList();
                var nomes = cadastros.ToDictionary(p => p.Id, p => p.Nome);

                if (nomes.Count != todos.Count)
                {
                    throw new InvalidOperationException("Participante não encontrado.");
                }

                // Dois deles no mesmo concurso teriam duas apostas e dois
                // prêmios para somar: o administrador tira um deles do concurso antes.
                var concursos = ConcursosDosParticipantes(todos);
                var deCada = todos.Select(id => (Id: id, Concursos: concursos.GetValueOrDefault(id) ?? Array.Empty<ConcursoDoParticipante>())).ToList();

                for (var i = 0; i < deCada.Count; i++)
                {
                    for (var j = i + 1; j < deCada.Count; j++)
                    {
                        var emComum = deCada[i].Concursos.FirstOrDefault(c => deCada[j].Concursos.Any(o => o.Id == c.Id));

                        if (emComum != null)
                        {
                            throw new InvalidOperationException(
                                $"{nomes[deCada[i].Id]} e {nomes[deCada[j].Id]} estão no mesmo concurso ({emComum.Titulo}). " +
                                "Tire um dos dois desse concurso e unifique de novo.");
                        }
                    }
                }

                var apostas = _db.Apostas.Where(a => remover.Contains(a.ParticipanteId))
                    .ExecuteUpdate(s => s.SetProperty(a => a.ParticipanteId, manterId));
                var pix = _db.PixRecebidos.Where(p => remover.Contains(p.ParticipanteId))
                    .ExecuteUpdate(s => s.SetProperty(p => p.ParticipanteId, manterId));
                var lancamentos = _db.LancamentosCarteira.Where(l => remover.Contains(l.ParticipanteId))
                    .ExecuteUpdate(s => s.SetProperty(l => l.ParticipanteId, manterId));
                _db.Participantes.Where(p => remover.Contains(p.Id)).ExecuteDelete();

                // É a mesma pessoa: se um dos cadastros juntados era do administrador, o que fica passa a ser.
                var passaAdministrador = !cadastros.Single(p => p.Id == manterId).Administrador
                    && cadastros.Any(p => p.Id != manterId && p.Administrador);

                if (passaAdministrador)
                {
                    _db.Participantes.Where(p => p.Id == manterId).ExecuteUpdate(s => s.SetProperty(p => p.Administrador, true));
                }

                var removidos = remover.Select(id => nomes[id]).ToList();
                _db.Registrar(_origem, AcaoAdmin.UnificarParticipantes, participante: nomes[manterId],
                    detalhe: $"{Quantos(removidos.Count, "cadastro juntado", "cadastros juntados")} a {nomes[manterId]}: {Lista(removidos)}. " +
                        $"Passaram {Quantos(apostas, "aposta")}, {Quantos(pix, "PIX", "PIX")} e {Quantos(lancamentos, "lançamento")} da carteira" +
                        (passaAdministrador ? ", e a marcação de administrador (isento do limite de aporte)" : string.Empty));
                _db.SaveChanges();

                return new ResultadoUnificacao(nomes[manterId], removidos, apostas, pix, lancamentos);
            });
        }

        public bool DefinirAdministrador(int participanteId, bool administrador)
        {
            var participante = _db.Participantes.FirstOrDefault(p => p.Id == participanteId)
                ?? throw new InvalidOperationException("Participante não encontrado.");

            if (participante.Administrador == administrador)
            {
                return false;
            }

            participante.Administrador = administrador;
            _db.Registrar(_origem, AcaoAdmin.DefinirAdministrador, participante: participante.Nome,
                detalhe: administrador
                    ? "Marcado como administrador: isento do limite de aporte por concurso (cláusula 3 do contrato)"
                    : "Desmarcado como administrador: volta a valer o limite de aporte por concurso (cláusula 3 do contrato)");
            _db.SaveChanges();
            return true;
        }

        /// <summary>
        /// Concursos de cada participante (todos, ou só os de <paramref name="ids"/>):
        /// os com aposta, PIX importado no concurso (os antigos) ou lançamento na carteira.
        /// </summary>
        private Dictionary<int, IReadOnlyList<ConcursoDoParticipante>> ConcursosDosParticipantes(IReadOnlyCollection<int> ids)
        {
            var vinculos = _db.Apostas.Select(a => new { a.ParticipanteId, a.ConcursoId })
                .Union(_db.PixRecebidos
                    .Where(p => p.ConcursoId != null)
                    .Select(p => new { p.ParticipanteId, ConcursoId = p.ConcursoId.Value }))
                .Union(_db.LancamentosCarteira
                    .Where(l => l.ConcursoId != null)
                    .Select(l => new { l.ParticipanteId, ConcursoId = l.ConcursoId.Value }));

            if (ids != null)
            {
                vinculos = vinculos.Where(v => ids.Contains(v.ParticipanteId));
            }

            return vinculos
                .Join(_db.Concursos, v => v.ConcursoId, c => c.Id,
                    (v, c) => new { v.ParticipanteId, c.Slug, c.Titulo, c.DataSorteio, c.CriadoEm })
                .AsEnumerable()
                .GroupBy(v => v.ParticipanteId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<ConcursoDoParticipante>)g
                    .OrderByDescending(c => c.DataSorteio.HasValue)
                    .ThenByDescending(c => c.DataSorteio)
                    .ThenByDescending(c => c.CriadoEm)
                    .Select(c => new ConcursoDoParticipante(c.Slug, c.Titulo, c.DataSorteio))
                    .ToList());
        }
    }
}
