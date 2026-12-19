using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Loterias;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BolaoVille.Data
{
    /// <summary>De onde veio a alteração: o IP de quem fez, guardado no registro de alterações.</summary>
    public interface IOrigemAlteracao
    {
        string Ip { get; }
    }

    /// <summary>
    /// IP da requisição atual. Atrás do proxy da hospedagem é o do visitante
    /// (cabeçalho X-Forwarded-For, veja UseForwardedHeaders no Program.cs).
    /// </summary>
    public class OrigemAlteracaoHttp : IOrigemAlteracao
    {
        private readonly IHttpContextAccessor _http;

        public OrigemAlteracaoHttp(IHttpContextAccessor http)
        {
            _http = http;
        }

        public string Ip
        {
            get
            {
                var ip = _http.HttpContext?.Connection.RemoteIpAddress;
                return ip == null ? null : (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
            }
        }
    }

    /// <summary>Uma página do registro de alterações, das mais recentes para as mais antigas.</summary>
    public record PaginaAlteracoes(IReadOnlyList<RegistroAlteracao> Itens, int Total, int Pagina, int PorPagina)
    {
        public int Paginas => Math.Max(1, (Total + PorPagina - 1) / PorPagina);
    }

    /// <summary>Concurso com alterações no registro (inclusive os já excluídos), para o filtro.</summary>
    public record ConcursoNoRegistro(string Id, string Titulo, bool Existe);

    /// <summary>Consulta do registro de alterações (a gravação é feita pelos repositórios, na mesma transação da alteração).</summary>
    public interface IAlteracaoRepository
    {
        /// <summary>Alterações de todos os concursos, ou só as de <paramref name="concursoId"/>.</summary>
        PaginaAlteracoes Listar(string concursoId, int pagina, int porPagina);

        /// <summary>
        /// Concursos que aparecem no registro, do alterado mais recentemente para o
        /// mais antigo. <paramref name="incluir"/> entra no começo se existir e ainda
        /// não tiver alterações registradas (concurso anterior ao registro).
        /// </summary>
        IReadOnlyList<ConcursoNoRegistro> Concursos(string incluir = null);

        /// <summary>
        /// Registra uma tentativa de entrar na administração, com o IP. Na entrada
        /// aceita, devolve as tentativas com senha incorreta desde a entrada anterior
        /// (as mais recentes primeiro); na recusada, uma lista vazia.
        /// </summary>
        IReadOnlyList<RegistroAlteracao> RegistrarEntrada(bool aceita, IOrigemAlteracao origem);
    }

    public class AlteracaoRepository : IAlteracaoRepository
    {
        private readonly BolaoDbContext _db;

        public AlteracaoRepository(BolaoDbContext db)
        {
            _db = db;
        }

        public IReadOnlyList<RegistroAlteracao> RegistrarEntrada(bool aceita, IOrigemAlteracao origem)
        {
            IReadOnlyList<RegistroAlteracao> recusadas = Array.Empty<RegistroAlteracao>();

            if (aceita)
            {
                var ultimaEntrada = _db.Alteracoes
                    .Where(a => a.Acao == AcaoAdmin.EntradaAdmin)
                    .OrderByDescending(a => a.Id)
                    .Select(a => (long?)a.Id)
                    .FirstOrDefault() ?? 0;

                recusadas = _db.Alteracoes
                    .AsNoTracking()
                    .Where(a => a.Acao == AcaoAdmin.SenhaIncorreta && a.Id > ultimaEntrada)
                    .OrderByDescending(a => a.Id)
                    .Select(a => new RegistroAlteracao { Id = a.Id, RegistradoEm = a.RegistradoEm, Acao = a.Acao, Ip = a.Ip })
                    .ToList();
            }

            _db.Registrar(origem, aceita ? AcaoAdmin.EntradaAdmin : AcaoAdmin.SenhaIncorreta);
            _db.SaveChanges();
            return recusadas;
        }

        public PaginaAlteracoes Listar(string concursoId, int pagina, int porPagina)
        {
            porPagina = Math.Clamp(porPagina, 1, 500);
            var consulta = _db.Alteracoes.AsNoTracking();

            if (!string.IsNullOrEmpty(concursoId))
            {
                consulta = consulta.Where(a => a.ConcursoSlug == concursoId);
            }

            var total = consulta.Count();
            pagina = Math.Clamp(pagina, 1, Math.Max(1, (total + porPagina - 1) / porPagina));

            var itens = consulta
                .OrderByDescending(a => a.RegistradoEm)
                .ThenByDescending(a => a.Id)
                .Skip((pagina - 1) * porPagina)
                .Take(porPagina)
                .Select(a => new RegistroAlteracao
                {
                    Id = a.Id,
                    RegistradoEm = a.RegistradoEm,
                    Acao = a.Acao,
                    ConcursoId = a.ConcursoSlug,
                    ConcursoTitulo = a.ConcursoTitulo,
                    Participante = a.Participante,
                    Valor = a.Valor,
                    Detalhe = a.Detalhe,
                    Ip = a.Ip
                })
                .ToList();

            var slugs = itens.Where(i => i.ConcursoId != null).Select(i => i.ConcursoId).Distinct().ToList();
            var existentes = _db.Concursos.Where(c => slugs.Contains(c.Slug)).Select(c => c.Slug).ToHashSet();

            foreach (var item in itens)
            {
                item.ConcursoExiste = item.ConcursoId != null && existentes.Contains(item.ConcursoId);
            }

            return new PaginaAlteracoes(itens, total, pagina, porPagina);
        }

        public IReadOnlyList<ConcursoNoRegistro> Concursos(string incluir = null)
        {
            var ultimos = _db.Alteracoes
                .Where(a => a.ConcursoSlug != null)
                .GroupBy(a => a.ConcursoSlug)
                .Select(g => g.Max(a => a.Id))
                .ToList();

            // O título da alteração mais recente; o atual, se o concurso ainda existe.
            var noRegistro = _db.Alteracoes
                .Where(a => ultimos.Contains(a.Id))
                .OrderByDescending(a => a.RegistradoEm)
                .ThenByDescending(a => a.Id)
                .Select(a => new { a.ConcursoSlug, a.ConcursoTitulo })
                .ToList();
            var slugs = noRegistro.Select(a => a.ConcursoSlug).ToList();
            var atuais = _db.Concursos
                .Where(c => slugs.Contains(c.Slug))
                .Select(c => new { c.Slug, c.Titulo })
                .ToDictionary(c => c.Slug, c => c.Titulo);

            var concursos = noRegistro
                .Select(a => new ConcursoNoRegistro(a.ConcursoSlug, atuais.GetValueOrDefault(a.ConcursoSlug) ?? a.ConcursoTitulo, atuais.ContainsKey(a.ConcursoSlug)))
                .ToList();

            if (ConcursoRepository.IdEhValido(incluir) && concursos.All(c => c.Id != incluir))
            {
                var titulo = _db.Concursos.Where(c => c.Slug == incluir).Select(c => c.Titulo).FirstOrDefault();

                if (titulo != null)
                {
                    concursos.Insert(0, new ConcursoNoRegistro(incluir, titulo, true));
                }
            }

            return concursos;
        }
    }

    /// <summary>
    /// Grava as alterações no registro. Os repositórios chamam antes do
    /// SaveChanges da própria operação: a alteração e o registro dela são
    /// gravados juntos, ou nenhum dos dois.
    /// </summary>
    internal static class RegistroDeAlteracoes
    {
        public const int TamanhoDetalhe = 4000;

        public static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

        public static void Registrar(this BolaoDbContext db, IOrigemAlteracao origem, AcaoAdmin acao,
            ConcursoEntidade concurso = null, string participante = null, decimal? valor = null, string detalhe = null)
        {
            db.Alteracoes.Add(new AlteracaoEntidade
            {
                RegistradoEm = DateTime.UtcNow,
                Acao = acao,
                ConcursoSlug = concurso?.Slug,
                ConcursoTitulo = concurso?.Titulo,
                Participante = Limitar(participante, ParticipanteRepository.TamanhoMaximoNome),
                Valor = valor,
                Detalhe = Limitar(detalhe, TamanhoDetalhe),
                Ip = Limitar(origem?.Ip, 45)
            });
        }

        public static string Reais(decimal valor) => valor.ToString("C", Cultura);

        public static string Dia(DateOnly? data) => data?.ToString("dd/MM/yyyy", Cultura) ?? "—";

        public static string DiaHora(DateTime data) => data.ToString("dd/MM/yyyy HH:mm", Cultura);

        public static string Percentual(decimal valor) => valor.ToString("0.##", Cultura) + "%";

        public static string NomeLoteria(TipoConcurso loteria) =>
            CatalogoLoterias.Existe(loteria) ? CatalogoLoterias.Obter(loteria).Nome : loteria.ToString();

        public static string Dezenas(IEnumerable<int> dezenas) =>
            dezenas == null || !dezenas.Any() ? "—" : string.Join(" ", dezenas.Select(d => d.ToString("00", Cultura)));

        /// <summary>"1 PIX", "2 lançamentos".</summary>
        public static string Quantos(int quantidade, string singular, string plural = null) =>
            $"{quantidade} {(quantidade == 1 ? singular : plural ?? singular + "s")}";

        /// <summary>"A", "A e B", "A, B e C".</summary>
        public static string Lista(IReadOnlyList<string> nomes) =>
            nomes.Count <= 1 ? string.Join("", nomes) : string.Join(", ", nomes.Take(nomes.Count - 1)) + " e " + nomes[^1];

        /// <summary>"Nome R$ 10,00; Outro R$ 5,00", em ordem alfabética.</summary>
        public static string Valores(IEnumerable<(string Nome, decimal Valor)> valores) =>
            string.Join("; ", valores
                .OrderBy(v => v.Nome, StringComparer.Create(Cultura, true))
                .Select(v => $"{v.Nome} {Reais(v.Valor)}"));

        private static string Limitar(string texto, int tamanho) =>
            texto == null || texto.Length <= tamanho ? texto : texto[..(tamanho - 1)] + "…";
    }
}
